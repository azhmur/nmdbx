using MessagePack;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Entities;

/// <summary>
/// A certificate or a precertificate which logs logged, stored once however many entries of however many logs refer to
/// it: the part of their leaves they have in common, and the precertificate.
/// </summary>
/// <remarks>
/// <para>
/// The primary key is the order they were stored in, so the table is appended at its end and its pages stay full;
/// <see cref="LoggedCertificateIds"/> finds one by its fingerprint, with pages of small records of which random inserts
/// leave a part empty.
/// </para>
/// <para>
/// Compressed with the dictionary nmdbx.Orm builds from the first ones, which holds the structure and the names common
/// to certificates; the signed entry and the precertificate, which both have the TBSCertificate, are compressed
/// together, so it's stored about once.
/// </para>
/// </remarks>
[NmdbxEntity("logged_certificates", Compressed = true)]
[MessagePackObject]
public partial class LoggedCertificate
{
    [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)]
    public ulong Id { get; set; }

    /// <summary>
    /// The SHA-256 of the certificate, or of the precertificate: the fingerprint crt.sh and others show, which
    /// <see cref="LoggedCertificateIds"/> maps to the ID.
    /// </summary>
    [Key(0)] public Fingerprint Sha256 { get; set; }

    [Key(1)] public EntryFormat Format { get; set; }

    /// <summary>
    /// For a precertificate, the first 8 bytes of the SHA-256 of the signed entry, as a number: so a log which made
    /// another TBSCertificate or issuer key hash of the same precertificate isn't given this one. 0 for a certificate.
    /// </summary>
    [Key(2)] public ulong Check { get; set; }

    /// <summary>
    /// The signed entry of the leaves, as in a TimestampedEntry: the certificate with its length, or the issuer key hash
    /// and the TBSCertificate with its length.
    /// </summary>
    [Key(3)] public byte[] SignedEntry { get; set; } = [];

    /// <summary>The precertificate; empty for a certificate.</summary>
    [Key(4)] public byte[] Precertificate { get; set; } = [];
}

/// <summary>
/// The <see cref="LoggedCertificate.Check"/> of a logged certificate, read without its signed entry and precertificate,
/// which are skipped rather than allocated.
/// </summary>
[MessagePackObject]
public struct LoggedCertificateCheck
{
    [Key(2)] public ulong Check { get; set; }
}
