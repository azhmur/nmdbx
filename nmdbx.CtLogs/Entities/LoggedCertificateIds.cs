using System.Buffers.Binary;

namespace nmdbx.CtLogs.Entities;

/// <summary>
/// The IDs of the <see cref="LoggedCertificate"/>s by their fingerprints: a map of its own, rather than an index of
/// nmdbx.Orm, of fixed-length values, which libmdbx stores packed.
/// </summary>
/// <remarks>
/// <para>
/// The key is the first 8 bytes of the fingerprint, <see cref="Fingerprint.A"/>, as an integer key; the values of a
/// key, any number of them (<c>MDBX_DUPSORT</c>) and all of <see cref="ValueSize"/> bytes (<c>MDBX_DUPFIXED</c>), are
/// the other 24 bytes of the fingerprint and the ID, big-endian, so they're sorted by fingerprint. Fingerprints which
/// share their first 8 bytes, which is rare, are values of the same key.
/// </para>
/// <para>
/// Opened with a cursor, for the lookups of a transaction; dispose it before the transaction ends. A read-only
/// transaction whose snapshot has no map yet finds nothing.
/// </para>
/// </remarks>
public sealed class LoggedCertificateIds : IDisposable
{
    public const string MapName = "logged_certificate_ids";

    /// <summary>The bytes of a value: the 24 bytes of the fingerprint after the key, and the ID.</summary>
    public const int ValueSize = RestSize + sizeof(ulong);

    private const int RestSize = Fingerprint.Size - sizeof(ulong);

    private readonly Txn txn;
    private readonly MapHandle map;
    private readonly Cursor? cursor;

    /// <summary>Opens the map in the transaction; a read-write transaction creates it if it doesn't exist.</summary>
    /// <exception cref="IncompatibleOperationException">The map exists with other modes.</exception>
    public LoggedCertificateIds(Txn txn)
    {
        this.txn = txn;
        if (txn.IsReadOnly && !txn.HasMap(MapName))
        {
            return;
        }

        this.map = txn.IsReadOnly
            ? txn.OpenMap(MapName, KeyMode.Ordinal, ValueMode.MultiSamelength)
            : txn.CreateMap(MapName, KeyMode.Ordinal, ValueMode.MultiSamelength);
        this.cursor = txn.OpenCursor(this.map);
    }

    /// <summary>Whether the map exists: a read-only transaction doesn't create it.</summary>
    public bool Exists => this.cursor is not null;

    /// <exception cref="InvalidOperationException">The map doesn't exist, see <see cref="Exists"/>.</exception>
    public MapHandle Map => this.Exists ? this.map : throw new InvalidOperationException($"The map \"{MapName}\" doesn't exist.");

    /// <summary>The number of fingerprints.</summary>
    public ulong Count => this.Exists ? this.txn.GetMapStat(this.map).ms_entries : 0;

    /// <summary>The ID of the logged certificate with the fingerprint.</summary>
    /// <returns>False if none is stored.</returns>
    public bool TryGet(Fingerprint fingerprint, out ulong id)
    {
        id = 0;
        if (this.cursor is null)
        {
            return false;
        }

        // The first value of the key from the rest of the fingerprint, with the lowest ID: the fingerprint's, if any.
        Span<byte> search = stackalloc byte[ValueSize];
        Write(fingerprint, 0, search);
        if (!this.cursor.Move(MoveOperation.MultiExactkeyLowerboundvalue, fingerprint.A, search, out _, out var value, out _)
            || !value[..RestSize].SequenceEqual(search[..RestSize]))
        {
            return false;
        }

        id = BinaryPrimitives.ReadUInt64BigEndian(value[RestSize..]);
        return true;
    }

    /// <summary>Adds the ID of a logged certificate whose fingerprint isn't stored yet: see <see cref="TryGet"/>.</summary>
    /// <exception cref="KeyExistsException">The fingerprint is stored with the same ID.</exception>
    public void Insert(Fingerprint fingerprint, ulong id)
    {
        Span<byte> value = stackalloc byte[ValueSize];
        Write(fingerprint, id, value);
        this.txn.Put(this.Map, fingerprint.A, value, MDBX_put_flags.MDBX_NODUPDATA);
    }

    public void Dispose() => this.cursor?.Dispose();

    private static void Write(Fingerprint fingerprint, ulong id, Span<byte> value)
    {
        BinaryPrimitives.WriteUInt64BigEndian(value, fingerprint.B);
        BinaryPrimitives.WriteUInt64BigEndian(value[8..], fingerprint.C);
        BinaryPrimitives.WriteUInt64BigEndian(value[16..], fingerprint.D);
        BinaryPrimitives.WriteUInt64BigEndian(value[RestSize..], id);
    }
}
