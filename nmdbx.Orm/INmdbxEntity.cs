namespace nmdbx.Orm;

/// <summary>
/// The mapping of an entity type to its map. The source generator of nmdbx.Orm implements it for each partial type
/// marked with <see cref="NmdbxEntityAttribute"/>, from that attribute and the <see cref="NmdbxPrimaryKeyAttribute"/>
/// member, so it doesn't have to be implemented by hand.
/// </summary>
/// <typeparam name="TEntity">The entity type itself.</typeparam>
public interface INmdbxEntity<TEntity>
    where TEntity : INmdbxEntity<TEntity>
{
    /// <summary>The name of the map which stores the entities.</summary>
    static abstract string MapName { get; }

    /// <summary>The kind of keys of the map, given by the type of the primary key.</summary>
    static abstract KeyMode KeyMode { get; }

    /// <summary>The type of the primary key.</summary>
    static abstract Type KeyType { get; }

    /// <summary>Encodes the primary key of the entity with <see cref="EntityKeys"/>.</summary>
    /// <param name="buffer">A buffer of <see cref="EntityKeys.BufferSize"/> bytes.</param>
    static abstract ReadOnlySpan<byte> EncodeKey(TEntity entity, Span<byte> buffer);

    /// <summary>
    /// Sets the primary key of a read entity from the map key, decoded with <see cref="EntityKeys"/>. The default
    /// implementation does nothing, for entities which store the key in the serialized entity too, see
    /// <see cref="NmdbxPrimaryKeyAttribute.StoreInValue"/>.
    /// </summary>
    static virtual void SetKey(ref TEntity entity, ReadOnlySpan<byte> key)
    {
    }

    /// <summary>
    /// Sets the primary key of an entity read by its key, from the key the caller passed, which saves decoding it.
    /// The default implementation calls <see cref="SetKey"/> with the encoded key.
    /// </summary>
    /// <typeparam name="TKey">The type of the primary key, checked by the caller.</typeparam>
    static virtual void SetKeyValue<TKey>(ref TEntity entity, TKey key, ReadOnlySpan<byte> encodedKey)
        => TEntity.SetKey(ref entity, encodedKey);

    /// <summary>The indexes of the entity type, given by <see cref="NmdbxIndexAttribute"/>. None by default.</summary>
    static virtual IReadOnlyList<EntityIndexInfo<TEntity>> Indexes => Array.Empty<EntityIndexInfo<TEntity>>();
}
