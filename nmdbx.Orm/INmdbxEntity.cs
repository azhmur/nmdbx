namespace nmdbx.Orm;

/// <summary>
/// The mapping of an entity type to its map, which entities with a unique primary key
/// (<see cref="INmdbxEntity{TEntity}"/>) and multi-map ones (<see cref="INmdbxMultiEntity{TEntity}"/>) share. The source
/// generator of nmdbx.Orm implements it for each partial type marked with <see cref="NmdbxEntityAttribute"/>, from that
/// attribute and the <see cref="NmdbxPrimaryKeyAttribute"/> member, so it doesn't have to be implemented by hand.
/// </summary>
/// <typeparam name="TEntity">The entity type itself.</typeparam>
public interface INmdbxEntityMapping<TEntity>
    where TEntity : INmdbxEntityMapping<TEntity>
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
    /// Encodes a primary key the caller passed, into the buffer or, for a string too long for it, into an array rented
    /// from <see cref="System.Buffers.ArrayPool{T}"/>. The default implementation encodes the types of
    /// <see cref="EntityKeys"/>; the source generator overrides it for a key type which implements
    /// <see cref="INmdbxKey{TSelf}"/>, which it calls without boxing a value type.
    /// </summary>
    /// <typeparam name="TKey">The type of the primary key, checked by the caller.</typeparam>
    /// <param name="buffer">A buffer of <see cref="EntityKeys.BufferSize"/> bytes.</param>
    /// <param name="rented">The rented array, which the caller returns, or null.</param>
    static virtual ReadOnlySpan<byte> EncodeKeyValue<TKey>(TKey key, Span<byte> buffer, out byte[]? rented)
        => EntityKeys.EncodePooled(key, buffer, out rented);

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
}

/// <summary>
/// An entity type with a unique primary key, accessed with <see cref="TxnEntityExtensions.Table{TEntity}"/>. The source
/// generator of nmdbx.Orm implements it for each partial type marked with <see cref="NmdbxEntityAttribute"/>.
/// </summary>
/// <typeparam name="TEntity">The entity type itself.</typeparam>
public interface INmdbxEntity<TEntity> : INmdbxEntityMapping<TEntity>
    where TEntity : INmdbxEntity<TEntity>
{
    /// <summary>
    /// Whether the primary key is assigned from the sequence of the map, see
    /// <see cref="NmdbxPrimaryKeyAttribute.AutoIncrement"/>. False by default.
    /// </summary>
    static virtual bool AutoIncrement => false;

    /// <summary>Whether the integer primary key of an auto-incremented entity is 0, which means it's not assigned yet.</summary>
    static virtual bool IsKeyUnassigned(TEntity entity) => false;

    /// <summary>
    /// The integer primary key of an auto-incremented entity as a value of the sequence, or 0 if it's not positive,
    /// which the sequence doesn't count.
    /// </summary>
    static virtual ulong GetSequenceKey(TEntity entity) => 0;

    /// <summary>Sets the integer primary key of an auto-incremented entity, which fits the key type.</summary>
    static virtual void SetSequenceKey(ref TEntity entity, ulong key)
        => throw new NotSupportedException($"{typeof(TEntity).Name} has no auto-incremented key.");

    /// <summary>Whether the entities are stored compressed, see <see cref="NmdbxEntityAttribute.Compressed"/>. False by default.</summary>
    static virtual bool Compressed => false;

    /// <summary>The indexes of the entity type, given by <see cref="NmdbxIndexAttribute"/>. None by default.</summary>
    static virtual IReadOnlyList<EntityIndexInfo<TEntity>> Indexes => Array.Empty<EntityIndexInfo<TEntity>>();
}

/// <summary>
/// An entity type whose primary key isn't unique, accessed with <see cref="TxnEntityExtensions.MultiTable{TEntity}"/>:
/// its map holds any number of entities for a key, as with <c>MDBX_DUPSORT</c>. The source generator of nmdbx.Orm
/// implements it for each partial type marked with <see cref="NmdbxEntityAttribute"/> whose primary key has
/// <see cref="NmdbxPrimaryKeyAttribute.Unique"/> set to false.
/// </summary>
/// <typeparam name="TEntity">The entity type itself.</typeparam>
public interface INmdbxMultiEntity<TEntity> : INmdbxEntityMapping<TEntity>
    where TEntity : INmdbxMultiEntity<TEntity>;
