using System.Buffers;
using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace nmdbx.Orm;

/// <summary>
/// An index of the entities of a table, see <see cref="NmdbxIndexAttribute"/>. Returned by
/// <see cref="EntityTable{TEntity}.Index{TValue}(EntityIndexInfo{TEntity, TValue})"/>.
/// </summary>
/// <remarks>
/// <para>
/// The entities are read in the order of the values, see <see cref="NmdbxPrimaryKeyAttribute"/>, and the entities of
/// the same value in the order of their primary keys. Entities whose value is null are not in the index.
/// An entity indexed by the elements of a collection is in the index once per distinct element: <see cref="Range"/>
/// and <see cref="All"/> return it once per matching element, and <see cref="Count"/> counts the elements.
/// </para>
/// <para>
/// Use the index only while the transaction of its table is active, and finish or dispose an enumeration before it
/// ends. A read-only transaction sees a missing index map as an empty index, and fails if the table has entities,
/// as the index was added after they were written: open the table in a read-write transaction once to build it.
/// </para>
/// <para>
/// An index is a small value, which allocates nothing. Its <c>default</c> value is not usable. A <c>foreach</c> over
/// <see cref="Find"/>, <see cref="Range"/> or <see cref="All"/> allocates only the entities; LINQ boxes the enumerator.
/// </para>
/// </remarks>
/// <typeparam name="TEntity">The entity type.</typeparam>
/// <typeparam name="TValue">The type of the indexed member.</typeparam>
public readonly struct EntityIndex<TEntity, TValue>
    where TEntity : INmdbxEntity<TEntity>
{
    private readonly EntityTable<TEntity> table;
    private readonly MapHandle map;
    private readonly ValueMode valueMode;

    // The generated encoder of the exact type, or null for the type without Nullable<T>, which a general one encodes.
    private readonly EntityIndexInfo<TEntity, TValue>? typed;

    internal EntityIndex(EntityTable<TEntity> table, EntityIndexInfo<TEntity> info, MapHandle map, bool exists, ValueMode valueMode)
    {
        this.table = table;
        this.Info = info;
        this.typed = info as EntityIndexInfo<TEntity, TValue>;
        this.map = map;
        this.Exists = exists;
        this.valueMode = valueMode;
    }

    /// <summary>The definition of the index.</summary>
    public EntityIndexInfo<TEntity> Info { get; }

    /// <summary>Whether the map of the index exists. A read-only transaction doesn't create a missing map.</summary>
    public bool Exists { get; }

    /// <summary>
    /// The handle of the map of the index, from the encoded values (see <see cref="EntityKeys"/>) to the encoded
    /// primary keys: one for a unique index, and any number, as multiple values, otherwise.
    /// </summary>
    /// <exception cref="InvalidOperationException">The map doesn't exist, see <see cref="Exists"/>.</exception>
    public MapHandle Map => this.Exists
        ? this.map
        : throw new InvalidOperationException($"The map \"{this.Info.MapName}\" doesn't exist.");

    /// <summary>
    /// The number of entries: the indexed entities, whose value is not null, or their distinct elements for a collection.
    /// </summary>
    public ulong Count => this.Ready() ? this.table.Txn.GetMapStat(this.map).ms_entries : 0;

    /// <summary>
    /// Returns the entity with the value: the only one for a unique index, or the first in the order of the primary
    /// keys otherwise.
    /// </summary>
    /// <exception cref="NotFoundException">No entity has the value.</exception>
    public TEntity Get(TValue value)
        => this.TryGet(value, out var entity)
            ? entity
            : throw new NotFoundException(MDBX_error.MDBX_NOTFOUND,
                $"No {typeof(TEntity).Name} with the {this.Info.Member} {value} is found in \"{this.Info.MapName}\".");

    /// <summary>Same as <see cref="Get"/>, but returns false if no entity has the value.</summary>
    public bool TryGet(TValue value, [MaybeNullWhen(false)] out TEntity entity)
    {
        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        byte[]? rented = null;
        try
        {
            if (!this.Ready() || !this.TryEncode(value, buffer, out var key, out rented)
                || !this.table.Txn.TryGet(this.map, key, out var primaryKey))
            {
                entity = default;
                return false;
            }

            return this.table.TryReadByKey(primaryKey, out entity);
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    /// <summary>
    /// Same as <see cref="TryGet"/>, but reads the entity as <typeparamref name="TProjection"/>: a MessagePack type with
    /// some of the members of the entity, under the same keys, e.g. its small ones rather than all of them. The members
    /// it doesn't have are skipped rather than read, so their arrays and strings aren't allocated; a compressed value is
    /// still decompressed whole.
    /// </summary>
    /// <remarks>The primary key, which isn't in the value, isn't set.</remarks>
    public bool TryGetAs<TProjection>(TValue value, [MaybeNullWhen(false)] out TProjection projection)
    {
        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        byte[]? rented = null;
        try
        {
            if (!this.Ready() || !this.TryEncode(value, buffer, out var key, out rented)
                || !this.table.Txn.TryGet(this.map, key, out var primaryKey))
            {
                projection = default;
                return false;
            }

            return this.table.TryReadByKeyAs(primaryKey, out projection);
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    /// <summary>Whether an entity has the value.</summary>
    public bool Contains(TValue value)
    {
        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        byte[]? rented = null;
        try
        {
            return this.Ready() && this.TryEncode(value, buffer, out var key, out rented)
                && this.table.Txn.TryGet(this.map, key, out _);
        }
        finally
        {
            EntityKeys.Return(rented);
        }
    }

    /// <summary>Enumerates the entities with the value, in the order of their primary keys.</summary>
    public Enumerable Find(TValue value) => new(this, ScanMode.Exact, value, default);

    /// <summary>
    /// Enumerates the entities with values from <paramref name="from"/> to <paramref name="to"/>, both included,
    /// in the order of the values. A null bound leaves the range open on its side.
    /// </summary>
    public Enumerable Range(TValue? from, TValue? to) => new(this, ScanMode.Range, from, to);

    /// <summary>Enumerates the indexed entities in the order of the values.</summary>
    public Enumerable All() => new(this, ScanMode.All, default, default);

    /// <summary>Reads the next entity of the scan: a new one, or into <paramref name="entity"/> itself to reuse it.</summary>
    private bool TryNext(Cursor cursor, bool first, ReadOnlySpan<byte> from, bool hasFrom, ReadOnlySpan<byte> to,
        bool hasTo, bool exact, bool reuse, ref TEntity entity)
    {
        ReadOnlySpan<byte> key = default, primaryKey = default;
        bool found;
        if (first)
        {
            found = !hasFrom ? cursor.ToFirst(out key, out primaryKey)
                : exact ? cursor.ToKeyExact(from, out key, out primaryKey)
                : cursor.ToKeyGreaterOrEqual(from, out key, out primaryKey);
        }
        else if (exact)
        {
            // The next entity of the same value: none in a unique index.
            found = this.valueMode != ValueMode.Single && cursor.ToCurrentNextMulti(out key, out primaryKey);
        }
        else
        {
            found = cursor.ToNext(out key, out primaryKey);
        }

        if (!found || (hasTo && this.table.Txn.CompareKeys(this.map, key, to) > 0))
        {
            return false;
        }

        // The index is in sync with the table, so the entity exists.
        return this.table.TryReadByKey(primaryKey, reuse, ref entity);
    }

    /// <summary>
    /// Whether the index can be read: it exists, or the table is empty too. A missing index of existing entities
    /// is one added to the entity type after they were written, which only a read-write transaction builds.
    /// </summary>
    private bool Ready()
    {
        if (this.Exists)
        {
            return true;
        }

        if (this.table.Count != 0)
        {
            throw new InvalidOperationException(
                $"The index \"{this.Info.MapName}\" isn't built yet, as it was added after the entities were written. "
                + $"Open the table of {typeof(TEntity).Name} in a read-write transaction once to build it.");
        }

        return false;
    }

    /// <summary>
    /// Encodes the value, a string too long for the buffer into an array rented from <see cref="ArrayPool{T}"/>, which
    /// the caller returns with <see cref="EntityKeys.Return"/>.
    /// </summary>
    private bool TryEncode(TValue value, Span<byte> buffer, out ReadOnlySpan<byte> key, out byte[]? rented)
    {
        if (typeof(TValue) == typeof(string))
        {
            return EntityKeys.TryEncodePooled((string?)(object?)value, buffer, out key, out rented);
        }

        rented = null;
        return this.typed is not null
            ? this.typed.TryEncodeValue(value, buffer, out key)
            : EntityKeys.TryEncodeValue(value, buffer, out key);
    }

    /// <summary>
    /// The entities of an index: the ones with a value, of a range of values, or all. Returned by <see cref="Find"/>,
    /// <see cref="Range"/> and <see cref="All"/>.
    /// </summary>
    public readonly struct Enumerable : IEnumerable<TEntity>
    {
        private readonly EntityIndex<TEntity, TValue> index;
        private readonly ScanMode mode;
        private readonly TValue? from;
        private readonly TValue? to;
        private readonly TEntity? instance;
        private readonly bool reuse;

        internal Enumerable(EntityIndex<TEntity, TValue> index, ScanMode mode, TValue? from, TValue? to,
            TEntity? instance = default, bool reuse = false)
            => (this.index, this.mode, this.from, this.to, this.instance, this.reuse) = (index, mode, from, to, instance, reuse);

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
        public Enumerable Reusing(TEntity? instance = default)
            => new(this.index, this.mode, this.from, this.to, instance, reuse: true);

        public Enumerator GetEnumerator() => new(this.index, this.mode, this.from, this.to, this.instance, this.reuse);

        IEnumerator<TEntity> IEnumerable<TEntity>.GetEnumerator() => this.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
    }

    /// <summary>
    /// Enumerates the entities of an index with a cursor, which <see cref="Dispose"/> releases with the buffers of the
    /// encoded bounds.
    /// </summary>
    public struct Enumerator : IEnumerator<TEntity>
    {
        private readonly EntityIndex<TEntity, TValue> index;
        private readonly ScanMode mode;
        private readonly TValue? from;
        private readonly TValue? to;
        private readonly bool reuse;
        private Cursor? cursor;
        private byte[]? fromBytes;
        private byte[]? toBytes;
        private int fromLength;
        private int toLength;
        private TEntity current;
        private bool started;

        internal Enumerator(EntityIndex<TEntity, TValue> index, ScanMode mode, TValue? from, TValue? to,
            TEntity? instance, bool reuse)
        {
            (this.index, this.mode, this.from, this.to, this.reuse) = (index, mode, from, to, reuse);
            (this.fromLength, this.toLength) = (-1, -1);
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
                if (!this.index.Ready() || !this.EncodeBounds())
                {
                    this.Dispose();
                    return false;
                }

                this.cursor = CursorCache.Rent(this.index.table.Txn, this.index.map);
            }
            else if (this.cursor is null)
            {
                return false;
            }

            var from = this.fromLength >= 0 ? this.fromBytes.AsSpan(0, this.fromLength) : default;
            var to = this.toLength >= 0 ? this.toBytes.AsSpan(0, this.toLength) : default;
            if (this.index.TryNext(this.cursor!, first, from, this.fromLength >= 0, to, this.toLength >= 0,
                this.mode == ScanMode.Exact, this.reuse, ref this.current))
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

            if (!ReferenceEquals(this.toBytes, this.fromBytes))
            {
                EntityKeys.Return(this.toBytes);
            }

            EntityKeys.Return(this.fromBytes);
            (this.fromBytes, this.toBytes, this.fromLength, this.toLength) = (null, null, -1, -1);
            this.started = true;
            this.current = default!;
        }

        void IEnumerator.Reset() => throw new NotSupportedException();

        /// <summary>Encodes the bounds of the scan, and returns false if it has no entities: a search for null.</summary>
        private bool EncodeBounds()
        {
            if (this.mode == ScanMode.All)
            {
                return true;
            }

            var hasFrom = this.Encode(this.from, out this.fromBytes, out this.fromLength);
            if (this.mode == ScanMode.Exact)
            {
                (this.toBytes, this.toLength) = (this.fromBytes, this.fromLength);
                return hasFrom;
            }

            // Either bound of a range can be null, which leaves it open on that side.
            this.Encode(this.to, out this.toBytes, out this.toLength);
            return true;
        }

        private readonly bool Encode(TValue? value, out byte[]? bytes, out int length)
        {
            Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
            if (!this.index.TryEncode(value!, buffer, out var key, out var rented))
            {
                (bytes, length) = (null, -1);
                return false;
            }

            // A long string is in a rented array already.
            bytes = rented ?? ArrayPool<byte>.Shared.Rent(Math.Max(1, key.Length));
            length = key.Length;
            if (rented is null)
            {
                key.CopyTo(bytes);
            }

            return true;
        }
    }
}

/// <summary>What an index enumeration reads.</summary>
internal enum ScanMode
{
    /// <summary>The entities with a value.</summary>
    Exact,

    /// <summary>The entities with values in a range.</summary>
    Range,

    /// <summary>All the indexed entities.</summary>
    All,
}
