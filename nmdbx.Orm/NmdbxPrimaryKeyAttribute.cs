namespace nmdbx.Orm;

/// <summary>
/// Marks the property or the field of an entity whose value is the key of the entity in its map.
/// An entity has exactly one primary key.
/// </summary>
/// <remarks>
/// <para>
/// The supported types and the order of the keys in the map:
/// <list type="bullet">
/// <item><see cref="int"/>, <see cref="uint"/>, <see cref="long"/>, <see cref="ulong"/>: numeric order.
/// The map is created with <see cref="KeyMode.Ordinal"/> keys.</item>
/// <item><see cref="string"/>: byte-by-byte order of the UTF-8 encoding, which is the order of Unicode code points.</item>
/// <item><see cref="Guid"/>: byte-by-byte order of the big-endian encoding, which is the order of the
/// hexadecimal text form.</item>
/// <item><c>byte[]</c>: byte-by-byte order.</item>
/// <item>A type which implements <see cref="INmdbxKey{TSelf}"/>: byte-by-byte order of the encoding it makes.</item>
/// </list>
/// </para>
/// <para>
/// By default the key is stored only as the map key, and set from it when the entity is read, see
/// <see cref="StoreInValue"/>. Don't change the key of a stored entity: <c>Erase</c> it and <c>Insert</c> it again
/// with the new key.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class NmdbxPrimaryKeyAttribute : Attribute
{
    /// <summary>
    /// Whether the key is stored in the serialized entity too. False by default: the key is stored only as the key of
    /// the map, and the entity is read with the key set from the map key.
    /// </summary>
    /// <remarks>
    /// <para>
    /// With false, the member must be settable: a field which is not readonly, or a property with a <c>set</c>
    /// accessor (which can be private). Mark it with <c>[IgnoreMember]</c> if MessagePack would serialize it,
    /// i.e. if it's public or has <c>[Key]</c>. The source generator reports an error or a warning otherwise.
    /// </para>
    /// <para>
    /// Set it to true for a key which can't be set after the entity is created, such as a parameter of a positional
    /// record, an <c>init</c> property or a field of a readonly struct.
    /// </para>
    /// </remarks>
    public bool StoreInValue { get; set; }

    /// <summary>
    /// Whether an entity inserted with the key 0 gets the next number of the sequence of its map, from 1, which is set
    /// on the entity. For an <see cref="int"/>, <see cref="uint"/>, <see cref="long"/> or <see cref="ulong"/> key of a
    /// class, which can be set.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>Insert</c>, <c>TryInsert</c> and <c>Upsert</c> assign the key; <c>Update</c> doesn't, so it doesn't find an
    /// entity with the key 0. An entity written with a key of its own keeps it, and the sequence moves past it, so
    /// later numbers don't collide with it. The sequence moves only when the write succeeds: a failed insert sets the
    /// key back to 0 and leaves no gap. Erased keys aren't reused.
    /// </para>
    /// <para>
    /// The sequence is the one of <see cref="Txn.Sequence(MapHandle)"/>, so it's committed and aborted with the
    /// transaction. Clearing the table with <c>Clear</c> keeps it.
    /// </para>
    /// </remarks>
    public bool AutoIncrement { get; set; }

    /// <summary>
    /// Whether two entities can't have the same key, which is the default. Set it to false for a multi-map: any
    /// number of entities with the same key, accessed with <see cref="TxnEntityExtensions.MultiTable{TEntity}"/>.
    /// </summary>
    /// <remarks>
    /// An entity of a multi-map is identified by its key and all of its serialized bytes, so it can't have indexes or
    /// an <see cref="AutoIncrement"/> key, and it's changed by replacing it with
    /// <see cref="EntityMultiTable{TEntity}.Replace"/>. The entities of a key are ordered by their serialized bytes,
    /// and each is limited to the size of a key, about 2 KB with the default page size of 4 KB.
    /// </remarks>
    public bool Unique { get; set; } = true;
}
