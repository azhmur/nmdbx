using MessagePack;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Entities;

/// <summary>A certificate of the chains, stored once however many entries refer to it, compressed.</summary>
[NmdbxEntity("certificates", Compressed = true)]
[MessagePackObject]
public partial class ChainCertificate
{
    /// <summary>The SHA-256 of the DER certificate.</summary>
    [IgnoreMember, NmdbxPrimaryKey]
    public Fingerprint Sha256 { get; set; }

    /// <summary>The DER certificate.</summary>
    [Key(0)] public byte[] Der { get; set; } = [];
}
