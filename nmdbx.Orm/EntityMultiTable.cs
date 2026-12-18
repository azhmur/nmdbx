using System.Buffers;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using MessagePack;

namespace nmdbx.Orm;

/// <summary>
/// The entities of type <typeparamref name="TEntity"/> in a transaction, whose primary key isn't unique: the map
/// named by its <see cref="NmdbxEntityAttribute"/> holds any number of entities for a key, as with
/// <c>MDBX_DUPSORT</c>. Returned by <see cref="TxnEntityExtensions.MultiTable{TEntity}"/>.
/// </summary>
/// <remarks>
/// <para>
/// An entity is an entry of the map: its key, and its serialized bytes as the value. The same entity can't be twice
/// under a key, and the entities of a key are in the order of their serialized bytes, which is not the order of any
/// member. Each is limited to the size of a key, about 2 KB with the default page size of 4 KB.
/// </para>
/// <para>
/// Use the table only while its transaction is active. The returned entities are deserialized copies; to change a
/// stored one, <see cref="Replace"/> it. Its <c>default</c> value is not usable.
/// </para>
/// </remarks>
/// <typeparam name="TEntity">The entity type.</typeparam>
public readonly struct EntityMultiTable<TEntity>
    where TEntity : INmdbxMultiEntity<TEntity>
{
    // Serialization buffers kept for reuse, unless they grew larger than this.
    private const int MaxCachedBufferSize = 1024 * 1024;

    [ThreadStatic]
    private static ArrayBufferWriter<byte>? cachedBuffer;

    private readonly Txn? txn;
    private readonly MessagePackSerializerOptions options;
    private readonly MapHandle map;
    private readonly bool exists;

    internal EntityMultiTable(Txn txn, MessagePackSerializerOptions options)
    {
        this.txn = txn;
        this.options = options;
        this.exists = EntityMaps.Open(txn, TEntity.MapName, TEntity.KeyMode, ValueMode.Multi, typeof(TEntity),
            out this.map, out _);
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

    /// <summary>The number of entities in the table, of all the keys.</summary>
    public ulong Count => this.Exists ? this.Txn.GetMapStat(this.map).ms_entries : 0;

    /// <summary>Adds the entity under its key.</summary>
    /// <exception cref="KeyExistsException">The same entity is under the key already.</exception>
    public void Insert(TEntity entity)
    {
        if (!this.TryInsert(entity))
        {
            throw new KeyExistsException(MDBX_error.MDBX_KEYEXIST,
                $"The same {typeof(TEntity).Name} is in \"{TEntity.MapName}\" already.");
        }
    }

    /// <summary>Same as <see cref="Insert"/>, but returns false if the same entity is under the key already.</summary>
    public bool TryInsert(TEntity entity)
    {
        Span<byte> keyBuffer = stackalloc byte[EntityKeys.BufferSize];
        var key = this.EncodeKey(entity, keyBuffer);
        var buffer = this.Serialize(entity);
        try
        {
            if (this.ContainsEntry(key, buffer.WrittenSpan))
            {
                return false;
            }

            this.Txn.Upsert(this.Map, key, buffer.WrittenSpan);
            return true;
        }
        finally
        {
            Release(buffer);
        }
    }

    /// <summary>Adds the entity under its key, unless the same entity is there already.</summary>
    public void Upsert(TEntity entity)
    {
        Span<byte> keyBuffer = stackalloc byte[EntityKeys.BufferSize];
        var key = this.EncodeKey(entity, keyBuffer);
        var buffer = this.Serialize(entity);
        try
        {
            // Adds the entry to the multi-value map, which does nothing if it's there.
            this.Txn.Upsert(this.Map, key, buffer.WrittenSpan);
        }
        finally
        {
            Release(buffer);
        }
    }

    /// <summary>
    /// Replaces a stored entity with another, under its own key, which can differ. Nothing changes if the write of
    /// <paramref name="replacement"/> fails.
    /// </summary>
    /// <param name="entity">The stored entity, as it was read: the same key and members.</param>
    /// <exception cref="NotFoundException"><paramref name="entity"/> is not stored.</exception>
    public void Replace(TEntity entity, TEntity replacement)
    {
        Span<byte> keyBuffer = stackalloc byte[EntityKeys.BufferSize];
        Span<byte> newKeyBuffer = stackalloc byte[EntityKeys.BufferSize];
        var key = this.EncodeKey(entity, keyBuffer);
        var newKey = this.EncodeKey(replacement, newKeyBuffer);
        var buffer = this.Serialize(entity);
        var newBuffer = this.Serialize(replacement);
        try
        {
            var value = buffer.WrittenSpan;
            var newValue = newBuffer.WrittenSpan;
            if (!this.ContainsEntry(key, value))
            {
                throw new NotFoundException(MDBX_error.MDBX_NOTFOUND,
                    $"The {typeof(TEntity).Name} to replace isn't in \"{TEntity.MapName}\".");
            }

            if (key.SequenceEqual(newKey) && value.SequenceEqual(newValue))
            {
                return;
            }

            // The new entry first, so a failure leaves the old one.
            this.Txn.Upsert(this.map, newKey, newValue);
            this.Txn.Erase(this.map, key, value);
        }
        finally
        {
            Release(newBuffer);
            Release(buffer);
        }
    }

    /// <summary>Returns the first entity of the key, in the order of the serialized entities.</summary>
    /// <typeparam name="TKey">The type of the primary key of the entity.</typeparam>
    /// <exception cref="NotFoundException">No entity has the key.</exception>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is not the type of the primary key.</exception>
    public TEntity Get<TKey>(TKey key)
        => this.TryGet(key, out var entity)
            ? entity
            : throw new NotFoundException(MDBX_error.MDBX_NOTFOUND,
                $"No {typeof(TEntity).Name} with the key {key} is found in \"{TEntity.MapName}\".");

    /// <summary>Same as <see cref="Get{TKey}"/>, but returns false if no entity has the key.</summary>
    /// <inheritdoc cref="Get{TKey}" path="/typeparam"/>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is not the type of the primary key.</exception>
    public bool TryGet<TKey>(TKey key, [MaybeNullWhen(false)] out TEntity entity)
    {
        CheckKeyType<TKey>();

        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        var encodedKey = EntityKeys.EncodePooled(key, buffer, out var rented);
        try
        {
            if (!this.Exists || !this.Txn.TryGet(this.map, encodedKey, out var value))
            {
                entity = default;
                return false;
            }

            entity = MessagePackSerializer.Deserialize<TEntity>(value, this.options)!;
            TEntity.SetKeyValue(ref entity, key, encodedKey);
            return true;
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    /// <summary>The number of entities with the key.</summary>
    /// <inheritdoc cref="Get{TKey}" path="/typeparam"/>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is not the type of the primary key.</exception>
    public ulong CountOf<TKey>(TKey key)
    {
        CheckKeyType<TKey>();

        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        var encodedKey = EntityKeys.EncodePooled(key, buffer, out var rented);
        try
        {
            return this.Exists && this.Txn.TryGet(this.map, encodedKey, out _, out var count) ? count : 0;
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    /// <summary>Whether an entity has the key.</summary>
    /// <inheritdoc cref="Get{TKey}" path="/typeparam"/>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is not the type of the primary key.</exception>
    public bool Contains<TKey>(TKey key)
    {
        CheckKeyType<TKey>();

        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        var encodedKey = EntityKeys.EncodePooled(key, buffer, out var rented);
        try
        {
            return this.Exists && this.Txn.TryGet(this.map, encodedKey, out _);
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    /// <summary>Whether the entity is stored: the same key and members.</summary>
    public bool Contains(TEntity entity)
    {
        if (!this.Exists)
        {
            return false;
        }

        Span<byte> keyBuffer = stackalloc byte[EntityKeys.BufferSize];
        var key = this.EncodeKey(entity, keyBuffer);
        var buffer = this.Serialize(entity);
        try
        {
            return this.ContainsEntry(key, buffer.WrittenSpan);
        }
        finally
        {
            Release(buffer);
        }
    }

    /// <summary>Deletes all the entities with the key.</summary>
    /// <inheritdoc cref="Get{TKey}" path="/typeparam"/>
    /// <returns>false if no entity has the key.</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is not the type of the primary key.</exception>
    public bool Erase<TKey>(TKey key)
    {
        CheckKeyType<TKey>();

        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        var encodedKey = EntityKeys.EncodePooled(key, buffer, out var rented);
        try
        {
            return this.Txn.Erase(this.Map, encodedKey);
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    /// <summary>Deletes the entity: the one with the same key and members.</summary>
    /// <returns>false if the entity is not stored.</returns>
    public bool Erase(TEntity entity)
    {
        Span<byte> keyBuffer = stackalloc byte[EntityKeys.BufferSize];
        var key = this.EncodeKey(entity, keyBuffer);
        var buffer = this.Serialize(entity);
        try
        {
            return this.Txn.Erase(this.Map, key, buffer.WrittenSpan);
        }
        finally
        {
            Release(buffer);
        }
    }

    /// <summary>Deletes all the entities, keeping the map.</summary>
    public void Clear() => this.Txn.ClearMap(this.Map);

    /// <summary>
    /// Enumerates the entities with the key, in the order of their serialized bytes. Each entity is read as the
    /// enumeration reaches it.
    /// </summary>
    /// <remarks><inheritdoc cref="All" path="/remarks"/></remarks>
    /// <inheritdoc cref="Get{TKey}" path="/typeparam"/>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is not the type of the primary key.</exception>
    public Enumerable Find<TKey>(TKey key)
    {
        CheckKeyType<TKey>();

        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        var encodedKey = EntityKeys.EncodePooled(key, buffer, out var rented);
        try
        {
            return new Enumerable(this, encodedKey.ToArray());
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    /// <summary>
    /// Enumerates all the entities, in the order of their keys, and of their serialized bytes under a key. Each
    /// entity is read as the enumeration reaches it.
    /// </summary>
    /// <remarks>
    /// Finish or dispose the enumeration before the transaction ends. A <c>foreach</c> over it allocates only the
    /// entities; LINQ boxes the enumerator. Add <see cref="Enumerable.Reusing"/> to read every entity into one instance.
    /// </remarks>
    public Enumerable All() => new(this, null);

    /// <summary>Reads the next entity: a new one, or into <paramref name="entity"/> itself to reuse it.</summary>
    private bool TryRead(Cursor cursor, bool first, byte[]? key, bool reuse, ref TEntity entity)
    {
        bool found;
        ReadOnlySpan<byte> entryKey, value;
        if (key is null)
        {
            found = first ? cursor.ToFirst(out entryKey, out value) : cursor.ToNext(out entryKey, out value);
        }
        else
        {
            found = first
                ? cursor.ToKeyExact(key, out entryKey, out value)
                : cursor.ToCurrentNextMulti(out entryKey, out value);
        }

        if (!found)
        {
            return false;
        }

        if (reuse)
        {
            MessagePackSerializer.Deserialize(value, ref entity!, this.options);
        }
        else
        {
            entity = MessagePackSerializer.Deserialize<TEntity>(value, this.options)!;
        }

        TEntity.SetKey(ref entity, entryKey);
        return true;
    }

    private bool ContainsEntry(ReadOnlySpan<byte> key, ReadOnlySpan<byte> value)
    {
        var cursor = CursorCache.Rent(this.Txn, this.Map);
        try
        {
            return cursor.ToPairExact(key, value, out _, out _);
        }
        finally
        {
            CursorCache.Return(cursor);
        }
    }

    private ReadOnlySpan<byte> EncodeKey(TEntity entity, Span<byte> buffer)
        => entity is null ? throw new ArgumentNullException(nameof(entity)) : TEntity.EncodeKey(entity, buffer);

    // Taken out of the cache while in use, in case a serialization callback writes another entity.
    private ArrayBufferWriter<byte> Serialize(TEntity entity)
    {
        var buffer = cachedBuffer ?? new ArrayBufferWriter<byte>();
        cachedBuffer = null;
        try
        {
            MessagePackSerializer.Serialize(buffer, entity, this.Options);
            return buffer;
        }
        catch
        {
            Release(buffer);
            throw;
        }
    }

    private static void Release(ArrayBufferWriter<byte> buffer)
    {
        if (buffer.Capacity <= MaxCachedBufferSize)
        {
            buffer.ResetWrittenCount();
            cachedBuffer = buffer;
        }
    }

    private static void CheckKeyType<TKey>()
    {
        if (typeof(TKey) != TEntity.KeyType)
        {
            throw new ArgumentException(
                $"The primary key of {typeof(TEntity).Name} is {TEntity.KeyType.Name}, not {typeof(TKey).Name}.",
                "key");
        }
    }

    private static InvalidOperationException Uninitialized()
        => new($"The table of {typeof(TEntity).Name} is a default value: get one with Txn.MultiTable<{typeof(TEntity).Name}>().");

    /// <summary>The entities of a key, or all. Returned by <see cref="Find{TKey}"/> and <see cref="All"/>.</summary>
    public readonly struct Enumerable : IEnumerable<TEntity>
    {
        private readonly EntityMultiTable<TEntity> table;
        private readonly byte[]? key;
        private readonly TEntity? instance;
        private readonly bool reuse;

        internal Enumerable(EntityMultiTable<TEntity> table, byte[]? key, TEntity? instance = default, bool reuse = false)
            => (this.table, this.key, this.instance, this.reuse) = (table, key, instance, reuse);

        /// <summary>Same enumeration, which deserializes every entity into one shared instance.</summary>
        /// <remarks>
        /// <para>
        /// Each step deserializes into the same instance, which <c>Current</c> returns, instead of creating an entity:
        /// MessagePack overwrites its members and refills its collections, so a scan over many entities allocates only
        /// the members it can't reuse, such as strings. Use <c>Current</c> before the next step, and copy what you
        /// keep: don't keep the entity itself, or put the enumeration in a list, which would hold the same instance
        /// many times.
        /// </para>
        /// <para>
        /// A member which the stored data doesn't have, e.g. one added to the entity type after the entity was written,
        /// keeps the value of the previous entity. A type which can't be filled, such as a positional record, is created
        /// for each entity, as without this method.
        /// </para>
        /// </remarks>
        /// <param name="instance">The instance to fill, or null to create one for the first entity.</param>
        public Enumerable Reusing(TEntity? instance = default) => new(this.table, this.key, instance, reuse: true);

        public Enumerator GetEnumerator() => new(this.table, this.key, this.instance, this.reuse);

        IEnumerator<TEntity> IEnumerable<TEntity>.GetEnumerator() => this.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
    }

    /// <summary>Enumerates entities of a multi-map with a cursor, which <see cref="Dispose"/> releases.</summary>
    public struct Enumerator : IEnumerator<TEntity>
    {
        private readonly EntityMultiTable<TEntity> table;
        private readonly byte[]? key;
        private readonly bool reuse;
        private Cursor? cursor;
        private TEntity current;
        private bool started;

        internal Enumerator(EntityMultiTable<TEntity> table, byte[]? key, TEntity? instance, bool reuse)
        {
            (this.table, this.key, this.reuse) = (table, key, reuse);
            this.current = instance!;
        }

        public readonly TEntity Current => this.current;

        readonly object? IEnumerator.Current => this.current;

        public bool MoveNext()
        {
            var first = !this.started;
            if (first)
            {
                this.started = true;
                if (!this.table.Exists)
                {
                    return false;
                }

                this.cursor = CursorCache.Rent(this.table.Txn, this.table.map);
            }
            else if (this.cursor is null)
            {
                return false;
            }

            if (this.table.TryRead(this.cursor!, first, this.key, this.reuse, ref this.current))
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

            this.started = true;
            this.current = default!;
        }

        void IEnumerator.Reset() => throw new NotSupportedException();
    }
}
