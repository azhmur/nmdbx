using System.Buffers;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using MessagePack;

namespace nmdbx.Orm;

/// <summary>
/// The entities of type <typeparamref name="TEntity"/> in a transaction: the map named by its
/// <see cref="NmdbxEntityAttribute"/>, keyed by its <see cref="NmdbxPrimaryKeyAttribute"/> member and holding
/// the entities serialized with MessagePack. Returned by <see cref="TxnEntityExtensions.Table{TEntity}"/>.
/// </summary>
/// <remarks>
/// <para>
/// Use the table only while its transaction is active. The returned entities are deserialized copies, which stay
/// valid after the transaction ends; changing one changes nothing in the database until it is written back with
/// <see cref="Update"/> or <see cref="Upsert"/>.
/// </para>
/// <para>
/// The writes keep the indexes of the entity (see <see cref="NmdbxIndexAttribute"/>) in sync. A write which fails,
/// e.g. on a value of a unique index, changes nothing.
/// </para>
/// <para>
/// A table is a small value, which allocates nothing in a read-only transaction, and only the handles of the index
/// maps once per read-write one. Its <c>default</c> value is not usable. The maps a table opens are remembered for
/// its transaction, so taking the table again in the same transaction doesn't open them again: don't drop or rename
/// the maps of an entity in a transaction which uses its table.
/// </para>
/// </remarks>
public readonly struct EntityTable<TEntity>
    where TEntity : INmdbxEntity<TEntity>
{
    // Serialization buffers kept for reuse, unless they grew larger than this.
    private const int MaxCachedBufferSize = 1024 * 1024;

    [ThreadStatic]
    private static ArrayBufferWriter<byte>? cachedBuffer;

    // The maps the last table of this thread opened, for the next table of the same transaction.
    [ThreadStatic]
    private static OpenedMaps? openedMaps;

    private readonly Txn? txn;
    private readonly MessagePackSerializerOptions options;
    private readonly MapHandle map;
    private readonly bool exists;

    // The maps of the indexes, which a read-write transaction opens (and creates) for its writes. Null for an entity
    // without indexes, and in a read-only transaction, which opens the map of an index when it's used.
    private readonly MapHandle[]? indexMaps;

    internal EntityTable(Txn txn, MessagePackSerializerOptions options)
    {
        this.txn = txn;
        this.options = options;

        // The same transaction object, at the same snapshot and in the same mode: Checkpoint, Amend and
        // CommitEmbarkRead change one of these.
        var id = txn.Id;
        var readOnly = txn.IsReadOnly;
        if (openedMaps is { } opened && ReferenceEquals(opened.Txn, txn) && opened.Id == id && opened.ReadOnly == readOnly)
        {
            (this.map, this.exists, this.indexMaps) = (opened.Map, opened.Exists, opened.IndexMaps);
            return;
        }

        this.exists = OpenMap(txn, TEntity.MapName, TEntity.KeyMode, ValueMode.Single, out this.map, out _);

        var infos = TEntity.Indexes;
        if (infos.Count != 0 && !readOnly)
        {
            var maps = new MapHandle[infos.Count];
            List<int>? created = null;
            for (var i = 0; i < infos.Count; i++)
            {
                OpenMap(txn, infos[i].MapName, infos[i].KeyMode, IndexValueMode(infos[i]), out maps[i], out var isNew);
                if (isNew)
                {
                    (created ??= []).Add(i);
                }
            }

            this.indexMaps = maps;

            // A new index of existing entities: added to the entity type after they were written.
            if (created is not null && this.Count != 0)
            {
                this.Build(created);
            }
        }

        opened = openedMaps ??= new OpenedMaps();
        (opened.Txn, opened.Id, opened.ReadOnly) = (txn, id, readOnly);
        (opened.Map, opened.Exists, opened.IndexMaps) = (this.map, this.exists, this.indexMaps);
    }

    /// <summary>The name of the map which stores the entities, given by <see cref="NmdbxEntityAttribute"/>.</summary>
    public static string MapName => TEntity.MapName;

    /// <summary>The transaction the table is used in.</summary>
    public Txn Txn => this.txn ?? throw Uninitialized();

    /// <summary>The options the entities are serialized with.</summary>
    public MessagePackSerializerOptions Options => this.txn is not null ? this.options : throw Uninitialized();

    /// <summary>
    /// Whether the map exists. A read-only transaction doesn't create a missing map, and sees it as an empty table.
    /// </summary>
    public bool Exists => this.txn is not null ? this.exists : throw Uninitialized();

    /// <summary>The handle of the map, for using it with the API of <see cref="nmdbx.Txn"/> and <see cref="Cursor"/>.</summary>
    /// <exception cref="InvalidOperationException">The map doesn't exist, see <see cref="Exists"/>.</exception>
    public MapHandle Map => this.Exists
        ? this.map
        : throw new InvalidOperationException($"The map \"{TEntity.MapName}\" doesn't exist.");

    /// <summary>The number of entities in the table.</summary>
    public ulong Count => this.Exists ? this.Txn.GetMapStat(this.map).ms_entries : 0;

    /// <summary>The indexes of the entity type, see <see cref="NmdbxIndexAttribute"/>.</summary>
    public IReadOnlyList<EntityIndexInfo<TEntity>> Indexes => TEntity.Indexes;

    /// <summary>Inserts a new entity.</summary>
    /// <exception cref="KeyExistsException">
    /// An entity with the same key already exists, or with the same value of a unique index.
    /// </exception>
    public void Insert(TEntity entity) => this.Put(entity, PutMode.Insert);

    /// <summary>Same as <see cref="Insert"/>, but doesn't fail if an entity with the same key already exists.</summary>
    /// <returns>false if an entity with the same key already exists, which is left unchanged.</returns>
    /// <exception cref="KeyExistsException">An entity with the same value of a unique index exists.</exception>
    public bool TryInsert(TEntity entity) => this.Put(entity, PutMode.TryInsert);

    /// <summary>Inserts the entity, or overwrites the existing one with the same key.</summary>
    /// <inheritdoc cref="TryInsert" path="/exception"/>
    public void Upsert(TEntity entity) => this.Put(entity, PutMode.Upsert);

    /// <summary>Overwrites the existing entity with the same key.</summary>
    /// <exception cref="NotFoundException">No entity with the same key exists.</exception>
    /// <inheritdoc cref="TryInsert" path="/exception"/>
    public void Update(TEntity entity) => this.Put(entity, PutMode.Update);

    /// <summary>Returns the entity with the key.</summary>
    /// <typeparam name="TKey">The type of the primary key of the entity.</typeparam>
    /// <exception cref="NotFoundException">No entity with the key exists.</exception>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is not the type of the primary key.</exception>
    public TEntity Get<TKey>(TKey key)
        => this.TryGet(key, out var entity)
            ? entity
            : throw new NotFoundException(MDBX_error.MDBX_NOTFOUND,
                $"No {typeof(TEntity).Name} with the key {key} is found in \"{TEntity.MapName}\".");

    /// <summary>Same as <see cref="Get{TKey}"/>, but returns false if no entity with the key exists.</summary>
    /// <inheritdoc cref="Get{TKey}" path="/typeparam"/>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is not the type of the primary key.</exception>
    public bool TryGet<TKey>(TKey key, [MaybeNullWhen(false)] out TEntity entity)
    {
        this.CheckKeyType<TKey>();

        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        var encodedKey = TEntity.EncodeKeyValue(key, buffer, out var rented);
        try
        {
            if (!this.Exists || !this.Txn.TryGet(this.map, encodedKey, out var value))
            {
                entity = default;
                return false;
            }

            // The key the caller passed, rather than one decoded from the map.
            entity = this.Deserialize(value);
            TEntity.SetKeyValue(ref entity, key, encodedKey);
            return true;
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    /// <summary>
    /// Same as <see cref="TryGet{TKey}"/>, but reads the entity as <typeparamref name="TProjection"/>: a MessagePack type
    /// with some of the members of the entity, under the same keys, e.g. its small ones rather than all of them. The
    /// members it doesn't have are skipped rather than read, so their arrays and strings aren't allocated; a compressed
    /// value is still decompressed whole.
    /// </summary>
    /// <remarks>The primary key, which isn't in the value, isn't set.</remarks>
    /// <inheritdoc cref="Get{TKey}" path="/typeparam"/>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is not the type of the primary key.</exception>
    public bool TryGetAs<TKey, TProjection>(TKey key, [MaybeNullWhen(false)] out TProjection projection)
    {
        this.CheckKeyType<TKey>();

        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        var encodedKey = TEntity.EncodeKeyValue(key, buffer, out var rented);
        try
        {
            return this.TryReadByKeyAs(encodedKey, out projection);
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    /// <summary>Whether an entity with the key exists.</summary>
    /// <inheritdoc cref="Get{TKey}" path="/typeparam"/>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is not the type of the primary key.</exception>
    public bool Contains<TKey>(TKey key)
    {
        this.CheckKeyType<TKey>();

        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        var encodedKey = TEntity.EncodeKeyValue(key, buffer, out var rented);
        try
        {
            return this.Exists && this.Txn.TryGet(this.map, encodedKey, out _);
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    /// <summary>
    /// The length of the value the entity with the key is stored as: its serialization, or the compressed one, see
    /// <see cref="NmdbxEntityAttribute.Compressed"/>.
    /// </summary>
    /// <inheritdoc cref="Get{TKey}" path="/typeparam"/>
    /// <returns>false if no entity with the key exists.</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is not the type of the primary key.</exception>
    public bool TryGetStoredLength<TKey>(TKey key, out int length)
    {
        this.CheckKeyType<TKey>();

        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        var encodedKey = TEntity.EncodeKeyValue(key, buffer, out var rented);
        try
        {
            if (!this.Exists || !this.Txn.TryGet(this.map, encodedKey, out var value))
            {
                length = 0;
                return false;
            }

            length = value.Length;
            return true;
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    /// <summary>Deletes the entity with the key.</summary>
    /// <inheritdoc cref="Get{TKey}" path="/typeparam"/>
    /// <returns>false if no entity with the key exists.</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is not the type of the primary key.</exception>
    public bool Erase<TKey>(TKey key)
    {
        this.CheckKeyType<TKey>();

        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        var encodedKey = TEntity.EncodeKeyValue(key, buffer, out var rented);
        try
        {
            return this.Erase(encodedKey);
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    private bool Erase(ReadOnlySpan<byte> encodedKey)
    {
        if (TEntity.Indexes.Count == 0)
        {
            return this.Txn.Erase(this.Map, encodedKey);
        }

        var indexMaps = this.WritableIndexMaps();
        if (!this.Txn.TryGet(this.Map, encodedKey, out var value))
        {
            return false;
        }

        var old = this.Read(encodedKey, value);
        var infos = TEntity.Indexes;
        Span<byte> indexBuffer = stackalloc byte[EntityKeys.BufferSize];
        for (var i = 0; i < indexMaps.Length; i++)
        {
            if (!infos[i].IsCollection)
            {
                if (infos[i].TryEncodeScalar(old, indexBuffer, out var oldValue))
                {
                    this.Txn.Erase(indexMaps[i], oldValue, encodedKey);
                }

                continue;
            }

            var oldValues = default(IndexValueSet);
            try
            {
                infos[i].AddValues(old, ref oldValues);
                oldValues.SortDistinct();
                for (var j = 0; j < oldValues.Count; j++)
                {
                    this.Txn.Erase(indexMaps[i], oldValues[j], encodedKey);
                }
            }
            finally
            {
                oldValues.Dispose();
            }
        }

        return this.Txn.Erase(this.Map, encodedKey);
    }

    /// <summary>Deletes all the entities and their indexes, keeping the maps.</summary>
    public void Clear()
    {
        // Emptying a map resets its sequence, which auto-incremented keys keep, so they aren't given again.
        var sequence = TEntity.AutoIncrement ? this.Txn.Sequence(this.Map) : 0;
        this.Txn.ClearMap(this.Map);
        if (sequence != 0)
        {
            this.Txn.Sequence(this.map, sequence - this.Txn.Sequence(this.map));
        }

        if (TEntity.Indexes.Count != 0)
        {
            foreach (var indexMap in this.WritableIndexMaps())
            {
                this.Txn.ClearMap(indexMap);
            }
        }
    }

    /// <summary>
    /// Returns the index, given by its definition. The members the source generator makes for the table, e.g.
    /// <c>people.ByEmail</c>, call it with the generated definitions, which allocates nothing.
    /// </summary>
    /// <remarks>
    /// In a read-only transaction, each call opens the map of the index: keep the returned index for repeated use.
    /// </remarks>
    /// <typeparam name="TValue">The type of the indexed member.</typeparam>
    /// <exception cref="ArgumentException">The index is not one of <see cref="Indexes"/>.</exception>
    public EntityIndex<TEntity, TValue> Index<TValue>(EntityIndexInfo<TEntity, TValue> index)
    {
        ArgumentNullException.ThrowIfNull(index);

        var infos = TEntity.Indexes;
        for (var i = 0; i < infos.Count; i++)
        {
            if (ReferenceEquals(infos[i], index))
            {
                return this.CreateIndex<TValue>(i, index);
            }
        }

        throw new ArgumentException($"{index} is not an index of {typeof(TEntity).Name}.", nameof(index));
    }

    /// <summary>Returns the index of the member, given as a lambda which reads it, e.g. <c>user =&gt; user.Email</c>.</summary>
    /// <remarks>
    /// Each call builds an expression tree, which allocates. Prefer the member the source generator makes for the
    /// table, e.g. <c>people.ByEmail</c>.
    /// </remarks>
    /// <typeparam name="TValue">The type of the member.</typeparam>
    /// <exception cref="ArgumentException">The lambda doesn't read a member, or the member has no index.</exception>
    public EntityIndex<TEntity, TValue> Index<TValue>(Expression<Func<TEntity, TValue>> member)
        => member.Body is MemberExpression { Expression: ParameterExpression } access
            ? this.Index<TValue>(access.Member.Name)
            : throw new ArgumentException(
                $"The lambda must read an indexed member of {typeof(TEntity).Name}, e.g. entity => entity.Name.",
                nameof(member));

    /// <summary>Returns the index of the member, given by its name, e.g. one which is not public.</summary>
    /// <typeparam name="TValue">The type of the member, or the same type without <see cref="Nullable{T}"/>.</typeparam>
    /// <exception cref="ArgumentException">
    /// The member has no index, or <typeparamref name="TValue"/> is not its type.
    /// </exception>
    public EntityIndex<TEntity, TValue> Index<TValue>(string member)
    {
        var infos = TEntity.Indexes;
        for (var i = 0; i < infos.Count; i++)
        {
            var info = infos[i];
            if (info.Member != member)
            {
                continue;
            }

            var valueType = Nullable.GetUnderlyingType(info.ValueType) ?? info.ValueType;
            if ((Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue)) != valueType)
            {
                throw new ArgumentException(
                    $"The index of {typeof(TEntity).Name}.{member} has {TypeName(info.ValueType)} values, "
                    + $"not {TypeName(typeof(TValue))}.", nameof(member));
            }

            return this.CreateIndex<TValue>(i, info);
        }

        throw new ArgumentException(
            $"{typeof(TEntity).Name}.{member} is not marked with [{nameof(NmdbxIndexAttribute)}].", nameof(member));
    }

    /// <summary>
    /// Enumerates the entities in the order of their keys, see <see cref="NmdbxPrimaryKeyAttribute"/>.
    /// Each entity is read as the enumeration reaches it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Finish or dispose the enumeration before the transaction ends. A <c>foreach</c> over it allocates only the
    /// entities; LINQ boxes the enumerator.
    /// </para>
    /// <para>
    /// In a read-only transaction, the records are read from the map in batches, which makes a scan faster: don't
    /// park the transaction (<see cref="nmdbx.Txn.ParkReading"/>) while enumerating. A read-write transaction reads one
    /// record per step, so the entities can be written while enumerating.
    /// </para>
    /// </remarks>
    public Enumerable All() => new(this);

    /// <summary>Reads the next entity: a new one, or into <paramref name="entity"/> itself to reuse it.</summary>
    private bool TryRead(Cursor cursor, MoveOperation operation, bool reuse, ref TEntity entity)
    {
        if (!cursor.Move(operation, out var key, out var value))
        {
            return false;
        }

        entity = this.Materialize(key, value, reuse, entity);
        return true;
    }

    /// <summary>Deserializes the record: into a new entity, or into <paramref name="entity"/> itself to reuse it.</summary>
    private TEntity Materialize(ReadOnlySpan<byte> key, ReadOnlySpan<byte> value, bool reuse, TEntity entity)
        => reuse ? this.Populate(key, value, entity) : this.Read(key, value);

    private EntityIndex<TEntity, TValue> CreateIndex<TValue>(int position, EntityIndexInfo<TEntity> info)
    {
        MapHandle indexMap;
        bool indexExists;
        if (this.indexMaps is not null)
        {
            (indexMap, indexExists) = (this.indexMaps[position], true);
        }
        else
        {
            // A read-only transaction, or a default table, which fails here.
            indexExists = OpenMap(this.Txn, info.MapName, info.KeyMode, IndexValueMode(info), out indexMap, out _);
        }

        return new EntityIndex<TEntity, TValue>(this, info, indexMap, indexExists, IndexValueMode(info));
    }

    /// <summary>The maps of the indexes, for a write, which only a read-write transaction can make.</summary>
    private MapHandle[] WritableIndexMaps()
        => this.indexMaps ?? throw (this.Txn.IsReadOnly
            ? new PermissionDeniedOrNotWriteableException(
                (MDBX_error)(OperatingSystem.IsWindows() ? 5 : 13), "The transaction is read-only.")
            : new InvalidOperationException($"{typeof(TEntity).Name} has no indexes."));

    private static ValueMode IndexValueMode(EntityIndexInfo<TEntity> info)
        => info.Unique ? ValueMode.Single : EntityKeys.MultiValueMode(TEntity.KeyType);

    private static InvalidOperationException Uninitialized()
        => new($"The table of {typeof(TEntity).Name} is a default value: get one with Txn.Table<{typeof(TEntity).Name}>().");

    private bool Put(TEntity entity, PutMode mode)
    {
        if (entity is null)
        {
            throw new ArgumentNullException(nameof(entity));
        }

        if (!TEntity.AutoIncrement || mode == PutMode.Update)
        {
            return this.PutCore(entity, mode);
        }

        // The next number for a new entity, or the entity's own key, which the sequence moves past. The sequence moves
        // only after the write, so a failed one leaves no gap, and sets the key back.
        var assigned = TEntity.IsKeyUnassigned(entity);
        var sequenceKey = assigned ? this.NextSequenceKey() : TEntity.GetSequenceKey(entity);
        if (assigned)
        {
            TEntity.SetSequenceKey(ref entity, sequenceKey);
        }

        var written = false;
        try
        {
            written = this.PutCore(entity, mode);
        }
        finally
        {
            if (written && sequenceKey != 0)
            {
                var current = this.Txn.Sequence(this.map);
                if (sequenceKey > current)
                {
                    this.Txn.Sequence(this.map, sequenceKey - current);
                }
            }
            else if (assigned && !written)
            {
                TEntity.SetSequenceKey(ref entity, 0);
            }
        }

        return written;
    }

    /// <summary>The number after the sequence of the map, which fits the type of the key.</summary>
    private ulong NextSequenceKey()
    {
        var current = this.Txn.Sequence(this.Map);
        var maximum = EntityKeys.MaxSequenceKey(TEntity.KeyType);
        if (current >= maximum)
        {
            throw new OverflowException(
                $"The keys of {typeof(TEntity).Name} are exhausted: the sequence of \"{TEntity.MapName}\" is at {current}.");
        }

        return current + 1;
    }

    private bool PutCore(TEntity entity, PutMode mode)
    {
        Span<byte> keyBuffer = stackalloc byte[EntityKeys.BufferSize];
        var key = TEntity.EncodeKey(entity, keyBuffer);

        // Taken out of the cache while in use, in case a serialization callback writes another entity.
        var buffer = cachedBuffer ?? new ArrayBufferWriter<byte>();
        cachedBuffer = null;
        byte[]? compressed = null;
        try
        {
            MessagePackSerializer.Serialize(buffer, entity, this.Options);
            var value = buffer.WrittenSpan;
            if (TEntity.Compressed)
            {
                value = EntityCompression.Compress(value, EntityCompression<TEntity>.Prepare(this.Txn, value), out compressed);
            }

            if (TEntity.Indexes.Count != 0)
            {
                return this.PutIndexed(entity, key, value, mode);
            }

            switch (mode)
            {
                case PutMode.Insert:
                    this.Txn.Insert(this.Map, key, value);
                    return true;
                case PutMode.TryInsert:
                    return this.Txn.TryInsert(this.Map, key, value);
                case PutMode.Update:
                    this.Txn.Update(this.Map, key, value);
                    return true;
                default:
                    this.Txn.Upsert(this.Map, key, value);
                    return true;
            }
        }
        finally
        {
            if (compressed is not null)
            {
                ArrayPool<byte>.Shared.Return(compressed);
            }

            if (buffer.Capacity <= MaxCachedBufferSize)
            {
                buffer.ResetWrittenCount();
                cachedBuffer = buffer;
            }
        }
    }

    // Checks everything which could fail before writing anything, so a failed write changes nothing.
    private bool PutIndexed(TEntity entity, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value, PutMode mode)
    {
        var map = this.Map;
        var indexMaps = this.WritableIndexMaps();
        var infos = TEntity.Indexes;
        var exists = this.Txn.TryGet(map, key, out var oldValue);
        switch (mode)
        {
            case PutMode.Insert when exists:
                throw new KeyExistsException(MDBX_error.MDBX_KEYEXIST,
                    $"A {typeof(TEntity).Name} with the same key already exists in \"{TEntity.MapName}\".");
            case PutMode.TryInsert when exists:
                return false;
            case PutMode.Update when !exists:
                throw new NotFoundException(MDBX_error.MDBX_NOTFOUND,
                    $"No {typeof(TEntity).Name} with the same key is found in \"{TEntity.MapName}\".");
        }

        // The same bytes: neither the entity nor its index values change, so there is nothing to write.
        if (exists && oldValue.SequenceEqual(value))
        {
            return true;
        }

        // Read before the write, which invalidates the old value.
        var old = exists ? this.Read(key, oldValue) : default;

        // A scalar value is encoded on the stack, again for the writes. The elements of a collection are encoded once,
        // into pooled sets, which are compared: only the elements the entity gets and the ones it loses are written.
        Span<byte> oldBuffer = stackalloc byte[EntityKeys.BufferSize];
        Span<byte> newBuffer = stackalloc byte[EntityKeys.BufferSize];
        var sets = HasCollectionIndexes ? ArrayPool<IndexValueSet>.Shared.Rent(2 * indexMaps.Length) : null;
        try
        {
            for (var i = 0; i < indexMaps.Length; i++)
            {
                if (infos[i].IsCollection)
                {
                    ref var oldValues = ref sets![2 * i];
                    ref var newValues = ref sets[(2 * i) + 1];
                    if (exists)
                    {
                        infos[i].AddValues(old!, ref oldValues);
                        oldValues.SortDistinct();
                    }

                    infos[i].AddValues(entity, ref newValues);
                    newValues.SortDistinct();
                    if (!infos[i].Unique)
                    {
                        continue;
                    }

                    for (var j = 0; j < newValues.Count; j++)
                    {
                        if (!oldValues.Contains(newValues[j]))
                        {
                            this.CheckUnique(indexMaps[i], newValues[j], key, infos[i]);
                        }
                    }
                }
                else if (infos[i].Unique && this.ScalarChange(infos[i], old, exists, entity, oldBuffer, newBuffer,
                    out _, out var hasNew, out _, out var newIndexValue) && hasNew)
                {
                    this.CheckUnique(indexMaps[i], newIndexValue, key, infos[i]);
                }
            }

            this.Txn.Upsert(map, key, value);

            for (var i = 0; i < indexMaps.Length; i++)
            {
                if (infos[i].IsCollection)
                {
                    ref var oldValues = ref sets![2 * i];
                    ref var newValues = ref sets[(2 * i) + 1];
                    for (var j = 0; j < oldValues.Count; j++)
                    {
                        if (!newValues.Contains(oldValues[j]))
                        {
                            this.Txn.Erase(indexMaps[i], oldValues[j], key);
                        }
                    }

                    for (var j = 0; j < newValues.Count; j++)
                    {
                        if (!oldValues.Contains(newValues[j]))
                        {
                            // Adds the pair to a multi-value map, or sets the value of a unique one.
                            this.Txn.Upsert(indexMaps[i], newValues[j], key);
                        }
                    }
                }
                else if (this.ScalarChange(infos[i], old, exists, entity, oldBuffer, newBuffer,
                    out var hasOld, out var hasNew, out var oldIndexValue, out var newIndexValue))
                {
                    if (hasOld)
                    {
                        this.Txn.Erase(indexMaps[i], oldIndexValue, key);
                    }

                    if (hasNew)
                    {
                        this.Txn.Upsert(indexMaps[i], newIndexValue, key);
                    }
                }
            }

            return true;
        }
        finally
        {
            if (sets is not null)
            {
                for (var i = 0; i < 2 * indexMaps.Length; i++)
                {
                    sets[i].Dispose();
                }

                ArrayPool<IndexValueSet>.Shared.Return(sets, clearArray: true);
            }
        }
    }

    // Whether any index is of a collection, which writes compare with pooled sets.
    private static bool HasCollectionIndexes { get; } = TEntity.Indexes.Any(index => index.IsCollection);

    /// <summary>Encodes the old and the new value of a scalar index, and returns whether they differ.</summary>
    private bool ScalarChange(EntityIndexInfo<TEntity> info, TEntity? old, bool exists, TEntity entity,
        Span<byte> oldBuffer, Span<byte> newBuffer, out bool hasOld, out bool hasNew,
        out ReadOnlySpan<byte> oldValue, out ReadOnlySpan<byte> newValue)
    {
        oldValue = default;
        hasOld = exists && info.TryEncodeScalar(old!, oldBuffer, out oldValue);
        hasNew = info.TryEncodeScalar(entity, newBuffer, out newValue);
        return hasOld != hasNew || (hasOld && !oldValue.SequenceEqual(newValue));
    }

    /// <summary>Throws if another entity has the value in the unique index.</summary>
    private void CheckUnique(MapHandle indexMap, ReadOnlySpan<byte> value, ReadOnlySpan<byte> key, EntityIndexInfo<TEntity> info)
    {
        if (this.Txn.TryGet(indexMap, value, out var owner) && !owner.SequenceEqual(key))
        {
            throw UniqueViolation(info);
        }
    }

    /// <summary>Fills new indexes from the entities.</summary>
    private void Build(List<int> created)
    {
        var indexMaps = this.indexMaps!;
        var infos = TEntity.Indexes;
        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        var values = default(IndexValueSet);
        try
        {
            foreach (var entity in this.All())
            {
                var key = TEntity.EncodeKey(entity, buffer).ToArray();
                foreach (var i in created)
                {
                    values.Clear();
                    infos[i].AddValues(entity, ref values);
                    values.SortDistinct();
                    for (var j = 0; j < values.Count; j++)
                    {
                        if (!infos[i].Unique)
                        {
                            this.Txn.Upsert(indexMaps[i], values[j], key);
                        }
                        else if (!this.Txn.TryInsert(indexMaps[i], values[j], key))
                        {
                            throw UniqueViolation(infos[i]);
                        }
                    }
                }
            }
        }
        finally
        {
            values.Dispose();
        }
    }

    private static string TypeName(Type type) => Nullable.GetUnderlyingType(type) is { } underlying ? underlying.Name + "?" : type.Name;

    private static KeyExistsException UniqueViolation(EntityIndexInfo<TEntity> index)
        => new(MDBX_error.MDBX_KEYEXIST,
            $"Another {typeof(TEntity).Name} has the same {index.Member}, which the unique index \"{index.MapName}\" doesn't allow.");

    /// <summary>Reads the entity with the encoded key.</summary>
    internal bool TryReadByKey(ReadOnlySpan<byte> key, [MaybeNullWhen(false)] out TEntity entity)
    {
        entity = default;
        return this.TryReadByKey(key, reuse: false, ref entity!);
    }

    /// <summary>Reads the entity with the encoded key: a new one, or into <paramref name="entity"/> itself.</summary>
    internal bool TryReadByKey(ReadOnlySpan<byte> key, bool reuse, ref TEntity entity)
    {
        if (!this.Exists || !this.Txn.TryGet(this.map, key, out var value))
        {
            return false;
        }

        entity = this.Materialize(key, value, reuse, entity);
        return true;
    }

    /// <summary>Deserializes into the entity, which MessagePack creates if it's null or can't be filled.</summary>
    private TEntity Populate(ReadOnlySpan<byte> key, ReadOnlySpan<byte> value, TEntity entity)
    {
        if (EntityCompression.IsCompressed(value))
        {
            var serialized = EntityCompression.Decompress(this.Txn, TEntity.MapName, value, out var rented);
            try
            {
                MessagePackSerializer.Deserialize(serialized, ref entity!, this.options);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
        else
        {
            MessagePackSerializer.Deserialize(value, ref entity!, this.options);
        }

        TEntity.SetKey(ref entity, key);
        return entity;
    }

    // Sets the key from the map key, if it's not stored in the value.
    private TEntity Read(ReadOnlySpan<byte> key, ReadOnlySpan<byte> value)
    {
        var entity = this.Deserialize(value);
        TEntity.SetKey(ref entity, key);
        return entity;
    }

    /// <summary>Reads the value with the encoded key as another type, see <see cref="EntityIndex{TEntity, TValue}.TryGetAs{TProjection}"/>.</summary>
    internal bool TryReadByKeyAs<TProjection>(ReadOnlySpan<byte> key, [MaybeNullWhen(false)] out TProjection projection)
    {
        if (!this.Exists || !this.Txn.TryGet(this.map, key, out var value))
        {
            projection = default;
            return false;
        }

        if (!EntityCompression.IsCompressed(value))
        {
            projection = MessagePackSerializer.Deserialize<TProjection>(value, this.options)!;
            return true;
        }

        var serialized = EntityCompression.Decompress(this.Txn, TEntity.MapName, value, out var rented);
        try
        {
            projection = MessagePackSerializer.Deserialize<TProjection>(serialized, this.options)!;
            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    // Reads the value in place, or decompressed into a pooled array: MessagePack copies whatever the entity keeps, so
    // it refers to neither. A compressed value is read even if the entity type isn't compressed anymore.
    private TEntity Deserialize(ReadOnlySpan<byte> value)
    {
        if (!EntityCompression.IsCompressed(value))
        {
            return MessagePackSerializer.Deserialize<TEntity>(value, this.options)!;
        }

        var serialized = EntityCompression.Decompress(this.Txn, TEntity.MapName, value, out var rented);
        try
        {
            return MessagePackSerializer.Deserialize<TEntity>(serialized, this.options)!;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>
    /// Opens the map, which a read-write transaction creates if it doesn't exist. A read-only transaction can't, so it
    /// returns false for a missing map.
    /// </summary>
    private static bool OpenMap(Txn txn, string name, KeyMode keyMode, ValueMode valueMode, out MapHandle map, out bool created)
        => EntityMaps.Open(txn, name, keyMode, valueMode, typeof(TEntity), out map, out created);

    private void CheckKeyType<TKey>()
    {
        if (typeof(TKey) != TEntity.KeyType)
        {
            throw new ArgumentException(
                $"The primary key of {typeof(TEntity).Name} is {TEntity.KeyType.Name}, not {typeof(TKey).Name}.",
                "key");
        }
    }

    /// <summary>The entities of a table, in the order of their keys. Returned by <see cref="All"/>.</summary>
    public readonly struct Enumerable : IEnumerable<TEntity>
    {
        private readonly EntityTable<TEntity> table;
        private readonly TEntity? instance;
        private readonly bool reuse;

        internal Enumerable(EntityTable<TEntity> table, TEntity? instance = default, bool reuse = false)
            => (this.table, this.instance, this.reuse) = (table, instance, reuse);

        /// <summary>Same enumeration, which deserializes every entity into one shared instance.</summary>
    /// <remarks>
    /// <para>
    /// Each step deserializes into the same instance, which <c>Current</c> returns, instead of creating an entity:
    /// MessagePack overwrites its members and refills its collections, so a scan over many entities allocates only
    /// the members it can't reuse, such as strings. Use <c>Current</c> before the next step, and copy what you keep:
    /// don't keep the entity itself, or put the enumeration in a list, which would hold the same instance many times.
    /// </para>
    /// <para>
    /// A member which the stored data doesn't have, e.g. one added to the entity type after the entity was written,
    /// keeps the value of the previous entity. A type which can't be filled, such as a positional record, is created
    /// for each entity, as without this method.
    /// </para>
    /// </remarks>
    /// <param name="instance">The instance to fill, or null to create one for the first entity.</param>
        public Enumerable Reusing(TEntity? instance = default) => new(this.table, instance, reuse: true);

        public Enumerator GetEnumerator() => new(this.table, this.instance, this.reuse);

        IEnumerator<TEntity> IEnumerable<TEntity>.GetEnumerator() => this.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
    }

    /// <summary>Enumerates the entities of a table with a cursor, which <see cref="Dispose"/> releases.</summary>
    public struct Enumerator : IEnumerator<TEntity>
    {
        private readonly EntityTable<TEntity> table;
        private readonly bool reuse;
        private Cursor? cursor;
        private TEntity current;
        private bool started;

        // In a read-only transaction: the keys and values of the records read ahead, the position of the next one,
        // the number of items filled, and whether the map has no records after them.
        private MDBX_val[]? readAhead;
        private int next;
        private int filled;
        private bool lastBatch;

        internal Enumerator(EntityTable<TEntity> table, TEntity? instance, bool reuse)
        {
            this.table = table;
            this.reuse = reuse;
            this.current = instance!;
        }

        public readonly TEntity Current => this.current;

        readonly object? IEnumerator.Current => this.current;

        public bool MoveNext()
        {
            MoveOperation operation;
            if (!this.started)
            {
                this.started = true;
                if (!this.table.Exists)
                {
                    return false;
                }

                this.cursor = CursorCache.Rent(this.table.Txn, this.table.map);
                operation = MoveOperation.First;

                // The pages of a read-only transaction don't change, so the records read ahead stay valid while the
                // caller's code runs between the steps. A read-write transaction could change them in between.
                if (this.table.Txn.IsReadOnly)
                {
                    this.readAhead = ReadAhead.Rent();
                }
            }
            else if (this.cursor is null)
            {
                return false;
            }
            else
            {
                operation = MoveOperation.Next;
            }

            var found = this.readAhead is not null
                ? this.TryReadAhead(operation)
                : this.table.TryRead(this.cursor, operation, this.reuse, ref this.current);
            if (found)
            {
                return true;
            }

            this.Dispose();
            return false;
        }

        public void Dispose()
        {
            if (this.cursor is not null)
            {
                CursorCache.Return(this.cursor);
                this.cursor = null;
            }

            if (this.readAhead is not null)
            {
                ReadAhead.Return(this.readAhead);
                this.readAhead = null;
            }

            this.started = true;
            this.current = default!;
        }

        /// <summary>Reads the next entity from the records read ahead, reading the next batch when they run out.</summary>
        private bool TryReadAhead(MoveOperation operation)
        {
            if (this.next == this.filled)
            {
                if (this.lastBatch)
                {
                    return false;
                }

                // First starts at the first record, as the cursor was just bound; Next at the record after the batch.
                var records = this.cursor!.GetBatch(this.readAhead, operation, out this.lastBatch);
                (this.next, this.filled) = (0, 2 * records);
                if (records == 0)
                {
                    return false;
                }
            }

            var key = this.readAhead![this.next].AsSpan();
            var value = this.readAhead[this.next + 1].AsSpan();
            this.next += 2;
            this.current = this.table.Materialize(key, value, this.reuse, this.current);
            return true;
        }

        void IEnumerator.Reset() => throw new NotSupportedException();
    }

    private sealed class OpenedMaps
    {
        public Txn? Txn;
        public ulong Id;
        public bool ReadOnly;
        public MapHandle Map;
        public bool Exists;
        public MapHandle[]? IndexMaps;
    }

    private enum PutMode
    {
        Insert,
        TryInsert,
        Upsert,
        Update,
    }
}
