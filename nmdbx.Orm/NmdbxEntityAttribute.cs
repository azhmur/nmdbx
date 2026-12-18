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
}
