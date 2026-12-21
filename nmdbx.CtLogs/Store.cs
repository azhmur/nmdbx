using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using nmdbx.CtLogs.Entities;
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
    /// logged certificates. 3: fingerprints as MessagePack binary, the chain as an array of them. 4: entities
    /// compressed by nmdbx.Orm, with the dictionaries it keeps, and the metadata of the logged certificates.
    /// 5: entries refer to logged certificates by ID, with a separate map of their IDs by fingerprint.
    /// </summary>
    public const int FormatVersion = 5;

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
            this.certificates[certificate.Sha256] = certificate.Der.Length;
        }

        this.Recent = new RecentCertificates();
    }

    public Env Env { get; }

    internal RecentCertificates? Recent { get; }

    /// <summary>The chain certificates committed so far.</summary>
    public int CertificateCount => this.certificates.Count;

    /// <summary>
    /// The bytes of the pages the tables use, of all of them, with their keys and indexes, as of the latest commit;
    /// without the free pages, and the space the file grew to before it needs it.
    /// </summary>
    public long PageBytes()
    {
        using var txn = this.Env.StartRead();
        return PageBytes(this.Env, txn);
    }

    /// <inheritdoc cref="PageBytes()"/>
    public static long PageBytes(Env env, Txn txn)
    {
        // Each named table, enumerated: the statistics of the environment leave out some of those the transaction
        // didn't open. Then the main table, which holds their names.
        ulong pages = 0;
        txn.EnumerateTables((_, _, in _, _, in stat, _) =>
        {
            pages += stat.ms_branch_pages + stat.ms_leaf_pages + stat.ms_overflow_pages;
            return 0;
        }, 0);

        var main = txn.GetMapStat(txn.OpenMap());
        pages += main.ms_branch_pages + main.ms_leaf_pages + main.ms_overflow_pages;
        return (long)pages * env.GetStat(txn).ms_psize;
    }

    /// <summary>Opens the database to download into, creating it if it doesn't exist.</summary>
    /// <param name="sync">Whether each commit syncs to the disk, rather than leaving it to the operating system.</param>
    public static Store OpenForWriting(string path, bool sync)
    {
        // Pages of 64 KB, the largest libmdbx has, keep entries of up to about 32 KB in the leaves, rather than in pages of
        // their own, and make the trees shallower.
        var create = new CreateParameters
        {
            Geometry = new Geometry
            {
                SizeLower = 64 * Geometry.MiB,

                // 64-bit platforms only, as the native libraries.
                SizeUpper = unchecked((nint)(4 * Geometry.TiB)),
                GrowthStep = 256 * Geometry.MiB,
                ShrinkThreshold = 1 * Geometry.GiB,
                PageSize = 64 * Geometry.KiB,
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

    /// <summary>Checks the format and builds missing indexes when opening for writing.</summary>
    /// <exception cref="StoreFormatException">The database is of another format.</exception>
    private static void CheckFormat(Env env, bool write)
    {
        using var txn = write ? env.StartWrite() : env.StartRead();
        var formats = txn.Table<StoreFormat>();
        if (formats.TryGet(1u, out var format) && format.Version != FormatVersion)
        {
            throw new StoreFormatException(format.Version);
        }

        // Before the format was recorded, the databases had entries but no logged certificates.
        if (format is null && txn.Table<CtEntry>().Count > 0)
        {
            throw new StoreFormatException(1);
        }

        if (write)
        {
            if (format is null)
            {
                formats.Upsert(new StoreFormat { Id = 1, Version = FormatVersion });
            }

            // Build ByDomains for existing format 5 archives before the first download.
            txn.Table<CertificateMetadata>();
            txn.Commit();
        }
    }

    public bool IsCertificateStored(Fingerprint fingerprint) => this.certificates.ContainsKey(fingerprint);

    /// <summary>Finds certificates by a DNS name, case-insensitively. Wildcards are literal index keys.</summary>
    public static EntityIndex<CertificateMetadata, string>.Enumerable FindCertificatesByDomain(Txn txn, string domain)
        => txn.Table<CertificateMetadata>().ByDomains.Find(CertificateMetadata.NormalizeDomain(domain));

    /// <summary>The length of a committed chain certificate, or null.</summary>
    public int? CertificateLength(Fingerprint fingerprint)
        => this.certificates.TryGetValue(fingerprint, out var length) ? length : null;

    /// <summary>The logged certificates which are committed, of the fingerprints, with their IDs and checks.</summary>
    /// <remarks>
    /// A batch found entirely in the cache needs no read transaction. On a miss, read the ID from
    /// <see cref="LoggedCertificateIds"/> and, for a precertificate, its check without the rest of the record.
    /// </remarks>
    public Dictionary<Fingerprint, (ulong Id, ulong Check)> FindLoggedCertificates(
        IReadOnlyCollection<(Fingerprint Fingerprint, EntryFormat Format)> certificates)
    {
        var found = new Dictionary<Fingerprint, (ulong Id, ulong Check)>(certificates.Count);
        Txn? txn = null;
        LoggedCertificateIds? ids = null;
        EntityTable<LoggedCertificate> logged = default;
        try
        {
            foreach (var (fingerprint, format) in certificates)
            {
                if (found.ContainsKey(fingerprint))
                {
                    continue;
                }

                var needCheck = format == EntryFormat.Precert;
                if (this.Recent != null && this.Recent.TryGet(fingerprint, needCheck, out var cached, includeMissing: true))
                {
                    // Leave missing certificates to be prepared by the downloader.
                    if (cached.Id != 0)
                    {
                        found[fingerprint] = cached;
                    }

                    continue;
                }

                if (ids == null)
                {
                    txn = this.Env.StartRead();
                    ids = new LoggedCertificateIds(txn);
                    logged = txn.Table<LoggedCertificate>();
                }

                if (TryReadCertificate(ids, logged, fingerprint, needCheck, out var stored))
                {
                    found[fingerprint] = stored;
                    this.Recent?.Remember(fingerprint, stored.Id, stored.Check);
                }
                else
                {
                    this.Recent?.RememberMissing(fingerprint);
                }
            }

            return found;
        }
        finally
        {
            ids?.Dispose();
            txn?.Dispose();
        }
    }

    private static bool TryReadCertificate(LoggedCertificateIds ids, EntityTable<LoggedCertificate> logged,
        Fingerprint fingerprint, bool needCheck, out (ulong Id, ulong Check) stored)
    {
        if (!ids.TryGet(fingerprint, out var id))
        {
            stored = default;
            return false;
        }

        var check = needCheck && logged.TryGetAs<ulong, LoggedCertificateCheck>(id, out var value) ? value.Check : 0;
        stored = (id, check);
        return true;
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
    /// <returns>Also the logged certificate, null for an entry with its own payload.</returns>
    public static (byte[] Leaf, byte[] Tail, LoggedCertificate? Certificate) ReadEntry(Txn txn, CtEntry entry)
    {
        if (entry.CertificateId is not { } id)
        {
            return (entry.Leaf, entry.Tail, null);
        }

        var certificate = txn.Table<LoggedCertificate>().Get(id);
        var leaf = CtFormat.JoinLeaf(entry.Format, entry.Timestamp, certificate.SignedEntry, entry.Extensions);
        return (leaf, certificate.Precertificate, certificate);
    }

    /// <summary>The length the entity with the ID is stored as, compressed; 0 if there is none.</summary>
    public static int StoredLength<TEntity>(EntityTable<TEntity> table, ulong id)
        where TEntity : INmdbxEntity<TEntity>
        => table.TryGetStoredLength(id, out var length) ? length : 0;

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
    /// <remarks>
    /// An entry whose logged certificate wasn't stored when it was prepared, its <see cref="CtEntry.NewCertificate"/>,
    /// gets its <see cref="CtEntry.CertificateId"/>: of the one stored here, or by another log meanwhile.
    /// </remarks>
    /// <returns>
    /// The bytes it stored for the entries, and for the logged certificates and their metadata which another log hadn't
    /// stored yet; without the chain certificates.
    /// </returns>
    /// <exception cref="InvalidOperationException">The entries don't follow the stored ones of the log.</exception>
    /// <exception cref="InvalidDataException">
    /// Another log stored the precertificate of an entry with another signed entry meanwhile: downloaded again, the
    /// entry gets a payload of its own.
    /// </exception>
    public async Task<long> AppendAsync(uint log, ulong start, ulong treeSize, IReadOnlyList<CtEntry> entries,
        IReadOnlyDictionary<Fingerprint, NewLoggedCertificate> loggedCertificates,
        IReadOnlyDictionary<Fingerprint, byte[]> chainCertificates, long rawBytes, CancellationToken cancellationToken)
    {
        await this.writer.WaitAsync(cancellationToken);
        try
        {
            var stored = new Dictionary<Fingerprint, int>();
            var ids = new Dictionary<Fingerprint, (ulong Id, ulong Check)>(loggedCertificates.Count);
            long storedBytes;
            using (var txn = this.Env.StartWrite())
            {
                storedBytes = this.Append(txn, log, start, treeSize, entries, loggedCertificates, chainCertificates,
                    rawBytes, stored, ids);
                txn.Commit();
            }

            // IDs assigned in an aborted transaction can be reused for unrelated certificates.
            foreach (var (fingerprint, certificate) in ids)
            {
                this.Recent?.Remember(fingerprint, certificate.Id, certificate.Check);
            }

            // Before the next transaction, so it doesn't store them again.
            foreach (var (fingerprint, length) in stored)
            {
                this.certificates[fingerprint] = length;
            }

            return storedBytes;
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

        this.Recent?.Dispose();
        this.Env.Dispose();
    }

    private long Append(Txn txn, uint log, ulong start, ulong treeSize, IReadOnlyList<CtEntry> entries,
        IReadOnlyDictionary<Fingerprint, NewLoggedCertificate> loggedCertificates,
        IReadOnlyDictionary<Fingerprint, byte[]> chainCertificates, long rawBytes, Dictionary<Fingerprint, int> stored,
        Dictionary<Fingerprint, (ulong Id, ulong Check)> ids)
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
                table.Upsert(new ChainCertificate { Sha256 = fingerprint, Der = der });
                stored[fingerprint] = der.Length;
            }
        }

        // The logged certificates which other logs didn't store first, with their metadata under the ID each gets; a
        // precertificate stored with another signed entry fails the transaction. The IDs of all, for the entries.
        var logged = txn.Table<LoggedCertificate>();
        var metadataTable = txn.Table<CertificateMetadata>();
        using var loggedIds = new LoggedCertificateIds(txn);
        long storedBytes = 0;
        foreach (var (certificate, metadata) in loggedCertificates.Values)
        {
            var needCheck = certificate.Check != 0;
            if ((this.Recent != null && this.Recent.TryGet(certificate.Sha256, needCheck, out var existing))
                || TryReadCertificate(loggedIds, logged, certificate.Sha256, needCheck, out existing))
            {
                if (existing.Check != certificate.Check)
                {
                    // This transaction will abort. The retry must read the committed check
                    // even if another writer stored it after we cached a miss.
                    this.Recent?.ForgetMissing(certificate.Sha256);
                    throw new InvalidDataException($"The precertificate {certificate.Sha256} was stored "
                        + "with another signed entry by another log.");
                }

                ids[certificate.Sha256] = existing;
                continue;
            }

            logged.Insert(certificate);
            loggedIds.Insert(certificate.Sha256, certificate.Id);
            ids[certificate.Sha256] = (certificate.Id, certificate.Check);
            storedBytes += StoredLength(logged, certificate.Id);
            if (metadata is not null)
            {
                metadata.Id = certificate.Id;
                metadataTable.Insert(metadata);
                storedBytes += StoredLength(metadataTable, metadata.Id);
            }
        }

        // Inserted: each gets the next ID, and the unique index of the position refuses an entry stored already.
        var entryTable = txn.Table<CtEntry>();
        foreach (var entry in entries)
        {
            if (entry.NewCertificate is { } fingerprint)
            {
                entry.CertificateId = ids.TryGetValue(fingerprint, out var resolved)
                    ? resolved.Id
                    : throw new InvalidOperationException($"The logged certificate {fingerprint} of an entry isn't given to store.");
            }

            entryTable.Insert(entry);
            storedBytes += StoredLength(entryTable, entry.Id);
        }

        state.NextIndex = start + (ulong)entries.Count;
        state.TreeSize = Math.Max(state.TreeSize, treeSize);
        state.RawBytes += (ulong)rawBytes;
        state.StoredBytes += (ulong)storedBytes;
        state.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        logs.Update(state);
        return storedBytes;
    }
}

/// <summary>
/// A logged certificate to store, with its metadata, which gets the ID of the certificate; null if its certificate
/// couldn't be parsed.
/// </summary>
public readonly record struct NewLoggedCertificate(LoggedCertificate Certificate, CertificateMetadata? Metadata);

/// <summary>A database of another format than this version stores, which it doesn't read nor write.</summary>
public sealed class StoreFormatException(int version) : Exception(
    $"The database is of format {version}, and this version of ctlogs uses format {Store.FormatVersion}: "
    + "download into a new database.")
{
    public int Version => version;
}
