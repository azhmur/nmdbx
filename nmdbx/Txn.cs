using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace nmdbx;

/// <summary>A transaction, same as <c>mdbx::txn_managed</c> of the C++ API.</summary>
/// <remarks>
/// Values returned as <see cref="ReadOnlySpan{T}"/> are borrowed from the database. Use them before the next update
/// made through the transaction or one of its cursors and before the transaction ends.
/// Discard borrowed spans before calling <see cref="ParkReading"/> or using the transaction as the target of
/// <see cref="CloneTo"/>. Read fresh values once the transaction resumes or restarts.
/// To keep a value longer, use <see cref="GetCopy(MapHandle, ReadOnlySpan{byte})"/>,
/// <see cref="TryGetCopy(MapHandle, ReadOnlySpan{byte}, out byte[])"/>, a <c>TryGet</c> overload with a destination,
/// or <c>ToArray()</c> on the span.
/// </remarks>
public sealed class Txn : IDisposable
{
    private readonly EnvSafeHandle envHandle;
    private readonly TxnSafeHandle handle;
    private bool isReadOnly;

    public Txn(Env env, MDBX_txn_flags flags, TxnSafeHandle? parent = null, nint context = 0)
        : this(env.Handle, flags, parent, context)
    {
    }

    public Txn(EnvSafeHandle env, MDBX_txn_flags flags, TxnSafeHandle? parent, nint context = 0)
    {
        this.envHandle = env;
        this.isReadOnly = flags.HasFlag(MDBX_txn_flags.MDBX_TXN_RDONLY);

        Exceptions.ThrowOnError(Native.mdbx_txn_begin_ex(env, parent ?? TxnSafeHandle.Zero, flags, out this.handle, context));
    }

    private Txn(EnvSafeHandle env, TxnSafeHandle handle)
    {
        this.envHandle = env;
        this.handle = handle;
        this.isReadOnly = true;
    }

    /// <summary>
    /// Creates a read-only transaction which reads the same MVCC-snapshot as this one.
    /// A read-write transaction without changes can be cloned too.
    /// </summary>
    /// <remarks>
    /// Unless the environment was opened with <see cref="MDBX_env_flags.MDBX_NOSTICKYTHREADS"/>, the clone is bound
    /// to the current thread, which must differ from the thread of this transaction.
    /// This transaction must not be used by another thread until the method returns.
    /// </remarks>
    public Txn Clone(nint context = 0)
    {
        var clone = new TxnSafeHandle();

        Exceptions.ThrowOnError(Native.mdbx_txn_clone(this.handle, ref clone, context));

        return new Txn(this.envHandle, clone);
    }

    /// <summary>
    /// Same as <see cref="Clone"/>, but reuses the handle of an existing read-only transaction,
    /// which is restarted on the MVCC-snapshot of this one.
    /// </summary>
    /// <param name="target">A separate read-only transaction from the same environment as this transaction.</param>
    /// <param name="context">The user context to associate with the target transaction.</param>
    public void CloneTo(Txn target, nint context = 0)
    {
        // Must be checked here: on this error mdbx_txn_clone resets the passed handle as a read-only one,
        // which crashes the process for a read-write transaction.
        if (!target.isReadOnly || ReferenceEquals(target, this))
        {
            throw new ArgumentException("The target must be another read-only transaction.", nameof(target));
        }

        // The library keeps the passed handle, so the target doesn't need to be updated.
        var clone = target.handle;

        Exceptions.ThrowOnError(Native.mdbx_txn_clone(this.handle, ref clone, context));
    }

    /// <summary>
    /// Starts a read-write transaction nested into this one. Requires an environment opened without
    /// <see cref="MDBX_env_flags.MDBX_WRITEMAP"/>, see <see cref="OperateParameters.NestedTransactions"/>.
    /// </summary>
    public Txn StartNested() => new(this.envHandle, MDBX_txn_flags.MDBX_TXN_READWRITE, this.handle);

    public TxnSafeHandle Handle => this.handle;

    /// <summary>
    /// The transaction's ID. For a read-only transaction, this corresponds to the snapshot being read,
    /// so concurrent readers will frequently have the same ID.
    /// </summary>
    public ulong Id => Native.mdbx_txn_id(this.handle);

    /// <summary>Whether the transaction is read-only.</summary>
    public bool IsReadOnly => this.isReadOnly;

    /// <summary>Opens a cursor for a map in this transaction's environment.</summary>
    public Cursor OpenCursor(MapHandle map) => new(this, map);

    /// <summary>
    /// Opens an existing map (table) with the given name, or the main (unnamed) one if the name is <c>null</c>,
    /// which is the default.
    /// </summary>
    /// <exception cref="NotFoundException">The map does not exist.</exception>
    /// <exception cref="IncompatibleOperationException">The map was created with other modes.</exception>
    // Preferred over the overload with a binary name, so a null name still means the main map.
    [OverloadResolutionPriority(1)]
    public MapHandle OpenMap(string? name = null, KeyMode keyMode = KeyMode.Usual, ValueMode valueMode = ValueMode.Single)
        => this.OpenMap(name, (MDBX_db_flags)keyMode | (MDBX_db_flags)valueMode);

    /// <summary>Opens an existing map (table) with whatever modes it was created.</summary>
    // Preferred over the overload with a binary name, so a null name still means the main map.
    [OverloadResolutionPriority(1)]
    public MapHandle OpenMapAccede(string? name) => this.OpenMap(name, MDBX_db_flags.MDBX_DB_ACCEDE);

    /// <summary>Opens the map (table) with the given name, creating it if it does not exist.</summary>
    // Preferred over the overload with a binary name, so a null name still means the main map.
    [OverloadResolutionPriority(1)]
    public MapHandle CreateMap(string? name, KeyMode keyMode = KeyMode.Usual, ValueMode valueMode = ValueMode.Single)
        => this.OpenMap(name, MDBX_db_flags.MDBX_CREATE | (MDBX_db_flags)keyMode | (MDBX_db_flags)valueMode);

    /// <summary>Opens the map (table) with the flags of the C API.</summary>
    // Preferred over the overload with a binary name, so a null name still means the main map.
    [OverloadResolutionPriority(1)]
    public MapHandle OpenMap(string? name, MDBX_db_flags flags)
    {
        if (name is not null && this.IsOutsideSnapshot(EncodeKey(name, stackalloc byte[Utf8Keys.StackSize]), flags))
        {
            Exceptions.ThrowOnError(MDBX_error.MDBX_NOTFOUND);
        }

        Exceptions.ThrowOnError(Native.mdbx_dbi_open(this.handle, name, flags, out var dbi));

        return new MapHandle(dbi);
    }

    /// <summary>Renames the named map. Requires a read-write transaction.</summary>
    // Preferred over the overload with a binary name, so a null name still means the main map.
    [OverloadResolutionPriority(1)]
    public void RenameMap(MapHandle map, string newName)
    {
        Exceptions.ThrowOnError(Native.mdbx_dbi_rename(this.handle, map.Dbi, newName));
    }

    /// <summary>Deletes the map from the environment and closes its handle.</summary>
    public void DropMap(MapHandle map)
    {
        Exceptions.ThrowOnError(Native.mdbx_drop(this.handle, map.Dbi, true));
    }

    /// <summary>Removes all the records of the map.</summary>
    public void ClearMap(MapHandle map)
    {
        Exceptions.ThrowOnError(Native.mdbx_drop(this.handle, map.Dbi, false));
    }

    // Maps with binary names, which aren't necessarily valid UTF-8, same as the overloads of the C++ API taking a slice.

    /// <summary>Opens an existing map (table) with a binary name.</summary>
    /// <exception cref="NotFoundException">The map does not exist.</exception>
    /// <exception cref="IncompatibleOperationException">The map was created with other modes.</exception>
    public MapHandle OpenMap(ReadOnlySpan<byte> name, KeyMode keyMode = KeyMode.Usual, ValueMode valueMode = ValueMode.Single)
        => this.OpenMap(name, (MDBX_db_flags)keyMode | (MDBX_db_flags)valueMode);

    /// <summary>Opens an existing map (table) with a binary name, with whatever modes it was created.</summary>
    public MapHandle OpenMapAccede(ReadOnlySpan<byte> name) => this.OpenMap(name, MDBX_db_flags.MDBX_DB_ACCEDE);

    /// <summary>Opens the map (table) with a binary name, creating it if it does not exist.</summary>
    public MapHandle CreateMap(ReadOnlySpan<byte> name, KeyMode keyMode = KeyMode.Usual, ValueMode valueMode = ValueMode.Single)
        => this.OpenMap(name, MDBX_db_flags.MDBX_CREATE | (MDBX_db_flags)keyMode | (MDBX_db_flags)valueMode);

    /// <summary>Opens the map (table) with a binary name and the flags of the C API.</summary>
    public unsafe MapHandle OpenMap(ReadOnlySpan<byte> name, MDBX_db_flags flags)
    {
        if (this.IsOutsideSnapshot(name, flags))
        {
            Exceptions.ThrowOnError(MDBX_error.MDBX_NOTFOUND);
        }

        fixed (byte* namePtr = name)
        {
            var nameVal = new MDBX_val(namePtr, name);

            Exceptions.ThrowOnError(Native.mdbx_dbi_open2(this.handle, in nameVal, flags, out var dbi));

            return new MapHandle(dbi);
        }
    }

    /// <summary>
    /// Whether the transaction sees the named map: one of its snapshot, or one it created. Looks the name up in the
    /// main map, which holds a record of each named map, without opening the map.
    /// </summary>
    public bool HasMap(string name) => this.HasMap(EncodeKey(name, stackalloc byte[Utf8Keys.StackSize]));

    /// <inheritdoc cref="HasMap(string)"/>
    public bool HasMap(ReadOnlySpan<byte> name)
    {
        var error = this.FindMapRecord(name);
        if (error == MDBX_error.MDBX_NOTFOUND)
        {
            return false;
        }

        Exceptions.ThrowOnError(error);
        return true;
    }

    /// <summary>
    /// Whether a read-only transaction is opening a map its snapshot doesn't have, which it mustn't pass to
    /// <c>mdbx_dbi_open</c>: the handles of libmdbx belong to the environment, and if another transaction already has
    /// one for the name, e.g. the write transaction creating the map, libmdbx either returns it as valid, or closes it,
    /// so that the other transactions using it fail with <see cref="MDBX_error.MDBX_BAD_DBI"/>.
    /// </summary>
    /// <remarks>Any other error of the lookup is left to <c>mdbx_dbi_open</c> to report.</remarks>
    private bool IsOutsideSnapshot(ReadOnlySpan<byte> name, MDBX_db_flags flags)
        => this.isReadOnly && (flags & MDBX_db_flags.MDBX_CREATE) == 0 && this.FindMapRecord(name) == MDBX_error.MDBX_NOTFOUND;

    // The handle of the main (unnamed) map: MAIN_DBI of libmdbx.
    private const uint MainMapDbi = 1;

    /// <summary>Looks the name up in the main map, where libmdbx records the named maps.</summary>
    private unsafe MDBX_error FindMapRecord(ReadOnlySpan<byte> name)
    {
        fixed (byte* namePtr = name)
        {
            var key = new MDBX_val(namePtr, name);
            return Native.mdbx_get(this.handle, MainMapDbi, in key, out _);
        }
    }

    /// <summary>Renames the named map to a binary name. Requires a read-write transaction.</summary>
    public unsafe void RenameMap(MapHandle map, ReadOnlySpan<byte> newName)
    {
        fixed (byte* namePtr = newName)
        {
            var nameVal = new MDBX_val(namePtr, newName);

            Exceptions.ThrowOnError(Native.mdbx_dbi_rename2(this.handle, map.Dbi, in nameVal));
        }
    }

    /// <summary>
    /// Returns the flags the map was created with and the state of its handle. Same as <c>get_map_flags()</c> of the
    /// C++ API.
    /// </summary>
    public MapInfo GetMapFlags(MapHandle map)
    {
        Exceptions.ThrowOnError(Native.mdbx_dbi_flags_ex(this.handle, map.Dbi, out var flags, out var state));

        return new MapInfo(flags, state);
    }

    /// <summary>Returns the current value of the sequence of the map. Same as <c>sequence()</c> of the C++ API.</summary>
    public ulong Sequence(MapHandle map) => this.Sequence(map, 0);

    /// <summary>
    /// Increases the sequence of the map, which provides unique increasing numbers, e.g. for IDs.
    /// Same as <c>sequence()</c> of the C++ API with an increment.
    /// </summary>
    /// <remarks>
    /// The change becomes visible to other transactions when this one is committed, and is discarded on abort.
    /// </remarks>
    /// <param name="increment">How much to increase the sequence by. Must be 0 in a read-only transaction.</param>
    /// <returns>The value of the sequence before the increase, so the numbers from it up to it plus the increment
    /// minus 1 are allocated.</returns>
    /// <exception cref="OverflowException">The sequence would overflow.</exception>
    public ulong Sequence(MapHandle map, ulong increment)
    {
        var errorCode = Native.mdbx_dbi_sequence(this.handle, map.Dbi, out var result, increment);

        if (errorCode == MDBX_error.MDBX_RESULT_TRUE)
        {
            throw new OverflowException("The sequence of the map would overflow.");
        }

        Exceptions.ThrowOnError(errorCode);
        return result;
    }

    /// <summary>
    /// Sets the <c>x</c>, <c>y</c> and <c>z</c> markers (aka "canary") of the environment, e.g. to keep the state of
    /// replication. Same as <c>put_canary()</c> of the C++ API.
    /// </summary>
    /// <remarks>
    /// <c>v</c> is ignored, and set to the number of this transaction if any of the other markers change.
    /// </remarks>
    public Txn PutCanary(in MDBX_canary canary)
    {
        Exceptions.ThrowOnError(Native.mdbx_canary_put(this.handle, in canary));

        return this;
    }

    /// <summary>Returns the markers (aka "canary") of the environment. Same as <c>get_canary()</c> of the C++ API.</summary>
    public MDBX_canary GetCanary()
    {
        Exceptions.ThrowOnError(Native.mdbx_canary_get(this.handle, out var canary));

        return canary;
    }

    // Comparing by the native comparators of a map, which take its key and value modes into account.

    /// <summary>
    /// Compares two keys the same way as the map orders them. Same as <c>compare_keys()</c> of the C++ API.
    /// </summary>
    /// <returns>A negative number if <paramref name="a"/> goes first, 0 if equal, and a positive number otherwise.</returns>
    public unsafe int CompareKeys(MapHandle map, scoped ReadOnlySpan<byte> a, scoped ReadOnlySpan<byte> b)
    {
        fixed (byte* aPtr = a)
        fixed (byte* bPtr = b)
        {
            return Native.mdbx_cmp(this.handle, map.Dbi, new MDBX_val(aPtr, a), new MDBX_val(bPtr, b));
        }
    }

    /// <summary>
    /// Compares two values the same way as the map orders the values of a key. Same as <c>compare_values()</c> of the
    /// C++ API.
    /// </summary>
    /// <returns>A negative number if <paramref name="a"/> goes first, 0 if equal, and a positive number otherwise.</returns>
    public unsafe int CompareValues(MapHandle map, scoped ReadOnlySpan<byte> a, scoped ReadOnlySpan<byte> b)
    {
        fixed (byte* aPtr = a)
        fixed (byte* bPtr = b)
        {
            return Native.mdbx_dcmp(this.handle, map.Dbi, new MDBX_val(aPtr, a), new MDBX_val(bPtr, b));
        }
    }

    // Estimating the number of items in a range, e.g. to plan queries. The results are approximate.

    /// <summary>
    /// Estimates the number of items from the key to the other one. Same as <c>estimate()</c> of the C++ API.
    /// </summary>
    /// <returns>The estimated number of items, negative if <paramref name="to"/> goes before <paramref name="from"/>.</returns>
    public unsafe long Estimate(MapHandle map, scoped ReadOnlySpan<byte> from, scoped ReadOnlySpan<byte> to)
    {
        fixed (byte* fromPtr = from)
        fixed (byte* toPtr = to)
        {
            var fromKey = new MDBX_val(fromPtr, from);
            var toKey = new MDBX_val(toPtr, to);

            return this.EstimateRange(map, &fromKey, null, &toKey, null);
        }
    }

    /// <summary>
    /// Estimates the number of items from the key/value pair to the other one, in maps with multiple values per key.
    /// Same as <c>estimate()</c> of the C++ API with pairs.
    /// </summary>
    /// <returns>The estimated number of items, negative if the end goes before the beginning.</returns>
    public unsafe long Estimate(MapHandle map, scoped ReadOnlySpan<byte> fromKey, scoped ReadOnlySpan<byte> fromValue,
        scoped ReadOnlySpan<byte> toKey, scoped ReadOnlySpan<byte> toValue)
    {
        fixed (byte* fromKeyPtr = fromKey)
        fixed (byte* fromValuePtr = fromValue)
        fixed (byte* toKeyPtr = toKey)
        fixed (byte* toValuePtr = toValue)
        {
            var fromKeyVal = new MDBX_val(fromKeyPtr, fromKey);
            var fromValueVal = new MDBX_val(fromValuePtr, fromValue);
            var toKeyVal = new MDBX_val(toKeyPtr, toKey);
            var toValueVal = new MDBX_val(toValuePtr, toValue);

            return this.EstimateRange(map, &fromKeyVal, &fromValueVal, &toKeyVal, &toValueVal);
        }
    }

    /// <summary>
    /// Estimates the number of items from the first one to the key. Same as <c>estimate_from_first()</c> of the C++ API.
    /// </summary>
    public unsafe long EstimateFromFirst(MapHandle map, scoped ReadOnlySpan<byte> to)
    {
        fixed (byte* toPtr = to)
        {
            var toKey = new MDBX_val(toPtr, to);

            return this.EstimateRange(map, null, null, &toKey, null);
        }
    }

    /// <summary>
    /// Estimates the number of items from the key to the last one. Same as <c>estimate_to_last()</c> of the C++ API.
    /// </summary>
    public unsafe long EstimateToLast(MapHandle map, scoped ReadOnlySpan<byte> from)
    {
        fixed (byte* fromPtr = from)
        {
            var fromKey = new MDBX_val(fromPtr, from);

            return this.EstimateRange(map, &fromKey, null, null, null);
        }
    }

    private unsafe long EstimateRange(MapHandle map, MDBX_val* fromKey, MDBX_val* fromValue, MDBX_val* toKey,
        MDBX_val* toValue)
    {
        Exceptions.ThrowOnError(Native.mdbx_estimate_range(this.handle, map.Dbi, fromKey, fromValue, toKey, toValue,
            out var distance));

        return distance;
    }

    /// <summary>
    /// Removes the key and returns its value. Same as <c>extract()</c> of the C++ API.
    /// </summary>
    /// <returns>A copy of the removed value.</returns>
    /// <exception cref="NotFoundException">The key is not found.</exception>
    /// <exception cref="MultivalueException">The key has multiple values.</exception>
    public byte[] Extract(MapHandle map, scoped ReadOnlySpan<byte> key)
        => this.TryExtract(map, key, out var value) ? value : throw Exceptions.Create(MDBX_error.MDBX_NOTFOUND);

    /// <summary>Same as <c>Extract</c>, but returns false if the key is not found.</summary>
    /// <exception cref="MultivalueException">The key has multiple values.</exception>
    public unsafe bool TryExtract(MapHandle map, scoped ReadOnlySpan<byte> key, [NotNullWhen(true)] out byte[]? value)
    {
        if (!this.TryGet(map, key, out var current))
        {
            value = null;
            return false;
        }

        var buffer = new byte[current.Length];

        fixed (byte* keyPtr = key)
        fixed (byte* bufferPtr = buffer)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var oldValue = new MDBX_val(bufferPtr, (nuint)buffer.Length);

            // Without a new value it removes the key. The old value is copied to the buffer if its page is modified by
            // this transaction, otherwise the old value points to the unmodified page, which is still readable.
            Exceptions.ThrowOnError(Native.mdbx_replace(this.handle, map.Dbi, in keySpan, 0, ref oldValue,
                MDBX_put_flags.MDBX_CURRENT));

            value = oldValue.iov_base == (nint)bufferPtr ? buffer : oldValue.AsSpan().ToArray();
            return true;
        }
    }

    /// <inheritdoc cref="Extract(MapHandle, ReadOnlySpan{byte})"/>
    public byte[] Extract(MapHandle map, scoped ReadOnlySpan<char> key) => this.Extract(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]));

    /// <inheritdoc cref="TryExtract(MapHandle, ReadOnlySpan{byte}, out byte[])"/>
    public bool TryExtract(MapHandle map, scoped ReadOnlySpan<char> key, [NotNullWhen(true)] out byte[]? value)
        => this.TryExtract(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), out value);

    /// <inheritdoc cref="Extract(MapHandle, ReadOnlySpan{byte})"/>
    public byte[] Extract(MapHandle map, uint key) => this.Extract(map, IntegerKey.AsBytes(in key));

    /// <inheritdoc cref="Extract(MapHandle, ReadOnlySpan{byte})"/>
    public byte[] Extract(MapHandle map, ulong key) => this.Extract(map, IntegerKey.AsBytes(in key));

    /// <summary>
    /// Returns which depths the values of the keys have in a multi-value map, as a bitmask.
    /// Same as <c>get_tree_deepmask()</c> of the C++ API.
    /// </summary>
    /// <returns>
    /// The bitmask, where bit 0 is set if some key has a single value, bit 1 if some key keeps its values in a nested
    /// page, and bit N if some key has a nested tree of height N. It is 0 for an empty map or a map with a single
    /// value per key.
    /// </returns>
    public uint GetTreeDeepmask(MapHandle map)
    {
        var errorCode = Native.mdbx_dbi_dupsort_depthmask(this.handle, map.Dbi, out var mask);

        // MDBX_RESULT_TRUE means the map isn't a multi-value one, so it has no nested trees.
        if (errorCode == MDBX_error.MDBX_RESULT_TRUE)
        {
            return 0;
        }

        Exceptions.ThrowOnError(errorCode);
        return mask;
    }

    /// <summary>Returns the statistics of the map.</summary>
    public MDBX_stat GetMapStat(MapHandle map)
    {
        Exceptions.ThrowOnError(Native.mdbx_dbi_stat(this.handle, map.Dbi, out var stat, (nuint)Unsafe.SizeOf<MDBX_stat>()));

        return stat;
    }

    /// <summary>Returns the value of the key, without copying it.</summary>
    /// <remarks><inheritdoc cref="Txn" path="/remarks/node()"/></remarks>
    /// <exception cref="NotFoundException">The key is not found.</exception>
    public unsafe ReadOnlySpan<byte> Get(MapHandle map, scoped ReadOnlySpan<byte> key)
    {
        fixed (byte *keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);

            Exceptions.ThrowOnError(Native.mdbx_get(this.handle, map.Dbi, in keySpan, out var data));

            return data.AsSpan();
        }
    }

    /// <summary>Same as <c>Get</c>, but returns false if the key is not found.</summary>
    /// <remarks><inheritdoc cref="Get(MapHandle, ReadOnlySpan{byte})" path="/remarks/node()"/></remarks>
    public unsafe bool TryGet(MapHandle map, scoped ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
    {
        fixed (byte* keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);

            var errorCode = Native.mdbx_get(this.handle, map.Dbi, in keySpan, out var data);

            if (errorCode == MDBX_error.MDBX_NOTFOUND)
            {
                value = default;
                return false;
            }

            Exceptions.ThrowOnError(errorCode);

            value = data.AsSpan();
            return true;
        }
    }

    /// <inheritdoc cref="Get(MapHandle, ReadOnlySpan{byte})"/>
    public ReadOnlySpan<byte> Get(MapHandle map, scoped ReadOnlySpan<char> key) => this.Get(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]));

    /// <inheritdoc cref="TryGet(MapHandle, ReadOnlySpan{byte}, out ReadOnlySpan{byte})"/>
    public bool TryGet(MapHandle map, scoped ReadOnlySpan<char> key, out ReadOnlySpan<byte> value)
        => this.TryGet(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), out value);

    /// <summary>
    /// Returns the first value of the key and the number of its values, without copying the value.
    /// Same as <c>get()</c> of the C++ API with <c>values_count</c>.
    /// </summary>
    /// <remarks><inheritdoc cref="Txn" path="/remarks/node()"/></remarks>
    /// <exception cref="NotFoundException">The key is not found.</exception>
    public ReadOnlySpan<byte> Get(MapHandle map, scoped ReadOnlySpan<byte> key, out nuint valuesCount)
    {
        Exceptions.ThrowOnError(this.GetEx(map, key, out var value, out valuesCount));
        return value;
    }

    /// <summary>Same as <c>Get</c> with the values count, but returns false if the key is not found.</summary>
    /// <remarks><inheritdoc cref="Txn" path="/remarks/node()"/></remarks>
    /// <returns>false if the key is not found, then <paramref name="valuesCount"/> is 0.</returns>
    public bool TryGet(MapHandle map, scoped ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value, out nuint valuesCount)
    {
        var errorCode = this.GetEx(map, key, out value, out valuesCount);

        if (errorCode == MDBX_error.MDBX_NOTFOUND)
        {
            valuesCount = 0;
            return false;
        }

        Exceptions.ThrowOnError(errorCode);
        return true;
    }

    /// <inheritdoc cref="Get(MapHandle, ReadOnlySpan{byte}, out nuint)"/>
    public ReadOnlySpan<byte> Get(MapHandle map, scoped ReadOnlySpan<char> key, out nuint valuesCount)
        => this.Get(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), out valuesCount);

    /// <inheritdoc cref="TryGet(MapHandle, ReadOnlySpan{byte}, out ReadOnlySpan{byte}, out nuint)"/>
    public bool TryGet(MapHandle map, scoped ReadOnlySpan<char> key, out ReadOnlySpan<byte> value, out nuint valuesCount)
        => this.TryGet(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), out value, out valuesCount);

    private unsafe MDBX_error GetEx(MapHandle map, scoped ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value,
        out nuint valuesCount)
    {
        fixed (byte* keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);

            var errorCode = Native.mdbx_get_ex(this.handle, map.Dbi, ref keySpan, out var data, out valuesCount);

            value = errorCode == MDBX_error.MDBX_SUCCESS ? data.AsSpan() : default;
            return errorCode;
        }
    }

    // Copying reads, which return values that stay valid after the transaction ends,
    // like mdbx::buffer of the C++ API.

    /// <summary>Returns a copy of the value of the key, which stays valid after the transaction ends.</summary>
    /// <exception cref="NotFoundException">The key is not found.</exception>
    public byte[] GetCopy(MapHandle map, scoped ReadOnlySpan<byte> key) => this.Get(map, key).ToArray();

    /// <inheritdoc cref="GetCopy(MapHandle, ReadOnlySpan{byte})"/>
    public byte[] GetCopy(MapHandle map, scoped ReadOnlySpan<char> key) => this.GetCopy(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]));

    /// <inheritdoc cref="GetCopy(MapHandle, ReadOnlySpan{byte})"/>
    public byte[] GetCopy(MapHandle map, uint key) => this.GetCopy(map, IntegerKey.AsBytes(in key));

    /// <inheritdoc cref="GetCopy(MapHandle, ReadOnlySpan{byte})"/>
    public byte[] GetCopy(MapHandle map, ulong key) => this.GetCopy(map, IntegerKey.AsBytes(in key));

    /// <summary>
    /// Same as <see cref="GetCopy(MapHandle, ReadOnlySpan{byte})"/>, but returns false if the key is not found.
    /// </summary>
    public bool TryGetCopy(MapHandle map, scoped ReadOnlySpan<byte> key, [NotNullWhen(true)] out byte[]? value)
    {
        if (this.TryGet(map, key, out var span))
        {
            value = span.ToArray();
            return true;
        }

        value = null;
        return false;
    }

    /// <inheritdoc cref="TryGetCopy(MapHandle, ReadOnlySpan{byte}, out byte[])"/>
    public bool TryGetCopy(MapHandle map, scoped ReadOnlySpan<char> key, [NotNullWhen(true)] out byte[]? value)
        => this.TryGetCopy(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), out value);

    /// <inheritdoc cref="TryGetCopy(MapHandle, ReadOnlySpan{byte}, out byte[])"/>
    public bool TryGetCopy(MapHandle map, uint key, [NotNullWhen(true)] out byte[]? value)
        => this.TryGetCopy(map, IntegerKey.AsBytes(in key), out value);

    /// <inheritdoc cref="TryGetCopy(MapHandle, ReadOnlySpan{byte}, out byte[])"/>
    public bool TryGetCopy(MapHandle map, ulong key, [NotNullWhen(true)] out byte[]? value)
        => this.TryGetCopy(map, IntegerKey.AsBytes(in key), out value);

    /// <summary>Copies the value of the key into the caller's buffer, without allocating.</summary>
    /// <param name="destination">The buffer, which must be large enough for the value.</param>
    /// <param name="written">The length of the value.</param>
    /// <returns>false if the key is not found.</returns>
    /// <exception cref="ArgumentException">The buffer is too small, the message tells the required length.</exception>
    public bool TryGet(MapHandle map, scoped ReadOnlySpan<byte> key, Span<byte> destination, out int written)
    {
        if (!this.TryGet(map, key, out var value))
        {
            written = 0;
            return false;
        }

        if (!value.TryCopyTo(destination))
        {
            throw new ArgumentException(
                $"The buffer has {destination.Length} bytes, while the value has {value.Length}.", nameof(destination));
        }

        written = value.Length;
        return true;
    }

    /// <inheritdoc cref="TryGet(MapHandle, ReadOnlySpan{byte}, Span{byte}, out int)"/>
    public bool TryGet(MapHandle map, scoped ReadOnlySpan<char> key, Span<byte> destination, out int written)
        => this.TryGet(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), destination, out written);

    /// <inheritdoc cref="TryGet(MapHandle, ReadOnlySpan{byte}, Span{byte}, out int)"/>
    public bool TryGet(MapHandle map, uint key, Span<byte> destination, out int written)
        => this.TryGet(map, IntegerKey.AsBytes(in key), destination, out written);

    /// <inheritdoc cref="TryGet(MapHandle, ReadOnlySpan{byte}, Span{byte}, out int)"/>
    public bool TryGet(MapHandle map, ulong key, Span<byte> destination, out int written)
        => this.TryGet(map, IntegerKey.AsBytes(in key), destination, out written);

    /// <summary>Appends a copy of the value of the key to the buffer writer, e.g. an <see cref="ArrayBufferWriter{T}"/>.</summary>
    /// <returns>false if the key is not found, in which case nothing is written.</returns>
    public bool TryGet(MapHandle map, scoped ReadOnlySpan<byte> key, IBufferWriter<byte> destination)
    {
        if (!this.TryGet(map, key, out var value))
        {
            return false;
        }

        destination.Write(value);
        return true;
    }

    /// <inheritdoc cref="TryGet(MapHandle, ReadOnlySpan{byte}, IBufferWriter{byte})"/>
    public bool TryGet(MapHandle map, scoped ReadOnlySpan<char> key, IBufferWriter<byte> destination)
        => this.TryGet(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), destination);

    /// <inheritdoc cref="TryGet(MapHandle, ReadOnlySpan{byte}, IBufferWriter{byte})"/>
    public bool TryGet(MapHandle map, uint key, IBufferWriter<byte> destination)
        => this.TryGet(map, IntegerKey.AsBytes(in key), destination);

    /// <inheritdoc cref="TryGet(MapHandle, ReadOnlySpan{byte}, IBufferWriter{byte})"/>
    public bool TryGet(MapHandle map, ulong key, IBufferWriter<byte> destination)
        => this.TryGet(map, IntegerKey.AsBytes(in key), destination);

    /// <summary>
    /// Same as <see cref="Get(MapHandle, ReadOnlySpan{byte})"/>, but uses the cache entry of the key to check quickly
    /// whether the value has changed, instead of a full B-tree search.
    /// </summary>
    /// <param name="entry">
    /// The cache entry of the key, <c>default</c> before the first use. It is updated in place,
    /// so it must be a variable, a field or an array element, not a copy.
    /// </param>
    /// <param name="singleThreaded">
    /// Whether the entry is used by a single thread only, which allows a faster code path.
    /// Sharing the entry between threads requires <see cref="MDBX_env_flags.MDBX_NOSTICKYTHREADS"/>.
    /// </param>
    /// <remarks><inheritdoc cref="Get(MapHandle, ReadOnlySpan{byte})" path="/remarks/node()"/></remarks>
    /// <exception cref="NotFoundException">The key is not found.</exception>
    public ReadOnlySpan<byte> GetCached(MapHandle map, scoped ReadOnlySpan<byte> key, ref MDBX_cache_entry entry,
        bool singleThreaded = false)
    {
        var result = this.GetCachedCore(map, key, ref entry, singleThreaded, out var data);

        Exceptions.ThrowOnError(result.errcode);

        return data.AsSpan();
    }

    /// <summary>
    /// Same as <see cref="TryGet(MapHandle, ReadOnlySpan{byte}, out ReadOnlySpan{byte})"/>, but uses the cache entry
    /// of the key. See <see cref="GetCached(MapHandle, ReadOnlySpan{byte}, ref MDBX_cache_entry, bool)"/> for details.
    /// </summary>
    /// <param name="status">How the cache entry was used to get the result.</param>
    /// <remarks><inheritdoc cref="Get(MapHandle, ReadOnlySpan{byte})" path="/remarks/node()"/></remarks>
    public bool TryGetCached(MapHandle map, scoped ReadOnlySpan<byte> key, ref MDBX_cache_entry entry,
        out ReadOnlySpan<byte> value, out MDBX_cache_status status, bool singleThreaded = false)
    {
        var result = this.GetCachedCore(map, key, ref entry, singleThreaded, out var data);

        status = result.status;

        if (result.errcode == MDBX_error.MDBX_NOTFOUND)
        {
            value = default;
            return false;
        }

        Exceptions.ThrowOnError(result.errcode);

        value = data.AsSpan();
        return true;
    }

    /// <inheritdoc cref="GetCached(MapHandle, ReadOnlySpan{byte}, ref MDBX_cache_entry, bool)"/>
    public ReadOnlySpan<byte> GetCached(MapHandle map, scoped ReadOnlySpan<char> key, ref MDBX_cache_entry entry,
        bool singleThreaded = false)
        => this.GetCached(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), ref entry, singleThreaded);

    /// <inheritdoc cref="TryGetCached(MapHandle, ReadOnlySpan{byte}, ref MDBX_cache_entry, out ReadOnlySpan{byte}, out MDBX_cache_status, bool)"/>
    public bool TryGetCached(MapHandle map, scoped ReadOnlySpan<char> key, ref MDBX_cache_entry entry,
        out ReadOnlySpan<byte> value, out MDBX_cache_status status, bool singleThreaded = false)
        => this.TryGetCached(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), ref entry, out value, out status, singleThreaded);

    private unsafe MDBX_cache_result GetCachedCore(MapHandle map, scoped ReadOnlySpan<byte> key,
        ref MDBX_cache_entry entry, bool singleThreaded, out MDBX_val data)
    {
        fixed (byte* keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);

            return singleThreaded
                ? Native.mdbx_cache_get_SingleThreaded(this.handle, map.Dbi, in keySpan, out data, ref entry)
                : Native.mdbx_cache_get(this.handle, map.Dbi, in keySpan, out data, ref entry);
        }
    }

    /// <summary>Writes one value for the key using the specified flags.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="flags"/> includes <see cref="MDBX_put_flags.MDBX_RESERVE"/> or <see cref="MDBX_put_flags.MDBX_MULTIPLE"/>.
    /// </exception>
    public unsafe void Put(MapHandle map, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
    {
        Exceptions.ValidateSpanWriteFlags(flags);

        fixed (byte* keyPtr = key)
        fixed (byte* valPtr = value)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valSpan = new MDBX_val(valPtr, value);

            Exceptions.ThrowOnError(Native.mdbx_put(this.handle, map.Dbi, in keySpan, in valSpan, flags));
        }
    }

    /// <inheritdoc cref="Put(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{byte}, MDBX_put_flags)"/>
    public void Put(MapHandle map, scoped ReadOnlySpan<char> key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), value, flags);

    /// <summary>
    /// Inserts a new key with the value, without overwriting. Same as <c>Put</c> with
    /// <see cref="MDBX_put_flags.MDBX_NOOVERWRITE"/>.
    /// </summary>
    /// <exception cref="KeyExistsException">The key already exists.</exception>
    public void Insert(MapHandle map, scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<byte> value)
        => this.Put(map, key, value, MDBX_put_flags.MDBX_NOOVERWRITE);

    public void Insert(MapHandle map, scoped ReadOnlySpan<char> key, scoped ReadOnlySpan<byte> value)
        => this.Insert(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), value);

    /// <summary>Inserts the value of the key or overwrites the existing one.</summary>
    public void Upsert(MapHandle map, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value) => this.Put(map, key, value);

    public void Upsert(MapHandle map, scoped ReadOnlySpan<char> key, ReadOnlySpan<byte> value)
        => this.Put(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), value);

    /// <summary>Overwrites the value of an existing key.</summary>
    /// <exception cref="NotFoundException">The key is not found.</exception>
    public void Update(MapHandle map, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value)
        => this.Put(map, key, value, MDBX_put_flags.MDBX_CURRENT);

    public void Update(MapHandle map, scoped ReadOnlySpan<char> key, ReadOnlySpan<byte> value)
        => this.Update(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), value);

    /// <summary>
    /// Appends a key which is not less than all the keys of the map, which is faster than inserting.
    /// Same as <c>append()</c> of the C++ API.
    /// </summary>
    /// <param name="multivalueOrderPreserved">
    /// For maps with multiple values per key, whether the value must also be not less than the values of the key,
    /// which appends the values in order too (<see cref="MDBX_put_flags.MDBX_APPENDDUP"/>).
    /// </param>
    /// <exception cref="KeyMismatchException">The key (or the value) is out of order.</exception>
    public void Append(MapHandle map, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value, bool multivalueOrderPreserved = true)
        => this.Put(map, key, value, multivalueOrderPreserved
            ? MDBX_put_flags.MDBX_APPEND | MDBX_put_flags.MDBX_APPENDDUP
            : MDBX_put_flags.MDBX_APPEND);

    /// <inheritdoc cref="Append(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{byte}, bool)"/>
    public void Append(MapHandle map, scoped ReadOnlySpan<char> key, ReadOnlySpan<byte> value,
        bool multivalueOrderPreserved = true)
        => this.Append(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), value, multivalueOrderPreserved);

    /// <summary>Same as <c>Insert</c>, but doesn't fail if the key already exists.</summary>
    /// <returns>false if the key already exists.</returns>
    public unsafe bool TryInsert(MapHandle map, scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<byte> value)
    {
        fixed (byte* keyPtr = key)
        fixed (byte* valPtr = value)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valSpan = new MDBX_val(valPtr, value);

            var errorCode = Native.mdbx_put(this.handle, map.Dbi, in keySpan, in valSpan, MDBX_put_flags.MDBX_NOOVERWRITE);

            if (errorCode == MDBX_error.MDBX_KEYEXIST)
            {
                return false;
            }

            Exceptions.ThrowOnError(errorCode);
            return true;
        }
    }

    public bool TryInsert(MapHandle map, scoped ReadOnlySpan<char> key, scoped ReadOnlySpan<byte> value)
        => this.TryInsert(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), value);

    /// <summary>Deletes the key and all of its values.</summary>
    /// <returns>false if the key is not found.</returns>
    public unsafe bool Erase(MapHandle map, scoped ReadOnlySpan<byte> key)
    {
        fixed (byte* keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);

            return EraseResult(Native.mdbx_del(this.handle, map.Dbi, in keySpan, 0));
        }
    }

    /// <summary>Deletes the key/value pair.</summary>
    /// <returns>false if the pair is not found.</returns>
    public unsafe bool Erase(MapHandle map, scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<byte> value)
    {
        fixed (byte* keyPtr = key)
        fixed (byte* valuePtr = value)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valueSpan = new MDBX_val(valuePtr, value);

            return EraseResult(Native.mdbx_del(this.handle, map.Dbi, in keySpan, in valueSpan));
        }
    }

    public bool Erase(MapHandle map, scoped ReadOnlySpan<char> key) => this.Erase(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]));

    public bool Erase(MapHandle map, scoped ReadOnlySpan<char> key, scoped ReadOnlySpan<byte> value)
        => this.Erase(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), value);

    /// <summary>
    /// Parks a read-only transaction, so it doesn't prevent writers from reusing the space while it is idle.
    /// </summary>
    /// <param name="autoUnpark">
    /// Whether the transaction may be used again without calling <see cref="UnparkReading"/>.
    /// </param>
    /// <remarks>
    /// Discard all borrowed spans from the transaction and its cursors before parking. A writer can reclaim pages
    /// from the parked snapshot even when automatic unparking is enabled. Read fresh values after resuming.
    /// </remarks>
    public void ParkReading(bool autoUnpark = true)
    {
        Exceptions.ThrowOnError(Native.mdbx_txn_park(this.handle, autoUnpark));
    }

    /// <summary>Resumes a parked transaction.</summary>
    /// <param name="restartIfOusted">
    /// Whether to restart the transaction on a new snapshot if a writer has reclaimed the parked one.
    /// </param>
    /// <returns>true if the transaction was restarted.</returns>
    public bool UnparkReading(bool restartIfOusted = true)
    {
        var errorCode = Native.mdbx_txn_unpark(this.handle, restartIfOusted);

        if (errorCode == MDBX_error.MDBX_RESULT_TRUE)
        {
            return true;
        }

        Exceptions.ThrowOnError(errorCode);
        return false;
    }

    /// <summary>Replaces the value for a key, inserting it if it does not exist.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="flags"/> requests a reserved buffer, multiple values, or selection of a specific duplicate value.
    /// </exception>
    public unsafe void Replace(MapHandle map, scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<byte> value,
        MDBX_put_flags flags = default)
    {
        Exceptions.ValidateSpanWriteFlags(flags);

        if ((flags & (MDBX_put_flags.MDBX_CURRENT | MDBX_put_flags.MDBX_NOOVERWRITE)) ==
            (MDBX_put_flags.MDBX_CURRENT | MDBX_put_flags.MDBX_NOOVERWRITE))
        {
            throw new ArgumentException("Selecting a duplicate value requires an old-value argument.", nameof(flags));
        }

        var oldValueLength = this.TryGet(map, key, out var oldValue) ? oldValue.Length : 0;
        var oldValueBuffer = new byte[Math.Max(oldValueLength, 1)];

        fixed (byte* keyPtr = key)
        fixed (byte* valuePtr = value)
        fixed (byte* oldValuePtr = oldValueBuffer)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valueSpan = new MDBX_val(valuePtr, value);
            var oldValueSpan = new MDBX_val(oldValuePtr, (nuint)oldValueBuffer.Length);

            Exceptions.ThrowOnError(Native.mdbx_replace(this.handle, map.Dbi, in keySpan, in valueSpan, ref oldValueSpan, flags));
        }
    }

    /// <inheritdoc cref="Replace(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{byte}, MDBX_put_flags)"/>
    public void Replace(MapHandle map, scoped ReadOnlySpan<char> key, scoped ReadOnlySpan<byte> value,
        MDBX_put_flags flags = default)
        => this.Replace(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), value, flags);

    // Reserving writes, which return the space for the value in the database to fill in, avoiding a copy.
    // Same as the *_reserve() methods of the C++ API, using MDBX_RESERVE.

    /// <summary>
    /// Inserts a new key with a value of the given length and returns the space of the value to fill in.
    /// Same as <c>insert_reserve()</c> of the C++ API.
    /// </summary>
    /// <remarks>
    /// The returned span points into the database. Fill it before the next update made through the transaction or
    /// any of its cursors, and before the transaction ends. Its initial contents are unspecified.
    /// Maps with multiple values per key (<see cref="ValueMode"/> other than <see cref="ValueMode.Single"/>)
    /// don't support reserving.
    /// </remarks>
    /// <exception cref="KeyExistsException">The key already exists.</exception>
    public Span<byte> InsertReserve(MapHandle map, scoped ReadOnlySpan<byte> key, int length)
    {
        Exceptions.ThrowOnError(this.PutReserve(map, key, length, MDBX_put_flags.MDBX_NOOVERWRITE, out var value));
        return value;
    }

    /// <inheritdoc cref="InsertReserve(MapHandle, ReadOnlySpan{byte}, int)"/>
    public Span<byte> InsertReserve(MapHandle map, scoped ReadOnlySpan<char> key, int length)
        => this.InsertReserve(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), length);

    /// <summary>
    /// Same as <c>InsertReserve</c>, but doesn't fail if the key already exists.
    /// Same as <c>try_insert_reserve()</c> of the C++ API.
    /// </summary>
    /// <remarks><inheritdoc cref="InsertReserve(MapHandle, ReadOnlySpan{byte}, int)" path="/remarks/node()"/></remarks>
    /// <returns>false if the key already exists, then <paramref name="value"/> is empty and nothing is written.</returns>
    public bool TryInsertReserve(MapHandle map, scoped ReadOnlySpan<byte> key, int length, out Span<byte> value)
        => TryResult(this.PutReserve(map, key, length, MDBX_put_flags.MDBX_NOOVERWRITE, out value),
            MDBX_error.MDBX_KEYEXIST, ref value);

    /// <inheritdoc cref="TryInsertReserve(MapHandle, ReadOnlySpan{byte}, int, out Span{byte})"/>
    public bool TryInsertReserve(MapHandle map, scoped ReadOnlySpan<char> key, int length, out Span<byte> value)
        => this.TryInsertReserve(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), length, out value);

    /// <summary>
    /// Inserts the key or overwrites its value with a value of the given length, and returns the space of the value
    /// to fill in. Same as <c>upsert_reserve()</c> of the C++ API.
    /// </summary>
    /// <remarks><inheritdoc cref="InsertReserve(MapHandle, ReadOnlySpan{byte}, int)" path="/remarks/node()"/></remarks>
    public Span<byte> UpsertReserve(MapHandle map, scoped ReadOnlySpan<byte> key, int length)
    {
        Exceptions.ThrowOnError(this.PutReserve(map, key, length, MDBX_put_flags.MDBX_UPSERT, out var value));
        return value;
    }

    /// <inheritdoc cref="UpsertReserve(MapHandle, ReadOnlySpan{byte}, int)"/>
    public Span<byte> UpsertReserve(MapHandle map, scoped ReadOnlySpan<char> key, int length)
        => this.UpsertReserve(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), length);

    /// <summary>
    /// Overwrites the value of an existing key with a value of the given length, and returns the space of the value
    /// to fill in. Same as <c>update_reserve()</c> of the C++ API.
    /// </summary>
    /// <remarks><inheritdoc cref="InsertReserve(MapHandle, ReadOnlySpan{byte}, int)" path="/remarks/node()"/></remarks>
    /// <exception cref="NotFoundException">The key is not found.</exception>
    public Span<byte> UpdateReserve(MapHandle map, scoped ReadOnlySpan<byte> key, int length)
    {
        Exceptions.ThrowOnError(this.PutReserve(map, key, length, MDBX_put_flags.MDBX_CURRENT, out var value));
        return value;
    }

    /// <inheritdoc cref="UpdateReserve(MapHandle, ReadOnlySpan{byte}, int)"/>
    public Span<byte> UpdateReserve(MapHandle map, scoped ReadOnlySpan<char> key, int length)
        => this.UpdateReserve(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), length);

    /// <summary>
    /// Same as <c>UpdateReserve</c>, but doesn't fail if the key is not found.
    /// Same as <c>try_update_reserve()</c> of the C++ API.
    /// </summary>
    /// <remarks><inheritdoc cref="InsertReserve(MapHandle, ReadOnlySpan{byte}, int)" path="/remarks/node()"/></remarks>
    /// <returns>false if the key is not found, then <paramref name="value"/> is empty and nothing is written.</returns>
    public bool TryUpdateReserve(MapHandle map, scoped ReadOnlySpan<byte> key, int length, out Span<byte> value)
        => TryResult(this.PutReserve(map, key, length, MDBX_put_flags.MDBX_CURRENT, out value),
            MDBX_error.MDBX_NOTFOUND, ref value);

    /// <inheritdoc cref="TryUpdateReserve(MapHandle, ReadOnlySpan{byte}, int, out Span{byte})"/>
    public bool TryUpdateReserve(MapHandle map, scoped ReadOnlySpan<char> key, int length, out Span<byte> value)
        => this.TryUpdateReserve(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), length, out value);

    private unsafe MDBX_error PutReserve(MapHandle map, scoped ReadOnlySpan<byte> key, int length, MDBX_put_flags flags,
        out Span<byte> value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        fixed (byte* keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valSpan = new MDBX_val(null, (nuint)length);

            var errorCode = Native.mdbx_put_ref(this.handle, map.Dbi, in keySpan, ref valSpan,
                flags | MDBX_put_flags.MDBX_RESERVE);

            value = errorCode == MDBX_error.MDBX_SUCCESS ? valSpan.AsWritableSpan() : default;
            return errorCode;
        }
    }

    /// <summary>Returns false for the expected "already exists" or "not found" error, and throws for the others.</summary>
    internal static bool TryResult(MDBX_error errorCode, MDBX_error falseCode, ref Span<byte> value)
    {
        if (errorCode == falseCode)
        {
            value = default;
            return false;
        }

        Exceptions.ThrowOnError(errorCode);
        return true;
    }

    /// <summary>
    /// Replaces the given value of the key with a new one, in maps with multiple values per key.
    /// Same as <c>replace()</c> of the C++ API with the old value.
    /// </summary>
    /// <exception cref="NotFoundException">The key/value pair is not found.</exception>
    public unsafe void Replace(MapHandle map, scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<byte> oldValue,
        scoped ReadOnlySpan<byte> newValue)
    {
        fixed (byte* keyPtr = key)
        fixed (byte* oldValuePtr = oldValue)
        fixed (byte* newValuePtr = newValue)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var oldValueSpan = new MDBX_val(oldValuePtr, oldValue);
            var newValueSpan = new MDBX_val(newValuePtr, newValue);

            Exceptions.ThrowOnError(Native.mdbx_replace(this.handle, map.Dbi, in keySpan, in newValueSpan,
                ref oldValueSpan, MDBX_put_flags.MDBX_CURRENT | MDBX_put_flags.MDBX_NOOVERWRITE));
        }
    }

    /// <inheritdoc cref="Replace(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{byte}, ReadOnlySpan{byte})"/>
    public void Replace(MapHandle map, scoped ReadOnlySpan<char> key, scoped ReadOnlySpan<byte> oldValue,
        scoped ReadOnlySpan<byte> newValue)
        => this.Replace(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), oldValue, newValue);

    /// <summary>
    /// Writes many values of the same length for the key in one call, in maps with
    /// <see cref="ValueMode.MultiSamelength"/> or another fixed-length multi-value mode.
    /// Same as <c>put_multiple_samelength()</c> of the C++ API.
    /// </summary>
    /// <param name="valueLength">The length of each value.</param>
    /// <param name="values">The values one after another, so its length is a multiple of <paramref name="valueLength"/>.</param>
    /// <param name="allowPartial">
    /// With <see cref="PutMode.InsertUnique"/>, whether an existing key returns 0 instead of throwing. Otherwise it
    /// throws and, same as in the C++ API, breaks the transaction.
    /// </param>
    /// <returns>
    /// The number of the values written. Unlike the C++ API, it is 0 when nothing is written because the key exists.
    /// </returns>
    /// <exception cref="KeyExistsException">
    /// The key exists with <see cref="PutMode.InsertUnique"/>, and <paramref name="allowPartial"/> is false.
    /// </exception>
    public unsafe nuint PutMultipleSamelength(MapHandle map, scoped ReadOnlySpan<byte> key, int valueLength,
        scoped ReadOnlySpan<byte> values, PutMode mode, bool allowPartial = false)
    {
        var count = MultipleCount(valueLength, values);

        fixed (byte* keyPtr = key)
        fixed (byte* valuesPtr = values)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var args = stackalloc MDBX_val[2];
            args[0] = new MDBX_val(valuesPtr, (nuint)valueLength);
            args[1] = new MDBX_val(null, count);

            var errorCode = Native.mdbx_put_multiple(this.handle, map.Dbi, in keySpan, args,
                (MDBX_put_flags)mode | MDBX_put_flags.MDBX_MULTIPLE);

            this.CompleteMultiple(errorCode, allowPartial);
            return errorCode == MDBX_error.MDBX_KEYEXIST ? 0 : args[1].iov_len;
        }
    }

    /// <summary>
    /// Writes many values of the same type for the key in one call, in maps with
    /// <see cref="ValueMode.MultiSamelength"/> or another fixed-length multi-value mode.
    /// Same as <c>put_multiple_samelength()</c> of the C++ API.
    /// </summary>
    /// <param name="allowPartial">
    /// With <see cref="PutMode.InsertUnique"/>, whether an existing key returns 0 instead of throwing. Otherwise it
    /// throws and, same as in the C++ API, breaks the transaction.
    /// </param>
    /// <returns>
    /// The number of the values written. Unlike the C++ API, it is 0 when nothing is written because the key exists.
    /// </returns>
    /// <exception cref="KeyExistsException">
    /// The key exists with <see cref="PutMode.InsertUnique"/>, and <paramref name="allowPartial"/> is false.
    /// </exception>
    public unsafe nuint PutMultipleSamelength<T>(MapHandle map, scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<T> values,
        PutMode mode, bool allowPartial = false)
        where T : unmanaged
        => this.PutMultipleSamelength(map, key, sizeof(T), MemoryMarshal.AsBytes(values), mode, allowPartial);

    /// <inheritdoc cref="PutMultipleSamelength{T}(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{T}, PutMode, bool)"/>
    public nuint PutMultipleSamelength<T>(MapHandle map, scoped ReadOnlySpan<char> key, scoped ReadOnlySpan<T> values,
        PutMode mode, bool allowPartial = false)
        where T : unmanaged
        => this.PutMultipleSamelength(map, EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), values, mode, allowPartial);

    /// <summary>Returns the number of the values for <c>MDBX_MULTIPLE</c>, checking the arguments.</summary>
    internal static nuint MultipleCount(int valueLength, scoped ReadOnlySpan<byte> values)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(valueLength);

        if (values.Length % valueLength != 0)
        {
            throw new ArgumentException("The length of the values must be a multiple of the value length.", nameof(values));
        }

        return (nuint)(values.Length / valueLength);
    }

    /// <summary>
    /// Completes a write of many values. Same as the C++ API, breaks the transaction on an existing key, unless
    /// <paramref name="allowPartial"/>.
    /// </summary>
    internal void CompleteMultiple(MDBX_error errorCode, bool allowPartial)
    {
        if (errorCode == MDBX_error.MDBX_SUCCESS || (errorCode == MDBX_error.MDBX_KEYEXIST && allowPartial))
        {
            return;
        }

        if (errorCode == MDBX_error.MDBX_KEYEXIST)
        {
            Native.mdbx_txn_break(this.handle);
        }

        Exceptions.ThrowOnError(errorCode);
    }

    // Overloads for integer keys of maps with KeyMode.Ordinal, which are stored in the native byte order.

    /// <inheritdoc cref="Get(MapHandle, ReadOnlySpan{byte})"/>
    public ReadOnlySpan<byte> Get(MapHandle map, uint key) => this.Get(map, IntegerKey.AsBytes(in key));

    /// <inheritdoc cref="Get(MapHandle, ReadOnlySpan{byte})"/>
    public ReadOnlySpan<byte> Get(MapHandle map, ulong key) => this.Get(map, IntegerKey.AsBytes(in key));

    /// <inheritdoc cref="TryGet(MapHandle, ReadOnlySpan{byte}, out ReadOnlySpan{byte})"/>
    public bool TryGet(MapHandle map, uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(map, IntegerKey.AsBytes(in key), out value);

    /// <inheritdoc cref="TryGet(MapHandle, ReadOnlySpan{byte}, out ReadOnlySpan{byte})"/>
    public bool TryGet(MapHandle map, ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(map, IntegerKey.AsBytes(in key), out value);

    /// <inheritdoc cref="Put(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{byte}, MDBX_put_flags)"/>
    public void Put(MapHandle map, uint key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(map, IntegerKey.AsBytes(in key), value, flags);

    /// <inheritdoc cref="Put(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{byte}, MDBX_put_flags)"/>
    public void Put(MapHandle map, ulong key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(map, IntegerKey.AsBytes(in key), value, flags);

    public void Insert(MapHandle map, uint key, scoped ReadOnlySpan<byte> value)
        => this.Insert(map, IntegerKey.AsBytes(in key), value);

    public void Insert(MapHandle map, ulong key, scoped ReadOnlySpan<byte> value)
        => this.Insert(map, IntegerKey.AsBytes(in key), value);

    public void Upsert(MapHandle map, uint key, ReadOnlySpan<byte> value) => this.Put(map, key, value);

    public void Upsert(MapHandle map, ulong key, ReadOnlySpan<byte> value) => this.Put(map, key, value);

    public bool Erase(MapHandle map, uint key) => this.Erase(map, IntegerKey.AsBytes(in key));

    public bool Erase(MapHandle map, ulong key) => this.Erase(map, IntegerKey.AsBytes(in key));

    public bool Erase(MapHandle map, uint key, ReadOnlySpan<byte> value)
        => this.Erase(map, IntegerKey.AsBytes(in key), value);

    public bool Erase(MapHandle map, ulong key, ReadOnlySpan<byte> value)
        => this.Erase(map, IntegerKey.AsBytes(in key), value);

    /// <inheritdoc cref="Replace(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{byte}, MDBX_put_flags)"/>
    public void Replace(MapHandle map, uint key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Replace(map, IntegerKey.AsBytes(in key), value, flags);

    /// <inheritdoc cref="Replace(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{byte}, MDBX_put_flags)"/>
    public void Replace(MapHandle map, ulong key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Replace(map, IntegerKey.AsBytes(in key), value, flags);

    /// <inheritdoc cref="InsertReserve(MapHandle, ReadOnlySpan{byte}, int)"/>
    public Span<byte> InsertReserve(MapHandle map, uint key, int length)
        => this.InsertReserve(map, IntegerKey.AsBytes(in key), length);

    /// <inheritdoc cref="InsertReserve(MapHandle, ReadOnlySpan{byte}, int)"/>
    public Span<byte> InsertReserve(MapHandle map, ulong key, int length)
        => this.InsertReserve(map, IntegerKey.AsBytes(in key), length);

    /// <inheritdoc cref="TryInsertReserve(MapHandle, ReadOnlySpan{byte}, int, out Span{byte})"/>
    public bool TryInsertReserve(MapHandle map, uint key, int length, out Span<byte> value)
        => this.TryInsertReserve(map, IntegerKey.AsBytes(in key), length, out value);

    /// <inheritdoc cref="TryInsertReserve(MapHandle, ReadOnlySpan{byte}, int, out Span{byte})"/>
    public bool TryInsertReserve(MapHandle map, ulong key, int length, out Span<byte> value)
        => this.TryInsertReserve(map, IntegerKey.AsBytes(in key), length, out value);

    /// <inheritdoc cref="UpsertReserve(MapHandle, ReadOnlySpan{byte}, int)"/>
    public Span<byte> UpsertReserve(MapHandle map, uint key, int length)
        => this.UpsertReserve(map, IntegerKey.AsBytes(in key), length);

    /// <inheritdoc cref="UpsertReserve(MapHandle, ReadOnlySpan{byte}, int)"/>
    public Span<byte> UpsertReserve(MapHandle map, ulong key, int length)
        => this.UpsertReserve(map, IntegerKey.AsBytes(in key), length);

    /// <inheritdoc cref="UpdateReserve(MapHandle, ReadOnlySpan{byte}, int)"/>
    public Span<byte> UpdateReserve(MapHandle map, uint key, int length)
        => this.UpdateReserve(map, IntegerKey.AsBytes(in key), length);

    /// <inheritdoc cref="UpdateReserve(MapHandle, ReadOnlySpan{byte}, int)"/>
    public Span<byte> UpdateReserve(MapHandle map, ulong key, int length)
        => this.UpdateReserve(map, IntegerKey.AsBytes(in key), length);

    /// <inheritdoc cref="TryUpdateReserve(MapHandle, ReadOnlySpan{byte}, int, out Span{byte})"/>
    public bool TryUpdateReserve(MapHandle map, uint key, int length, out Span<byte> value)
        => this.TryUpdateReserve(map, IntegerKey.AsBytes(in key), length, out value);

    /// <inheritdoc cref="TryUpdateReserve(MapHandle, ReadOnlySpan{byte}, int, out Span{byte})"/>
    public bool TryUpdateReserve(MapHandle map, ulong key, int length, out Span<byte> value)
        => this.TryUpdateReserve(map, IntegerKey.AsBytes(in key), length, out value);

    /// <inheritdoc cref="Get(MapHandle, ReadOnlySpan{byte}, out nuint)"/>
    public ReadOnlySpan<byte> Get(MapHandle map, uint key, out nuint valuesCount)
        => this.Get(map, IntegerKey.AsBytes(in key), out valuesCount);

    /// <inheritdoc cref="Get(MapHandle, ReadOnlySpan{byte}, out nuint)"/>
    public ReadOnlySpan<byte> Get(MapHandle map, ulong key, out nuint valuesCount)
        => this.Get(map, IntegerKey.AsBytes(in key), out valuesCount);

    /// <inheritdoc cref="TryGet(MapHandle, ReadOnlySpan{byte}, out ReadOnlySpan{byte}, out nuint)"/>
    public bool TryGet(MapHandle map, uint key, out ReadOnlySpan<byte> value, out nuint valuesCount)
        => this.TryGet(map, IntegerKey.AsBytes(in key), out value, out valuesCount);

    /// <inheritdoc cref="TryGet(MapHandle, ReadOnlySpan{byte}, out ReadOnlySpan{byte}, out nuint)"/>
    public bool TryGet(MapHandle map, ulong key, out ReadOnlySpan<byte> value, out nuint valuesCount)
        => this.TryGet(map, IntegerKey.AsBytes(in key), out value, out valuesCount);

    /// <inheritdoc cref="Append(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{byte}, bool)"/>
    public void Append(MapHandle map, uint key, ReadOnlySpan<byte> value, bool multivalueOrderPreserved = true)
        => this.Append(map, IntegerKey.AsBytes(in key), value, multivalueOrderPreserved);

    /// <inheritdoc cref="Append(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{byte}, bool)"/>
    public void Append(MapHandle map, ulong key, ReadOnlySpan<byte> value, bool multivalueOrderPreserved = true)
        => this.Append(map, IntegerKey.AsBytes(in key), value, multivalueOrderPreserved);

    /// <inheritdoc cref="Replace(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{byte}, ReadOnlySpan{byte})"/>
    public void Replace(MapHandle map, uint key, scoped ReadOnlySpan<byte> oldValue, scoped ReadOnlySpan<byte> newValue)
        => this.Replace(map, IntegerKey.AsBytes(in key), oldValue, newValue);

    /// <inheritdoc cref="Replace(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{byte}, ReadOnlySpan{byte})"/>
    public void Replace(MapHandle map, ulong key, scoped ReadOnlySpan<byte> oldValue, scoped ReadOnlySpan<byte> newValue)
        => this.Replace(map, IntegerKey.AsBytes(in key), oldValue, newValue);

    /// <inheritdoc cref="PutMultipleSamelength{T}(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{T}, PutMode, bool)"/>
    public nuint PutMultipleSamelength<T>(MapHandle map, uint key, scoped ReadOnlySpan<T> values, PutMode mode,
        bool allowPartial = false)
        where T : unmanaged
        => this.PutMultipleSamelength(map, IntegerKey.AsBytes(in key), values, mode, allowPartial);

    /// <inheritdoc cref="PutMultipleSamelength{T}(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{T}, PutMode, bool)"/>
    public nuint PutMultipleSamelength<T>(MapHandle map, ulong key, scoped ReadOnlySpan<T> values, PutMode mode,
        bool allowPartial = false)
        where T : unmanaged
        => this.PutMultipleSamelength(map, IntegerKey.AsBytes(in key), values, mode, allowPartial);

    /// <summary>Commits the transaction.</summary>
    public void Commit()
    {
        this.CompleteCommit(Native.mdbx_txn_commit_ex(this.handle, 0));
    }

    /// <summary>Commits the transaction, collecting latencies of the commit stages.</summary>
    public void Commit(out MDBX_commit_latency latency)
    {
        this.CompleteCommit(Native.mdbx_txn_commit_ex(this.handle, out latency));
    }

    /// <summary>Commits the transaction and returns latencies of the commit stages.</summary>
    public MDBX_commit_latency CommitGetLatency()
    {
        this.Commit(out var latency);

        return latency;
    }

    /// <summary>
    /// Discards the changes and ends the transaction. Unlike <see cref="Dispose"/>, reports the errors.
    /// </summary>
    public void Abort()
        => this.CompleteCommit(Native.mdbx_txn_abort(this.LiveHandle()));

    /// <summary>
    /// Discards the changes and ends the transaction, collecting latencies of the stages.
    /// Same as <c>abort()</c> of the C++ API with latency.
    /// </summary>
    public void Abort(out MDBX_commit_latency latency)
        => this.CompleteCommit(Native.mdbx_txn_abort_ex(this.LiveHandle(), out latency));

    /// <summary>
    /// Discards the changes, ends the transaction and returns latencies of the stages.
    /// Same as <c>abort_get_latency()</c> of the C++ API.
    /// </summary>
    public MDBX_commit_latency AbortGetLatency()
    {
        this.Abort(out var latency);

        return latency;
    }

    // Reusing the handle of a read-only transaction, which saves allocations for frequent short reads.

    /// <summary>
    /// Releases the snapshot of a read-only transaction, keeping its handle for <see cref="RenewReading"/>.
    /// Same as <c>reset_reading()</c> of the C++ API.
    /// </summary>
    /// <remarks>
    /// The transaction can't be used until renewed. Discard the spans read from it and its cursors before resetting.
    /// </remarks>
    public void ResetReading()
    {
        Exceptions.ThrowOnError(Native.mdbx_txn_reset(this.handle));
    }

    /// <summary>
    /// Starts a reset read-only transaction again, on the latest snapshot. Same as <c>renew_reading()</c> of the C++ API.
    /// </summary>
    /// <remarks>Cursors of the transaction must be renewed with <see cref="Cursor.Renew"/>.</remarks>
    public void RenewReading()
    {
        Exceptions.ThrowOnError(Native.mdbx_txn_renew(this.handle));
    }

    // Committing without ending, i.e. continuing with a new transaction without releasing the locks,
    // so no other writer can change the data in between.

    /// <summary>
    /// Commits the changes and continues the write transaction, without releasing the write lock.
    /// Same as <c>checkpoint()</c> of the C++ API.
    /// </summary>
    /// <param name="weakeningDurability">
    /// <see cref="MDBX_txn_flags.MDBX_TXN_NOMETASYNC"/> or <see cref="MDBX_txn_flags.MDBX_TXN_NOSYNC"/> to weaken the
    /// durability of this commit. Nested transactions support only the default.
    /// </param>
    /// <returns>
    /// false if there was nothing to commit. Note that the C++ API returns the opposite, true for no changes.
    /// </returns>
    public bool Checkpoint(MDBX_txn_flags weakeningDurability = MDBX_txn_flags.MDBX_TXN_NOWEAKING)
        => this.CompleteCheckpoint(Native.mdbx_txn_checkpoint(this.handle, weakeningDurability, 0));

    /// <inheritdoc cref="Checkpoint(MDBX_txn_flags)"/>
    /// <param name="latency">The latencies of the commit stages.</param>
    /// <param name="weakeningDurability">
    /// <see cref="MDBX_txn_flags.MDBX_TXN_NOMETASYNC"/> or <see cref="MDBX_txn_flags.MDBX_TXN_NOSYNC"/> to weaken the
    /// durability of this commit. Nested transactions support only the default.
    /// </param>
    public bool Checkpoint(out MDBX_commit_latency latency, MDBX_txn_flags weakeningDurability = MDBX_txn_flags.MDBX_TXN_NOWEAKING)
        => this.CompleteCheckpoint(Native.mdbx_txn_checkpoint(this.handle, weakeningDurability, out latency));

    /// <summary>
    /// Commits the changes, continues the write transaction, and returns latencies of the commit stages.
    /// Same as <c>checkpoint_get_latency()</c> of the C++ API.
    /// </summary>
    /// <returns><c>Committed</c> is false if there was nothing to commit.</returns>
    public (bool Committed, MDBX_commit_latency Latency) CheckpointGetLatency()
    {
        var committed = this.Checkpoint(out var latency);

        return (committed, latency);
    }

    private bool CompleteCheckpoint(MDBX_error result)
    {
        if (result == MDBX_error.MDBX_RESULT_TRUE)
        {
            return false;
        }

        // Same as the C++ API, a failure ends the transaction, except the errors which don't change its state.
        if (result != MDBX_error.MDBX_SUCCESS && result != MDBX_error.MDBX_THREAD_MISMATCH && !IsInvalidArgument(result))
        {
            this.handle.SetHandleAsInvalid();
        }

        Exceptions.ThrowOnError(result);
        return true;
    }

    /// <summary>
    /// Commits the changes and turns this write transaction into a read-only one on the committed data, before
    /// releasing the write lock, so no other writer can change the data in between.
    /// Same as <c>commit_embark_read()</c> of the C++ API.
    /// </summary>
    /// <remarks>
    /// The cursors of the write transaction can't be used afterwards. If the commit fails, the transaction is ended.
    /// </remarks>
    public void CommitEmbarkRead()
    {
        var txn = this.LiveHandle();
        var result = Native.mdbx_txn_commit_embark_read(ref txn, 0);
        this.CompleteEmbarkRead(result, txn);
    }

    /// <inheritdoc cref="CommitEmbarkRead()"/>
    /// <param name="latency">The latencies of the commit stages.</param>
    public void CommitEmbarkRead(out MDBX_commit_latency latency)
    {
        var txn = this.LiveHandle();
        var result = Native.mdbx_txn_commit_embark_read(ref txn, out latency);
        this.CompleteEmbarkRead(result, txn);
    }

    /// <summary>
    /// Commits the changes, turns this transaction into a read-only one, and returns latencies of the commit stages.
    /// Same as <c>commit_embark_read_get_latency()</c> of the C++ API.
    /// </summary>
    public MDBX_commit_latency CommitEmbarkReadGetLatency()
    {
        this.CommitEmbarkRead(out var latency);

        return latency;
    }

    private void CompleteEmbarkRead(MDBX_error result, nint txn)
    {
        // libmdbx returns the new read-only transaction, or null if the write one was ended by a failure.
        // A call from a wrong thread doesn't change anything.
        if (result != MDBX_error.MDBX_THREAD_MISMATCH)
        {
            this.handle.Rebind(txn);
            this.isReadOnly = txn != 0;
        }

        Exceptions.ThrowOnError(result);
    }

    /// <summary>
    /// Turns this read-only transaction into a write one, to change the data it has read, if no other write
    /// transaction has been committed since it started. Same as <c>amend()</c> of the C++ API.
    /// </summary>
    /// <remarks>The cursors of the read-only transaction can't be used afterwards.</remarks>
    /// <param name="dontWait">Whether to fail instead of waiting for a write transaction of another thread.</param>
    /// <returns>false if newer data has been committed, then this transaction stays read-only and unchanged.</returns>
    /// <exception cref="SomethingBusyException">Another write transaction is active and <paramref name="dontWait"/> is set.</exception>
    /// <exception cref="TransactionOverlappingException">This thread already has a write transaction.</exception>
    public bool Amend(bool dontWait = false)
    {
        var readTxn = this.LiveHandle();
        var writeTxn = readTxn;
        var flags = dontWait ? MDBX_txn_flags.MDBX_TXN_TRY : MDBX_txn_flags.MDBX_TXN_READWRITE;

        var result = Native.mdbx_txn_amend(readTxn, ref writeTxn, flags, Native.mdbx_txn_get_userctx(this.handle));

        if (result == MDBX_error.MDBX_RESULT_TRUE)
        {
            return false;
        }

        Exceptions.ThrowOnError(result);

        // The read-only transaction is freed, and the write one replaces it.
        this.handle.Rebind(writeTxn);
        this.isReadOnly = false;
        return true;
    }

    private nint LiveHandle()
    {
        if (this.handle.IsClosed || this.handle.IsInvalid)
        {
            throw new ObjectDisposedException(nameof(Txn));
        }

        return this.handle.DangerousGetHandle();
    }

    private static bool IsInvalidArgument(MDBX_error error) => error == (MDBX_error)(OperatingSystem.IsWindows() ? 87 : 22);

    private void CompleteCommit(MDBX_error result)
    {
        // Even a failed commit terminates the transaction and frees its handle, so it must not be aborted afterwards.
        // The exception is a call from a wrong thread, which leaves the transaction alive.
        if (result != MDBX_error.MDBX_THREAD_MISMATCH)
        {
            this.handle.SetHandleAsInvalid();
        }

        Exceptions.ThrowOnError(result);
    }

    /// <summary>Aborts the transaction, unless it is already committed or aborted.</summary>
    public void Dispose()
    {
        this.handle.Dispose();
    }

    private static bool EraseResult(MDBX_error errorCode)
    {
        if (errorCode == MDBX_error.MDBX_NOTFOUND)
        {
            return false;
        }

        Exceptions.ThrowOnError(errorCode);
        return true;
    }

    // Into the stack buffer the caller passes, or a new array for a key longer than it.
    private static ReadOnlySpan<byte> EncodeKey(scoped ReadOnlySpan<char> key, Span<byte> buffer)
        => Utf8Keys.Encode(key, buffer);

    /// <summary>Returns information about the transaction.</summary>
    /// <param name="scanReadersTable">
    /// Whether to scan the read lock table to provide complete information. Such scan is relatively expensive.
    /// See the description of <see cref="MDBX_txn_info"/> fields.
    /// </param>
    public MDBX_txn_info GetInfo(bool scanReadersTable = false)
    {
        Exceptions.ThrowOnError(Native.mdbx_txn_info(this.handle, out var info, scanReadersTable));

        return info;
    }

    public void EnumerateTables(Native.MDBX_table_enum_func callback, nint context)
    {
        Exceptions.ThrowOnError(Native.mdbx_enumerate_tables(this.handle, callback, context));
    }
}
