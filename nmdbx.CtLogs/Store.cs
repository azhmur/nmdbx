using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using nmdbx.Orm;

namespace nmdbx.CtLogs;

/// <summary>
/// The database. The downloads of the logs write it each in transactions of their own, one at a time, as libmdbx allows
/// one write transaction at a time: they wait for their turn asynchronously, so a waiting download blocks no thread.
/// </summary>
public sealed class Store : IDisposable
{
    // The turn to write: a write transaction starts and commits on one thread, with no await in between.
    private readonly SemaphoreSlim writer = new(1, 1);

    // The chain certificates which are committed, with their lengths.
    private readonly ConcurrentDictionary<Fingerprint, int> certificates = new();

    /// <summary>
    /// The version of the format of the database, which changes when what's stored does. 2: certificates stored once, as
    /// logged certificates. 3: fingerprints as MessagePack binary, the chain as an array of them.
    /// </summary>
    public const int FormatVersion = 3;

    private Store(Env env, bool write)
    {
        this.Env = env;
        CheckFormat(env, write);
        if (!write)
        {
            return;
        }

        using var txn = env.StartRead();
        foreach (var certificate in txn.Table<ChainCertificate>().All().Reusing())
        {
            this.certificates[certificate.Sha256] = certificate.Length;
        }
    }

    public Env Env { get; }

    /// <summary>The chain certificates committed so far.</summary>
    public int CertificateCount => this.certificates.Count;

    /// <summary>Opens the database to download into, creating it if it doesn't exist.</summary>
    /// <param name="sync">Whether each commit syncs to the disk, rather than leaving it to the operating system.</param>
    public static Store OpenForWriting(string path, bool sync)
    {
        // Pages of 16 KB keep entries of up to about 8 KB in the leaves, rather than in pages of their own.
        var create = new CreateParameters
        {
            Geometry = new Geometry
            {
                SizeLower = 64 * Geometry.MiB,

                // 64-bit platforms only, as the native libraries.
                SizeUpper = unchecked((nint)(4 * Geometry.TiB)),
                GrowthStep = 256 * Geometry.MiB,
                ShrinkThreshold = 1 * Geometry.GiB,
                PageSize = 16 * Geometry.KiB,
            },
        };

        // Readers: the downloads look up logged certificates on as many threads as the pool runs.
        var operate = new OperateParameters
        {
            MaxMaps = 16,
            MaxReaders = 1024,
            Durability = sync ? Durability.RobustSynchronous : Durability.LazyWeakTail,
        };

        return Open(new Env(path, create, operate), write: true);
    }

    /// <summary>Opens an existing database to read, which a download can write at the same time.</summary>
    public static Store OpenForReading(string path)
        => Open(new Env(path, new OperateParameters { MaxMaps = 16, MaxReaders = 1024 }), write: false);

    private static Store Open(Env env, bool write)
    {
        try
        {
            return new Store(env, write);
        }
        catch
        {
            env.Dispose();
            throw;
        }
    }

    /// <summary>Records the format of a new database, and refuses one of another format.</summary>
    /// <exception cref="StoreFormatException">The database is of another format.</exception>
    private static void CheckFormat(Env env, bool write)
    {
        using var txn = write ? env.StartWrite() : env.StartRead();
        var formats = txn.Table<StoreFormat>();
        if (formats.TryGet(1u, out var format))
        {
            if (format.Version != FormatVersion)
            {
                throw new StoreFormatException(format.Version);
            }

            return;
        }

        // Before the format was recorded, the databases had entries but no logged certificates.
        if (txn.Table<CtEntry>().Count > 0)
        {
            throw new StoreFormatException(1);
        }

        if (write)
        {
            formats.Upsert(new StoreFormat { Id = 1, Version = FormatVersion });
            txn.Commit();
        }
    }

    public bool IsCertificateStored(Fingerprint fingerprint) => this.certificates.ContainsKey(fingerprint);

    /// <summary>The length of a committed chain certificate, or null.</summary>
    public int? CertificateLength(Fingerprint fingerprint)
        => this.certificates.TryGetValue(fingerprint, out var length) ? length : null;

    /// <summary>The logged certificates which are committed, of the fingerprints, with their checks.</summary>
    public Dictionary<Fingerprint, ulong> FindLoggedCertificates(IEnumerable<Fingerprint> fingerprints)
    {
        var found = new Dictionary<Fingerprint, ulong>();
        using var txn = this.Env.StartRead();
        var index = txn.Table<LoggedCertificate>().BySha256;
        foreach (var fingerprint in fingerprints)
        {
            if (!found.ContainsKey(fingerprint) && index.TryGet(fingerprint, out var certificate))
            {
                found[fingerprint] = certificate.Check;
            }
        }

        return found;
    }

    /// <summary>The check of the signed entry of a precertificate leaf: see <see cref="LoggedCertificate.Check"/>.</summary>
    public static ulong Check(ReadOnlySpan<byte> signedEntry)
    {
        Span<byte> hash = stackalloc byte[Fingerprint.Size];
        SHA256.HashData(signedEntry, hash);
        return Math.Max(1, BinaryPrimitives.ReadUInt64BigEndian(hash));
    }

    /// <summary>The leaf and the precertificate, or the raw extra data, of a stored entry, as the log serves them.</summary>
    /// <remarks>An entry has either a logged certificate, or a payload of its own.</remarks>
    /// <param name="dictionary">The content of a dictionary, by its ID.</param>
    /// <returns>Also the compressed length of the logged certificate, 0 for an entry with its own payload.</returns>
    public static (byte[] Leaf, byte[] Tail, int SharedLength) ReadEntry(Txn txn, CtEntry entry, Func<uint, byte[]> dictionary)
    {
        if (entry.Certificate is not { } fingerprint)
        {
            var payload = EntryCodec.Decompress(entry.Payload, entry.RawLength, entry.Dictionary == 0 ? [] : dictionary(entry.Dictionary));
            return (payload[..entry.LeafLength], payload[entry.LeafLength..], 0);
        }

        var certificate = txn.Table<LoggedCertificate>().BySha256.Get(fingerprint);
        var shared = EntryCodec.Decompress(certificate.Payload, certificate.RawLength,
            certificate.Dictionary == 0 ? [] : dictionary(certificate.Dictionary));
        var leaf = CtFormat.JoinLeaf(entry.Format, entry.Timestamp, shared.AsSpan(0, certificate.SignedEntryLength), entry.Extensions);
        return (leaf, shared[certificate.SignedEntryLength..], certificate.Payload.Length);
    }

    /// <summary>Runs the action in a write transaction, once it's this caller's turn, and commits it.</summary>
    public async Task<T> WriteAsync<T>(Func<Txn, T> action, CancellationToken cancellationToken)
    {
        await this.writer.WaitAsync(cancellationToken);
        try
        {
            using var txn = this.Env.StartWrite();
            var result = action(txn);
            txn.Commit();
            return result;
        }
        finally
        {
            this.writer.Release();
        }
    }

    /// <summary>
    /// Stores entries of a log, which follow the stored ones, with the logged certificates and the chain certificates
    /// they refer to which may not be stored yet, and the progress of the log, in one transaction.
    /// </summary>
    /// <returns>The bytes of the logged certificates it stored, which another log hadn't stored yet.</returns>
    /// <exception cref="InvalidOperationException">The entries don't follow the stored ones of the log.</exception>
    /// <exception cref="InvalidDataException">
    /// Another log stored the precertificate of an entry with another signed entry meanwhile: downloaded again, the
    /// entry gets a payload of its own.
    /// </exception>
    public async Task<long> AppendAsync(uint log, ulong start, ulong treeSize, IReadOnlyList<CtEntry> entries,
        IReadOnlyDictionary<Fingerprint, LoggedCertificate> loggedCertificates,
        IReadOnlyDictionary<Fingerprint, byte[]> chainCertificates, long rawBytes, CancellationToken cancellationToken)
    {
        await this.writer.WaitAsync(cancellationToken);
        try
        {
            var stored = new Dictionary<Fingerprint, int>();
            long shared;
            using (var txn = this.Env.StartWrite())
            {
                shared = this.Append(txn, log, start, treeSize, entries, loggedCertificates, chainCertificates, rawBytes, stored);
                txn.Commit();
            }

            // Before the next transaction, so it doesn't store them again.
            foreach (var (fingerprint, length) in stored)
            {
                this.certificates[fingerprint] = length;
            }

            return shared;
        }
        finally
        {
            this.writer.Release();
        }
    }

    public void Dispose()
    {
        // A transaction in progress must end before the environment closes.
        if (this.writer.Wait(TimeSpan.FromSeconds(30)))
        {
            this.writer.Release();
        }

        this.Env.Dispose();
    }

    private long Append(Txn txn, uint log, ulong start, ulong treeSize, IReadOnlyList<CtEntry> entries,
        IReadOnlyDictionary<Fingerprint, LoggedCertificate> loggedCertificates,
        IReadOnlyDictionary<Fingerprint, byte[]> chainCertificates, long rawBytes, Dictionary<Fingerprint, int> stored)
    {
        var logs = txn.Table<CtLog>();
        var state = logs.Get(log);
        if (state.NextIndex != start)
        {
            throw new InvalidOperationException(
                $"The entries of {state.Description} from {start} don't follow the stored ones, up to {state.NextIndex}.");
        }

        // Certificates first: an entry is never committed without the certificates of its chain.
        var table = txn.Table<ChainCertificate>();
        foreach (var (fingerprint, der) in chainCertificates)
        {
            if (!this.IsCertificateStored(fingerprint) && !stored.ContainsKey(fingerprint))
            {
                table.Upsert(new ChainCertificate
                {
                    Sha256 = fingerprint,
                    Length = der.Length,
                    Compressed = EntryCodec.Compress(der, null, 1),
                });
                stored[fingerprint] = der.Length;
            }
        }

        // The logged certificates which other logs didn't store first; a precertificate stored with another signed
        // entry fails the transaction.
        var logged = txn.Table<LoggedCertificate>();
        long sharedBytes = 0;
        foreach (var certificate in loggedCertificates.Values)
        {
            if (certificate.Check == 0 ? logged.BySha256.Contains(certificate.Sha256)
                : logged.BySha256.TryGet(certificate.Sha256, out var other) && Same(other, certificate))
            {
                continue;
            }

            logged.Insert(certificate);
            sharedBytes += certificate.Payload.Length;
        }

        // Inserted: each gets the next ID, and the unique index of the position refuses an entry stored already.
        var entryTable = txn.Table<CtEntry>();
        long storedBytes = sharedBytes;
        foreach (var entry in entries)
        {
            entryTable.Insert(entry);
            storedBytes += entry.StoredLength;
        }

        state.NextIndex = start + (ulong)entries.Count;
        state.TreeSize = Math.Max(state.TreeSize, treeSize);
        state.RawBytes += (ulong)rawBytes;
        state.StoredBytes += (ulong)storedBytes;
        state.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        logs.Update(state);
        return sharedBytes;

        static bool Same(LoggedCertificate stored, LoggedCertificate certificate) => stored.Check == certificate.Check
            ? true
            : throw new InvalidDataException($"The precertificate {certificate.Sha256} was stored "
                + "with another signed entry by another log.");
    }
}

/// <summary>A database of another format than this version stores, which it doesn't read nor write.</summary>
public sealed class StoreFormatException(int version) : Exception(
    $"The database is of format {version}, and this version of ctlogs uses format {Store.FormatVersion}: "
    + "download into a new database.")
{
    public int Version => version;
}
