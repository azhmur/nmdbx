namespace nmdbx.Orm;

/// <summary>Encodes an indexed value with <see cref="EntityKeys"/>.</summary>
/// <param name="buffer">A buffer of <see cref="EntityKeys.BufferSize"/> bytes.</param>
/// <returns>false if the value is null, which is not indexed.</returns>
public delegate bool EntityValueEncoder<in TValue>(TValue value, Span<byte> buffer, out ReadOnlySpan<byte> key);

/// <summary>
/// Adds the elements of the collection of an entity to the writer. The source generator of nmdbx.Orm creates one for
/// each collection index, which enumerates the collection by its own type, e.g. with the struct enumerator of a
/// <see cref="List{T}"/>, so enumerating allocates nothing.
/// </summary>
public delegate void EntityElementsWriter<in TEntity, TValue>(TEntity entity, ref EntityIndexWriter<TValue> writer);

/// <summary>Takes the values of an index, see <see cref="EntityElementsWriter{TEntity, TValue}"/>.</summary>
public ref struct EntityIndexWriter<TValue>
{
    private readonly ref IndexValueSet values;
    private readonly EntityValueEncoder<TValue> encoder;
    private readonly Span<byte> buffer;

    internal EntityIndexWriter(ref IndexValueSet values, EntityValueEncoder<TValue> encoder, Span<byte> buffer)
    {
        this.values = ref values;
        this.encoder = encoder;
        this.buffer = buffer;
    }

    /// <summary>Adds the value, unless it's null, which is not indexed.</summary>
    public readonly void Add(TValue value)
    {
        if (this.encoder(value, this.buffer, out var key))
        {
            this.values.Add(key);
        }
    }
}

/// <summary>
/// An index of an entity type, given by <see cref="NmdbxIndexAttribute"/>. The source generator of nmdbx.Orm creates
/// them for <see cref="INmdbxEntity{TEntity}.Indexes"/>, typed as <see cref="EntityIndexInfo{TEntity, TValue}"/>.
/// </summary>
public abstract class EntityIndexInfo<TEntity>
{
    private protected EntityIndexInfo(string member, string mapName, bool unique, KeyMode keyMode, Type valueType, bool isCollection)
    {
        this.Member = member;
        this.MapName = mapName;
        this.Unique = unique;
        this.KeyMode = keyMode;
        this.ValueType = valueType;
        this.IsCollection = isCollection;
    }

    /// <summary>The name of the indexed property or field.</summary>
    public string Member { get; }

    /// <summary>The name of the map which stores the index.</summary>
    public string MapName { get; }

    /// <summary>Whether two entities can't have the same value, or the same element of a collection.</summary>
    public bool Unique { get; }

    /// <summary>The kind of keys of the map, given by the type of the values.</summary>
    public KeyMode KeyMode { get; }

    /// <summary>The type of the indexed values: of the member, or of the elements of a collection member.</summary>
    public Type ValueType { get; }

    /// <summary>
    /// Whether the member is a collection, whose distinct elements are indexed: an entity is found by each of them.
    /// </summary>
    public bool IsCollection { get; }

    /// <summary>
    /// Adds the encoded values the entity is indexed by to the set: none, one, or one per element of a collection,
    /// which can repeat.
    /// </summary>
    internal abstract void AddValues(TEntity entity, ref IndexValueSet values);

    /// <summary>Encodes the value of a member which is not a collection, without allocating.</summary>
    /// <param name="buffer">A buffer of <see cref="EntityKeys.BufferSize"/> bytes.</param>
    /// <returns>false if the value is null, which is not indexed.</returns>
    internal abstract bool TryEncodeScalar(TEntity entity, Span<byte> buffer, out ReadOnlySpan<byte> key);

    public override string ToString() => $"{typeof(TEntity).Name}.{this.Member} (\"{this.MapName}\")";
}

/// <summary>
/// An index of an entity type with values of type <typeparamref name="TValue"/>: of a member of that type, or of a
/// collection member with elements of that type. The source generator of nmdbx.Orm creates one for each member
/// marked with <see cref="NmdbxIndexAttribute"/>, which the member it generates for the table, e.g.
/// <c>people.ByEmail</c>, passes to <see cref="EntityTable{TEntity}.Index{TValue}(EntityIndexInfo{TEntity, TValue})"/>.
/// </summary>
public sealed class EntityIndexInfo<TEntity, TValue> : EntityIndexInfo<TEntity>
{
    private readonly Func<TEntity, TValue>? getter;
    private readonly Func<TEntity, IEnumerable<TValue>?>? elements;
    private readonly EntityElementsWriter<TEntity, TValue>? writer;
    private readonly EntityValueEncoder<TValue> valueEncoder;

    /// <summary>Creates the index of a member of type <typeparamref name="TValue"/>.</summary>
    /// <param name="getter">Reads the value of an entity.</param>
    /// <param name="valueEncoder">Encodes a value.</param>
    public EntityIndexInfo(string member, string mapName, bool unique, KeyMode keyMode, Func<TEntity, TValue> getter,
        EntityValueEncoder<TValue> valueEncoder)
        : base(member, mapName, unique, keyMode, typeof(TValue), isCollection: false)
    {
        this.getter = getter;
        this.valueEncoder = valueEncoder;
    }

    private EntityIndexInfo(string member, string mapName, bool unique, KeyMode keyMode,
        Func<TEntity, IEnumerable<TValue>?> elements, EntityValueEncoder<TValue> valueEncoder,
        EntityElementsWriter<TEntity, TValue>? writer)
        : base(member, mapName, unique, keyMode, typeof(TValue), isCollection: true)
    {
        this.elements = elements;
        this.valueEncoder = valueEncoder;
        this.writer = writer;
    }

    /// <summary>Creates the index of a collection member with elements of type <typeparamref name="TValue"/>.</summary>
    /// <param name="elements">Reads the collection of an entity, which can be null.</param>
    /// <param name="valueEncoder">Encodes an element.</param>
    /// <param name="writer">
    /// Adds the elements of an entity without allocating, or null to enumerate <paramref name="elements"/>.
    /// </param>
    public static EntityIndexInfo<TEntity, TValue> ForCollection(string member, string mapName, bool unique,
        KeyMode keyMode, Func<TEntity, IEnumerable<TValue>?> elements, EntityValueEncoder<TValue> valueEncoder,
        EntityElementsWriter<TEntity, TValue>? writer = null)
        => new(member, mapName, unique, keyMode, elements, valueEncoder, writer);

    /// <summary>
    /// The values the entity is indexed by: the value of the member unless it's null, or the elements of the
    /// collection which are not null.
    /// </summary>
    public IEnumerable<TValue> GetValues(TEntity entity)
    {
        if (this.getter is not null)
        {
            return this.getter(entity) is { } value ? [value] : [];
        }

        return this.elements!(entity) is { } collection ? collection.Where(element => element is not null) : [];
    }

    /// <inheritdoc cref="EntityValueEncoder{TValue}"/>
    public bool TryEncodeValue(TValue value, Span<byte> buffer, out ReadOnlySpan<byte> key)
        => this.valueEncoder(value, buffer, out key);

    internal override bool TryEncodeScalar(TEntity entity, Span<byte> buffer, out ReadOnlySpan<byte> key)
        => this.getter is not null
            ? this.valueEncoder(this.getter(entity), buffer, out key)
            : throw new InvalidOperationException($"{this} is the index of a collection.");

    internal override void AddValues(TEntity entity, ref IndexValueSet values)
    {
        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        if (this.getter is not null)
        {
            if (this.valueEncoder(this.getter(entity), buffer, out var key))
            {
                values.Add(key);
            }

            return;
        }

        if (this.writer is not null)
        {
            var indexWriter = new EntityIndexWriter<TValue>(ref values, this.valueEncoder, buffer);
            this.writer(entity, ref indexWriter);
            return;
        }

        if (this.elements!(entity) is not { } collection)
        {
            return;
        }

        foreach (var element in collection)
        {
            if (this.valueEncoder(element, buffer, out var key))
            {
                values.Add(key);
            }
        }
    }
}
