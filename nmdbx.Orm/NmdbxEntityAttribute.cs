namespace nmdbx.Orm;

/// <summary>
/// Marks a class or a struct as an entity stored in the named map (table) of the database.
/// One member of the entity is marked with <see cref="NmdbxPrimaryKeyAttribute"/>.
/// </summary>
/// <remarks>
/// <para>
/// The type, and the types it's nested in, must be partial and not generic: the source generator of nmdbx.Orm
/// implements <see cref="INmdbxEntity{TEntity}"/> for it, and reports a mapping error at compile time.
/// </para>
/// <para>
/// The entity is stored as its MessagePack serialization, so it has to be serializable by MessagePack for C#,
/// e.g. marked with <c>[MessagePackObject]</c> and its members with <c>[Key]</c>.
/// Access the entities with <see cref="TxnEntityExtensions.Table{TEntity}"/>.
/// </para>
/// </remarks>
/// <param name="dbiName">The name of the map which stores the entities.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class NmdbxEntityAttribute(string dbiName) : Attribute
{
    /// <summary>The name of the map which stores the entities.</summary>
    public string DbiName { get; } = !string.IsNullOrEmpty(dbiName)
        ? dbiName
        : throw new ArgumentException("The map name must not be empty.", nameof(dbiName));

    /// <summary>
    /// Whether the entities are stored compressed with LZ4: with a dictionary the entity type gets once it has written
    /// 16,384 of them, trained from samples of their serialized values and kept in the map
    /// <c>nmdbx.dictionaries</c>. An entity is read as usual. False by default; not for an entity whose primary key
    /// isn't unique.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Before the dictionary exists, entities are compressed without one. An entity which compression doesn't make
    /// smaller is stored serialized, as without compression, so small entities cost nothing more. Compression can be
    /// turned on and off for an existing map: its entities are read either way.
    /// </para>
    /// <para>
    /// The dictionary is trained from 4,096 entities, every 4th of the first 16,384 written, from the first 4 KB of each:
    /// with FastCover, it holds the strings most frequent in all of them. It serves the values which share structure and
    /// text, e.g. names and strings, rather than random bytes such as hashes and keys. A
    /// process has one dictionary of an entity type for all the databases it opens: each database gets a copy of it.
    /// </para>
    /// </remarks>
    public bool Compressed { get; set; }
}
