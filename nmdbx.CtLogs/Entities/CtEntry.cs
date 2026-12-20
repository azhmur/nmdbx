using MessagePack;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Entities;

/// <summary>An entry of a log.</summary>
/// <remarks>
/// <para>
/// The certificate or the precertificate of the entry, which most are logged in several logs, is stored once for all of
/// them, as a <see cref="LoggedCertificate"/>: the entry refers to it by <see cref="CertificateId"/>, its ID, and
/// keeps what's its own, the timestamp and the extensions of its leaf. An entry whose leaf can't be split so, or
/// whose precertificate a log turned into another TBSCertificate than the stored one, has its own payload instead.
/// </para>
/// <para>
/// The primary key is the order the entries are stored in, rather than their position, so the table is always appended
/// at its end and its pages stay full. With the entries of many logs stored together, keys by position would insert
/// into as many places in the table, which leaves the pages about a sixth full. The unique index of the position,
/// <c>ByPosition</c>, finds an entry by its log and index.
/// </para>
/// <para>
/// Compressed with the dictionary nmdbx.Orm builds from the first ones, which holds the fingerprints of the common
/// chain certificates, and the leaves of the entries with payloads of their own.
/// </para>
/// </remarks>
[NmdbxEntity("entries", Compressed = true)]
[MessagePackObject]
public partial class CtEntry
{
    public const int IndexBits = 40;
    public const ulong IndexMask = (1UL << IndexBits) - 1;

    /// <summary>The number of the entry in the order the entries were stored.</summary>
    [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)]
    public ulong Id { get; set; }

    /// <summary>The log number in the high 24 bits, the index of the entry in the log in the low 40 bits.</summary>
    [Key(0), NmdbxIndex(Unique = true)]
    public ulong Position { get; set; }

    /// <summary>The timestamp of the entry, in Unix milliseconds.</summary>
    [Key(1)] public long Timestamp { get; set; }

    [Key(2)] public EntryFormat Format { get; set; }

    /// <summary>
    /// The <see cref="LoggedCertificate.Id"/> of the certificate, or of the precertificate, of the entry; empty for an
    /// entry with a payload of its own.
    /// </summary>
    [Key(3)] public ulong? CertificateId { get; set; }

    /// <summary>
    /// Not stored: the fingerprint of a logged certificate which wasn't stored when the entry was prepared, so it has no
    /// <see cref="CertificateId"/> yet; the store sets it when it stores them together.
    /// </summary>
    [IgnoreMember] public Fingerprint? NewCertificate { get; set; }

    /// <summary>The extensions of the leaf, e.g. the leaf index of a tiled log, for an entry with a certificate.</summary>
    [Key(4)] public byte[] Extensions { get; set; } = [];

    /// <summary>The SHA-256 fingerprints of the chain certificates, in the order of the chain.</summary>
    [Key(5)] public Fingerprint[] Chain { get; set; } = [];

    // An entry with a payload of its own: a raw one, or one whose precertificate doesn't match the stored one.

    /// <summary>The leaf (MerkleTreeLeaf); empty for an entry with a <see cref="CertificateId"/>.</summary>
    [Key(6)] public byte[] Leaf { get; set; } = [];

    /// <summary>The precertificate or the raw extra data; empty for an entry with a <see cref="CertificateId"/>.</summary>
    [Key(7)] public byte[] Tail { get; set; } = [];

    [IgnoreMember] public uint LogNumber => (uint)(this.Position >> IndexBits);

    [IgnoreMember] public ulong Index => this.Position & IndexMask;

    public static ulong MakePosition(uint log, ulong index) => ((ulong)log << IndexBits) | index;
}
