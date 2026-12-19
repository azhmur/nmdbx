namespace nmdbx.Orm;

/// <summary>
/// Marks a property or a field of an entity as indexed: the entities can be found by its value with
/// <see cref="EntityTable{TEntity}.Index{TValue}(System.Linq.Expressions.Expression{Func{TEntity, TValue}})"/>.
/// </summary>
/// <remarks>
/// <para>
/// An index is a map of its own, from the values to the primary keys, which the table keeps in sync with the entities.
/// Its values are of the types of primary keys, ordered the same way (see <see cref="NmdbxPrimaryKeyAttribute"/>), or
/// nullable ones: <see cref="int"/>?, <see cref="uint"/>?, <see cref="long"/>?, <see cref="ulong"/>?,
/// <see cref="Guid"/>? and a nullable value type which implements <see cref="INmdbxKey{TSelf}"/>. A null value, including a null <see cref="string"/> or <c>byte[]</c>, is not indexed.
/// </para>
/// <para>
/// A collection of such values, e.g. <c>List&lt;string&gt;</c> or <c>long[]</c>, is indexed by each of its distinct
/// elements, which aren't null: the entity is found by any of them. With <see cref="Unique"/>, no element can be in two
/// entities. A <c>byte[]</c> is a single value, not a collection.
/// </para>
/// <para>
/// A write transaction creates the map of a new index and fills it from the existing entities. Removing an index
/// leaves its map: drop it with <see cref="Txn.DropMap"/>, as adding the index back would find it outdated.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class NmdbxIndexAttribute : Attribute
{
    /// <summary>Indexes the member in the map named <c>"{entity map name}.{member name}"</c>.</summary>
    public NmdbxIndexAttribute()
    {
    }

    /// <summary>Indexes the member in the named map.</summary>
    /// <param name="dbiName">The name of the map which stores the index.</param>
    public NmdbxIndexAttribute(string dbiName) => this.DbiName = dbiName;

    /// <summary>The name of the map which stores the index, or null for the default one.</summary>
    public string? DbiName { get; }

    /// <summary>
    /// Whether two entities can't have the same value. Writing an entity with the value of another one throws
    /// <see cref="KeyExistsException"/>, and writes nothing.
    /// </summary>
    public bool Unique { get; set; }
}
