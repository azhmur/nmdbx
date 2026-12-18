using MessagePack;

namespace nmdbx.Orm;

public static class TxnEntityExtensions
{
    /// <summary>
    /// Returns the table of the entities of type <typeparamref name="TEntity"/>, a partial type marked with
    /// <see cref="NmdbxEntityAttribute"/>, in the transaction.
    /// A read-write transaction creates its map if it doesn't exist yet.
    /// </summary>
    /// <remarks>
    /// The map is a named one, so open the environment with <see cref="ExtraRuntimeOption.MaxMaps"/> large enough
    /// for all the entity types.
    /// </remarks>
    /// <param name="options">
    /// The options to serialize the entities with, <see cref="MessagePackSerializerOptions.Default"/> if null.
    /// Use the same options for every access to a map.
    /// </param>
    /// <exception cref="IncompatibleOperationException">
    /// The map exists with another kind of keys, e.g. the type of the primary key changed.
    /// </exception>
    public static EntityTable<TEntity> Table<TEntity>(this Txn txn, MessagePackSerializerOptions? options = null)
        where TEntity : INmdbxEntity<TEntity>
        => new(txn, options ?? MessagePackSerializerOptions.Default);

    /// <summary>
    /// Returns the table of the entities of type <typeparamref name="TEntity"/>, whose primary key isn't unique (see
    /// <see cref="NmdbxPrimaryKeyAttribute.Unique"/>), in the transaction. A read-write transaction creates its map if
    /// it doesn't exist yet.
    /// </summary>
    /// <inheritdoc cref="Table{TEntity}" path="/remarks"/>
    /// <inheritdoc cref="Table{TEntity}" path="/param"/>
    /// <exception cref="IncompatibleOperationException">
    /// The map exists with another kind of keys or values, e.g. it was the map of entities with a unique key.
    /// </exception>
    public static EntityMultiTable<TEntity> MultiTable<TEntity>(this Txn txn, MessagePackSerializerOptions? options = null)
        where TEntity : INmdbxMultiEntity<TEntity>
        => new(txn, options ?? MessagePackSerializerOptions.Default);
}
