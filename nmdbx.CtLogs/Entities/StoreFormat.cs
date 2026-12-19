using MessagePack;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Entities;

/// <summary>The format of the database: a single record, which a database of another format doesn't open with.</summary>
[NmdbxEntity("format")]
[MessagePackObject]
public partial class StoreFormat
{
    [IgnoreMember, NmdbxPrimaryKey]
    public uint Id { get; set; }

    [Key(0)] public int Version { get; set; }
}
