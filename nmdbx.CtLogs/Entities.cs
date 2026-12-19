using MessagePack;
using nmdbx.Orm;

namespace nmdbx.CtLogs;

/// <summary>The API a log serves its entries with.</summary>
public enum LogKind : byte
{
    /// <summary>RFC 6962: <c>ct/v1/get-sth</c> and <c>ct/v1/get-entries</c>.</summary>
    Rfc6962 = 0,

    /// <summary>The static CT API (C2SP static-ct-api): a checkpoint, data tiles and issuers by fingerprint.</summary>
    Tiled = 1,
}

/// <summary>A log, and how far it's downloaded.</summary>
[NmdbxEntity("logs")]
[MessagePackObject]
public partial class CtLog
{
    /// <summary>A small number, which the keys of the entries of the log start with.</summary>
    [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)]
    public uint Number { get; set; }

    /// <summary>The base64 log ID of the log list: the SHA-256 of the log's public key.</summary>
    [Key(0), NmdbxIndex(Unique = true)]
    public string LogId { get; set; } = "";

    [Key(1)] public string Description { get; set; } = "";

    [Key(2)] public string Operator { get; set; } = "";

    /// <summary>The URL of the RFC 6962 API, or the monitoring URL of a tiled log.</summary>
    [Key(3)] public string Url { get; set; } = "";

    [Key(4)] public LogKind Kind { get; set; }

    /// <summary>The state in the log list: usable, qualified, readonly...</summary>
    [Key(5)] public string State { get; set; } = "";

    /// <summary>Whether the download has started, from <see cref="FirstIndex"/>.</summary>
    [Key(6)] public bool Started { get; set; }

    /// <summary>The first entry downloaded.</summary>
    [Key(7)] public ulong FirstIndex { get; set; }

    /// <summary>The entry to download next: all from <see cref="FirstIndex"/> up to it are stored.</summary>
    [Key(8)] public ulong NextIndex { get; set; }

    /// <summary>The size of the tree at the last signed tree head or checkpoint.</summary>
    [Key(9)] public ulong TreeSize { get; set; }

    /// <summary>The bytes of the entries as the log serves them: the leaf, the precertificate and the chain.</summary>
    [Key(10)] public ulong RawBytes { get; set; }

    /// <summary>
    /// The bytes stored for the entries, and for the logged certificates they stored first, which entries of other logs
    /// may share; without the chain certificates.
    /// </summary>
    [Key(11)] public ulong StoredBytes { get; set; }

    /// <summary>When the log last had entries stored, in Unix milliseconds.</summary>
    [Key(12)] public long UpdatedAt { get; set; }

    [IgnoreMember] public ulong Downloaded => this.NextIndex - this.FirstIndex;
}

/// <summary>How the parts of an entry are stored.</summary>
public enum EntryFormat : byte
{
    /// <summary>An X.509 entry, whose certificate is in <see cref="CtEntry.Certificate"/>, or in its payload.</summary>
    X509 = 0,

    /// <summary>
    /// A precertificate entry, whose precertificate and TBSCertificate are in <see cref="CtEntry.Certificate"/>, or in
    /// its payload.
    /// </summary>
    Precert = 1,

    /// <summary>An entry which couldn't be parsed: the payload is the leaf and the extra data as served.</summary>
    Raw = 2,
}

/// <summary>An entry of a log.</summary>
/// <remarks>
/// <para>
/// The certificate or the precertificate of the entry, which most are logged in several logs, is stored once for all of
/// them, as a <see cref="LoggedCertificate"/>: the entry refers to it by <see cref="Certificate"/>, its fingerprint,
/// and keeps what's its own, the timestamp and the extensions of its leaf. An entry whose leaf can't be split so, or
/// whose precertificate a log turned into another TBSCertificate than the stored one, has its own payload instead.
/// </para>
/// <para>
/// The primary key is the order the entries are stored in, rather than their position, so the table is always appended
/// at its end and its pages stay full. With the entries of many logs stored together, keys by position would insert
/// into as many places in the table, which leaves the pages about a sixth full. The unique index of the position,
/// <c>ByPosition</c>, finds an entry by its log and index.
/// </para>
/// </remarks>
[NmdbxEntity("entries")]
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
    /// The SHA-256 fingerprint of the certificate, or of the precertificate, which is the
    /// <see cref="LoggedCertificate"/> of the entry; empty for an entry with a payload of its own.
    /// </summary>
    [Key(3)] public Fingerprint? Certificate { get; set; }

    /// <summary>The extensions of the leaf, e.g. the leaf index of a tiled log, for an entry with a certificate.</summary>
    [Key(4)] public byte[] Extensions { get; set; } = [];

    /// <summary>The SHA-256 fingerprints of the chain certificates, in the order of the chain.</summary>
    [Key(5)] public Fingerprint[] Chain { get; set; } = [];

    // An entry with a payload of its own: a raw one, or one whose precertificate doesn't match the stored one.

    /// <summary>The length of the leaf (MerkleTreeLeaf) at the start of the decompressed payload.</summary>
    [Key(6)] public int LeafLength { get; set; }

    /// <summary>The length of the decompressed payload.</summary>
    [Key(7)] public int RawLength { get; set; }

    /// <summary>The LZ4 dictionary the payload is compressed with, 0 for none.</summary>
    [Key(8)] public uint Dictionary { get; set; }

    /// <summary>
    /// Empty for an entry with a <see cref="Certificate"/>. Otherwise the LZ4 block of the leaf, followed by the
    /// precertificate or the raw extra data.
    /// </summary>
    [Key(9)] public byte[] Payload { get; set; } = [];

    /// <summary>The bytes of the entry itself, without the logged certificate and the chain certificates.</summary>
    /// <remarks>A fingerprint takes 34 bytes: MessagePack binary of 32 bytes.</remarks>
    [IgnoreMember]
    public int StoredLength => this.Payload.Length + this.Extensions.Length
        + ((this.Chain.Length + (this.Certificate is null ? 0 : 1)) * (Fingerprint.Size + 2));

    [IgnoreMember] public uint LogNumber => (uint)(this.Position >> IndexBits);

    [IgnoreMember] public ulong Index => this.Position & IndexMask;

    public static ulong MakePosition(uint log, ulong index) => ((ulong)log << IndexBits) | index;
}

/// <summary>
/// A certificate or a precertificate which logs logged, stored once however many entries of however many logs refer to
/// it: the part of their leaves they have in common, and the precertificate.
/// </summary>
/// <remarks>
/// The primary key is the order they were stored in, so the table is appended at its end and its pages stay full; the
/// unique index of the fingerprint, <c>BySha256</c>, finds one, with pages of small records of which random inserts
/// leave a part empty.
/// </remarks>
[NmdbxEntity("logged_certificates")]
[MessagePackObject]
public partial class LoggedCertificate
{
    [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)]
    public ulong Id { get; set; }

    /// <summary>The SHA-256 of the certificate, or of the precertificate: the fingerprint crt.sh and others show.</summary>
    [Key(0), NmdbxIndex(Unique = true)]
    public Fingerprint Sha256 { get; set; }

    [Key(1)] public EntryFormat Format { get; set; }

    /// <summary>
    /// For a precertificate, the first 8 bytes of the SHA-256 of the signed entry, as a number: so a log which made
    /// another TBSCertificate or issuer key hash of the same precertificate isn't given this one. 0 for a certificate.
    /// </summary>
    [Key(2)] public ulong Check { get; set; }

    /// <summary>The length of the signed entry at the start of the decompressed payload.</summary>
    [Key(3)] public int SignedEntryLength { get; set; }

    /// <summary>The length of the decompressed payload.</summary>
    [Key(4)] public int RawLength { get; set; }

    /// <summary>The LZ4 dictionary the payload is compressed with, 0 for none.</summary>
    [Key(5)] public uint Dictionary { get; set; }

    /// <summary>
    /// The LZ4 block of the signed entry of the leaves, as in a TimestampedEntry: the certificate with its length, or
    /// the issuer key hash and the TBSCertificate with its length; followed by the precertificate.
    /// </summary>
    [Key(6)] public byte[] Payload { get; set; } = [];
}

/// <summary>A certificate of the chains, stored once however many entries refer to it.</summary>
[NmdbxEntity("certificates")]
[MessagePackObject]
public partial class ChainCertificate
{
    /// <summary>The SHA-256 of the DER certificate.</summary>
    [IgnoreMember, NmdbxPrimaryKey]
    public Fingerprint Sha256 { get; set; }

    /// <summary>The length of the DER certificate.</summary>
    [Key(0)] public int Length { get; set; }

    /// <summary>The LZ4 block of the DER certificate.</summary>
    [Key(1)] public byte[] Compressed { get; set; } = [];
}

/// <summary>The format of the database: a single record, which a database of another format doesn't open with.</summary>
[NmdbxEntity("format")]
[MessagePackObject]
public partial class StoreFormat
{
    [IgnoreMember, NmdbxPrimaryKey]
    public uint Id { get; set; }

    [Key(0)] public int Version { get; set; }
}

/// <summary>An LZ4 dictionary, which entries are compressed with.</summary>
[NmdbxEntity("dictionaries")]
[MessagePackObject]
public partial class CompressionDictionary
{
    [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)]
    public uint Id { get; set; }

    [Key(0)] public byte[] Content { get; set; } = [];

    [Key(1)] public long CreatedAt { get; set; }
}
