using MessagePack;
using nmdbx.Orm;

namespace nmdbx.Benchmarks;

/// <summary>A small entity without indexes.</summary>
[NmdbxEntity("items")]
[MessagePackObject]
public partial class Item
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public long Id { get; set; }

    [Key(0)]
    public string Name { get; set; } = "";

    [Key(1)]
    public int Value { get; set; }
}

/// <summary>An entity with a unique index, a non-unique one and a nullable one, so writes update three index maps.</summary>
[NmdbxEntity("people")]
[MessagePackObject]
public partial class Person
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public int Id { get; set; }

    [Key(0)]
    [NmdbxIndex(Unique = true)]
    public string? Email { get; set; }

    [Key(1)]
    [NmdbxIndex]
    public string City { get; set; } = "";

    [Key(2)]
    [NmdbxIndex]
    public int? Age { get; set; }
}
