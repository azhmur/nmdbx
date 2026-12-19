using MessagePack;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Entities;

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
    /// The bytes stored for the entries, compressed, and for the logged certificates and their metadata they stored
    /// first, which entries of other logs may share; without the chain certificates.
    /// </summary>
    [Key(11)] public ulong StoredBytes { get; set; }

    /// <summary>When the log last had entries stored, in Unix milliseconds.</summary>
    [Key(12)] public long UpdatedAt { get; set; }

    [IgnoreMember] public ulong Downloaded => this.NextIndex - this.FirstIndex;
}
