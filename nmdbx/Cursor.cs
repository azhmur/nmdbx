using System.Runtime.InteropServices;
using System.Text;

namespace nmdbx;

/// <summary>A cursor, same as <c>mdbx::cursor_managed</c> of the C++ API.</summary>
/// <remarks>
/// Database-backed keys and values returned as <see cref="ReadOnlySpan{T}"/> are borrowed. Use them before the next
/// update made through the transaction or any of its cursors and before the transaction ends.
/// Discard borrowed spans before <see cref="Txn.ParkReading"/> or before the transaction is used as the target of
/// <see cref="Txn.CloneTo"/>. Read fresh keys and values once the transaction resumes or restarts.
/// To keep a key or value longer, copy it with <c>ToArray()</c>.
/// </remarks>
/// <summary>
/// Checks an item during a scan by <see cref="Cursor.ScanUntil"/>, same as the predicate of <c>scan_until()</c> of the
/// C++ API. The spans are valid only during the call.
/// </summary>
/// <returns>true to stop the scan at this item.</returns>
public delegate bool ScanPredicate(ReadOnlySpan<byte> key, ReadOnlySpan<byte> value);

public sealed class Cursor : IDisposable
{
    private readonly CursorSafeHandle handle;

    public Cursor(Txn txn, MapHandle map)
        : this(txn.Handle, map)
    {
    }

    public Cursor(TxnSafeHandle txn, MapHandle map)
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_open(txn, map.Dbi, out this.handle));
    }

    /// <summary>
    /// Creates a cursor which isn't bound to a transaction, to be bound later with <see cref="Bind"/>.
    /// Same as <c>cursor_managed</c> of the C++ API created without a transaction.
    /// </summary>
    /// <param name="context">The application context associated with the cursor.</param>
    public Cursor(nint context = 0)
    {
        this.handle = Native.mdbx_cursor_create(context);

        if (this.handle.IsInvalid)
        {
            throw new OutOfMemoryException("libmdbx failed to create a cursor.");
        }
    }

    public CursorSafeHandle Handle => this.handle;

    /// <summary>The map the cursor is bound to.</summary>
    public MapHandle Map => new(Native.mdbx_cursor_dbi(this.handle));

    // Copying, binding and unbinding.

    /// <summary>
    /// Creates a new cursor bound to the same transaction and map, at the same position.
    /// Same as <c>clone()</c> of the C++ API.
    /// </summary>
    /// <param name="context">The application context associated with the new cursor.</param>
    public Cursor Clone(nint context = 0)
    {
        var clone = new Cursor(context);

        try
        {
            clone.Assign(this);
            return clone;
        }
        catch
        {
            clone.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Binds this cursor to the transaction and map of the other one, at the same position.
    /// Same as <c>assign()</c> of the C++ API.
    /// </summary>
    public Cursor Assign(Cursor source)
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_copy(source.handle, this.handle));

        return this;
    }

    /// <summary>
    /// Binds the cursor to a transaction and a map, which may differ from the ones it was used with.
    /// Same as <c>bind()</c> of the C++ API.
    /// </summary>
    /// <param name="txn">A transaction from the environment in which the cursor is used.</param>
    /// <param name="map">A map handle from the same environment.</param>
    public void Bind(Txn txn, MapHandle map)
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_bind(txn.Handle, this.handle, map.Dbi));
    }

    /// <summary>
    /// Unbinds the cursor from its transaction, keeping the map, so it may be renewed or bound later.
    /// Same as <c>unbind()</c> of the C++ API.
    /// </summary>
    public void Unbind()
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_unbind(this.handle));
    }

    // Comparing positions of cursors of the same transaction and map.

    /// <summary>
    /// Compares the positions of the cursors, which must be from the same transaction and map.
    /// Same as <c>compare_position()</c> of the C++ API.
    /// </summary>
    /// <param name="other">The other cursor.</param>
    /// <param name="ignoreMultival">Whether to compare only the keys in maps with multiple values per key.</param>
    /// <returns>A negative number if this cursor is before the other one, 0 if at the same position, and a positive
    /// number otherwise.</returns>
    /// <exception cref="InvalidOperationException">The cursors can't be compared.</exception>
    public int ComparePosition(Cursor other, bool ignoreMultival = false)
    {
        var diff = Native.mdbx_cursor_compare(this.handle, other.handle, ignoreMultival);

        // Same as the C++ API, a result out of the range of int16 means the cursors are incomparable.
        return diff == (short)diff
            ? diff
            : throw new InvalidOperationException("The cursors are incomparable, e.g. of different maps or not positioned.");
    }

    /// <summary>Same as <c>is_before_than()</c> of the C++ API.</summary>
    public bool IsBefore(Cursor other, bool ignoreMultival = false) => this.ComparePosition(other, ignoreMultival) < 0;

    /// <summary>Same as <c>is_same_or_before_than()</c> of the C++ API.</summary>
    public bool IsSameOrBefore(Cursor other, bool ignoreMultival = false) => this.ComparePosition(other, ignoreMultival) <= 0;

    /// <summary>Same as <c>is_same_position()</c> of the C++ API.</summary>
    public bool IsSamePosition(Cursor other, bool ignoreMultival = false) => this.ComparePosition(other, ignoreMultival) == 0;

    /// <summary>Same as <c>is_after_than()</c> of the C++ API.</summary>
    public bool IsAfter(Cursor other, bool ignoreMultival = false) => this.ComparePosition(other, ignoreMultival) > 0;

    /// <summary>Same as <c>is_same_or_after_than()</c> of the C++ API.</summary>
    public bool IsSameOrAfter(Cursor other, bool ignoreMultival = false) => this.ComparePosition(other, ignoreMultival) >= 0;

    // Distance, scrolling and distribution by positions in the B-tree. The deepness limits the level of the B-tree:
    // 0 is the root, so lower values give rough results quickly, while the default is enough for exact ones.

    /// <summary>The default deepness, enough for any B-tree height, same as in the C++ API.</summary>
    public const uint DefaultDeepness = 42;

    /// <summary>
    /// Returns the number of items between the positions of the cursors. Same as <c>distance_between()</c> of the
    /// C++ API.
    /// </summary>
    /// <param name="from">The beginning, or <c>null</c> for the first item.</param>
    /// <param name="to">The end, or <c>null</c> for the end of the map.</param>
    /// <param name="deepness">The level of the B-tree up to which the distance is counted.</param>
    /// <exception cref="ArgumentException">Both cursors are <c>null</c>.</exception>
    public static long DistanceBetween(Cursor? from, Cursor? to, uint deepness = DefaultDeepness)
    {
        if (from is null && to is null)
        {
            throw new ArgumentException("Either cursor must be given.");
        }

        using var fromRef = new HandleRef(from);
        using var toRef = new HandleRef(to);

        Exceptions.ThrowOnError(Native.mdbx_cursor_distance(fromRef.Pointer, toRef.Pointer, out var distance, deepness));

        return distance;
    }

    /// <summary>Same as <c>distance_from()</c> of the C++ API.</summary>
    public long DistanceFrom(Cursor from, uint deepness = DefaultDeepness) => DistanceBetween(from, this, deepness);

    /// <summary>Same as <c>distance_to()</c> of the C++ API.</summary>
    public long DistanceTo(Cursor to, uint deepness = DefaultDeepness) => DistanceBetween(this, to, deepness);

    /// <summary>Same as <c>distance_from_first()</c> of the C++ API.</summary>
    public long DistanceFromFirst(uint deepness = DefaultDeepness) => DistanceBetween(null, this, deepness);

    /// <summary>Same as <c>distance_to_end()</c> of the C++ API.</summary>
    public long DistanceToEnd(uint deepness = DefaultDeepness) => DistanceBetween(this, null, deepness);

    /// <summary>
    /// Moves the cursor by the number of items, forward if positive. Same as <c>scroll()</c> of the C++ API with
    /// <c>throw_notfound = false</c>.
    /// </summary>
    /// <param name="amount">The number of items to move by, negative to move backward.</param>
    /// <param name="deepness">The level of the B-tree at which the steps are made.</param>
    /// <returns>false if the end of the data was reached first.</returns>
    public bool Scroll(long amount, uint deepness = DefaultDeepness)
    {
        var errorCode = Native.mdbx_cursor_scroll(this.handle, (nint)amount, deepness);

        if (errorCode == MDBX_error.MDBX_NOTFOUND)
        {
            return false;
        }

        Exceptions.ThrowOnError(errorCode);
        return true;
    }

    /// <summary>
    /// Places the cursors evenly over the range, e.g. to scan it by several threads. Same as <c>distribute()</c> of
    /// the C++ API.
    /// </summary>
    /// <remarks>
    /// Each cursor is placed at the end of one of the equal parts of the range, so the last one is at the end of the
    /// range, and each part starts after the previous cursor (or at <paramref name="from"/>). The cursors may be of
    /// different read-only transactions which use the same snapshot.
    /// </remarks>
    /// <param name="from">The beginning, or <c>null</c> for the first item.</param>
    /// <param name="to">The end, or <c>null</c> for the end of the map.</param>
    /// <param name="cursors">The cursors to place.</param>
    /// <param name="deepness">The level of the B-tree at which the cursors are placed.</param>
    /// <returns>
    /// false if the range has fewer positions than the cursors, then the rest of them are left unpositioned
    /// (<see cref="Eof"/>). Note that the C++ API returns the opposite, true in this case.
    /// </returns>
    public static unsafe bool Distribute(Cursor? from, Cursor? to, IReadOnlyList<Cursor> cursors,
        uint deepness = DefaultDeepness)
    {
        if (from is null && to is null)
        {
            throw new ArgumentException("Either bound must be given.");
        }

        if (cursors.Count == 0)
        {
            throw new ArgumentException("No cursors to distribute.", nameof(cursors));
        }

        using var fromRef = new HandleRef(from);
        using var toRef = new HandleRef(to);
        var refs = new HandleRef[cursors.Count];
        var handles = new nint[cursors.Count];

        try
        {
            for (var i = 0; i < cursors.Count; i++)
            {
                refs[i] = new HandleRef(cursors[i]);
                handles[i] = refs[i].Pointer;
            }

            fixed (nint* array = handles)
            {
                var errorCode = Native.mdbx_cursor_distribute(fromRef.Pointer, toRef.Pointer, array, handles.Length,
                    deepness);

                return BooleanResult(errorCode) == false;
            }
        }
        finally
        {
            foreach (var reference in refs)
            {
                reference.Dispose();
            }
        }
    }

    /// <summary>Keeps a cursor handle alive while its raw pointer is used, which is null for no cursor.</summary>
    private struct HandleRef : IDisposable
    {
        private readonly CursorSafeHandle? handle;
        private bool added;

        public HandleRef(Cursor? cursor)
        {
            this.handle = cursor?.handle;
            this.handle?.DangerousAddRef(ref this.added);
            this.Pointer = this.handle?.DangerousGetHandle() ?? 0;
        }

        public nint Pointer { get; }

        public void Dispose()
        {
            if (this.added)
            {
                this.handle!.DangerousRelease();
                this.added = false;
            }
        }
    }

    // Scanning with a predicate, which saves the overhead of moving the cursor item by item from .NET.

    /// <summary>
    /// Moves the cursor by <paramref name="start"/>, then by <paramref name="turn"/> until the predicate returns true
    /// for an item. Same as <c>scan_until()</c> of the C++ API.
    /// </summary>
    /// <param name="predicate">Called for each item, with the spans valid only during the call.</param>
    /// <param name="start">The first move, e.g. <see cref="MoveOperation.First"/> or <see cref="MoveOperation.GetCurrent"/>.</param>
    /// <param name="turn">The next moves, e.g. <see cref="MoveOperation.Next"/>.</param>
    /// <returns>true if the predicate matched an item, then the cursor is positioned at it.</returns>
    public bool ScanUntil(ScanPredicate predicate, MoveOperation start = MoveOperation.First,
        MoveOperation turn = MoveOperation.Next)
    {
        using var scan = new ScanScope(predicate);

        return scan.Complete(Native.mdbx_cursor_scan(this.handle, ProbePointer(), scan.Context, (MDBX_cursor_op)start,
            (MDBX_cursor_op)turn, 0));
    }

    /// <summary>
    /// Scans all the items, forward or backward, until the predicate returns true. Same as <c>fullscan()</c> of the
    /// C++ API.
    /// </summary>
    /// <inheritdoc cref="ScanUntil" path="/param[@name='predicate']"/>
    /// <inheritdoc cref="ScanUntil" path="/returns"/>
    public bool FullScan(ScanPredicate predicate, bool backward = false)
        => backward
            ? this.ScanUntil(predicate, MoveOperation.Last, MoveOperation.Previous)
            : this.ScanUntil(predicate, MoveOperation.First, MoveOperation.Next);

    /// <summary>
    /// Moves the cursor to the key by <paramref name="start"/>, then by <paramref name="turn"/> until the predicate
    /// returns true for an item. Same as <c>scan_until_from()</c> of the C++ API with a key.
    /// </summary>
    /// <inheritdoc cref="ScanUntil" path="/param[@name='predicate']"/>
    /// <param name="fromKey">The key to start from.</param>
    /// <param name="start">How to move to the key, e.g. <see cref="MoveOperation.KeyGreaterOrEqual"/>.</param>
    /// <param name="turn">The next moves, e.g. <see cref="MoveOperation.Next"/>.</param>
    /// <inheritdoc cref="ScanUntil" path="/returns"/>
    public unsafe bool ScanUntilFrom(ScanPredicate predicate, ReadOnlySpan<byte> fromKey,
        MoveOperation start = MoveOperation.KeyGreaterOrEqual, MoveOperation turn = MoveOperation.Next)
    {
        fixed (byte* keyPtr = fromKey)
        {
            var key = new MDBX_val(keyPtr, fromKey);
            using var scan = new ScanScope(predicate);

            return scan.Complete(Native.mdbx_cursor_scan_from(this.handle, ProbePointer(), scan.Context,
                (MDBX_cursor_op)start, &key, null, (MDBX_cursor_op)turn, 0));
        }
    }

    /// <summary>
    /// Moves the cursor to the key/value pair by <paramref name="start"/>, then by <paramref name="turn"/> until the
    /// predicate returns true for an item. Same as <c>scan_until_from()</c> of the C++ API with a pair.
    /// </summary>
    /// <inheritdoc cref="ScanUntil" path="/param[@name='predicate']"/>
    /// <param name="fromKey">The key to start from.</param>
    /// <param name="fromValue">The value to start from.</param>
    /// <param name="start">How to move to the pair, e.g. <see cref="MoveOperation.PairGreaterOrEqual"/>.</param>
    /// <param name="turn">The next moves, e.g. <see cref="MoveOperation.Next"/>.</param>
    /// <inheritdoc cref="ScanUntil" path="/returns"/>
    public unsafe bool ScanUntilFrom(ScanPredicate predicate, ReadOnlySpan<byte> fromKey, ReadOnlySpan<byte> fromValue,
        MoveOperation start = MoveOperation.PairGreaterOrEqual, MoveOperation turn = MoveOperation.Next)
    {
        fixed (byte* keyPtr = fromKey)
        fixed (byte* valuePtr = fromValue)
        {
            var key = new MDBX_val(keyPtr, fromKey);
            var value = new MDBX_val(valuePtr, fromValue);
            using var scan = new ScanScope(predicate);

            return scan.Complete(Native.mdbx_cursor_scan_from(this.handle, ProbePointer(), scan.Context,
                (MDBX_cursor_op)start, &key, &value, (MDBX_cursor_op)turn, 0));
        }
    }

    /// <summary>The state of a scan, passed to the native callback as its context.</summary>
    private sealed class ScanState(ScanPredicate predicate)
    {
        public ScanPredicate Predicate { get; } = predicate;

        public Exception? Error { get; set; }
    }

    /// <summary>Passes the predicate to the native callback for the duration of a scan.</summary>
    private readonly struct ScanScope : IDisposable
    {
        private readonly ScanState state;
        private readonly GCHandle gcHandle;

        public ScanScope(ScanPredicate predicate)
        {
            this.state = new ScanState(predicate);
            this.gcHandle = GCHandle.Alloc(this.state);
        }

        public nint Context => GCHandle.ToIntPtr(this.gcHandle);

        public bool Complete(MDBX_error errorCode)
        {
            // Same as the C++ API, an exception of the predicate stops the scan and is rethrown here.
            if (this.state.Error != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(this.state.Error);
            }

            return BooleanResult(errorCode);
        }

        public void Dispose() => this.gcHandle.Free();
    }

    private static unsafe nint ProbePointer() => (nint)(delegate* unmanaged<nint, MDBX_val*, MDBX_val*, nint, int>)&Probe;

    [UnmanagedCallersOnly]
    private static unsafe int Probe(nint context, MDBX_val* key, MDBX_val* value, nint arg)
    {
        var state = (ScanState)GCHandle.FromIntPtr(context).Target!;

        try
        {
            return state.Predicate(key->AsSpan(), value->AsSpan())
                ? (int)MDBX_error.MDBX_RESULT_TRUE
                : (int)MDBX_error.MDBX_RESULT_FALSE;
        }
        catch (Exception ex)
        {
            state.Error = ex;
            return (int)MDBX_error.MDBX_RESULT_TRUE;
        }
    }

    /// <summary>Reuses this cursor for the same map in a new transaction.</summary>
    /// <param name="txn">A transaction from the environment in which the cursor was opened.</param>
    public void Renew(Txn txn)
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_renew(txn.Handle, this.handle));
    }

    /// <summary>
    /// Moves the cursor by an operation which doesn't take an input key, e.g. <see cref="MoveOperation.Next"/>.
    /// Same as <c>move()</c> of the C++ API with <c>throw_notfound = false</c>.
    /// </summary>
    /// <returns>false if no matching item was found.</returns>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool Move(MoveOperation operation, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore((MDBX_cursor_op)operation, out key, out value);

    /// <summary>
    /// Moves the cursor by an operation which takes an input key (and value),
    /// e.g. <see cref="MoveOperation.KeyLowerbound"/> or <see cref="MoveOperation.MultiFindPair"/>.
    /// </summary>
    /// <param name="exact">false if the operation returned <see cref="MDBX_error.MDBX_RESULT_TRUE"/>,
    /// e.g. <see cref="MDBX_cursor_op.MDBX_SET_LOWERBOUND"/> positioned at a greater item.</param>
    /// <returns>false if no matching item was found.</returns>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool Move(MoveOperation operation, ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value, out bool exact)
        => this.MoveCore((MDBX_cursor_op)operation, searchKey, searchValue, out key, out value, out exact);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool Move(MoveOperation operation, ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value, out bool exact)
        => this.MoveCore((MDBX_cursor_op)operation, Utf8Keys.ToArray(searchKey), searchValue, out key, out value, out exact);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool Move(MoveOperation operation, uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value, out bool exact)
        => this.MoveCore((MDBX_cursor_op)operation, searchKey, searchValue, out key, out value, out exact);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool Move(MoveOperation operation, ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value, out bool exact)
        => this.MoveCore((MDBX_cursor_op)operation, searchKey, searchValue, out key, out value, out exact);

    private bool MoveCore(MDBX_cursor_op op, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
    {
        MDBX_val keyVal = default;
        MDBX_val valueVal = default;

        if (!this.Get(ref keyVal, ref valueVal, op, out _))
        {
            key = default;
            value = default;
            return false;
        }

        key = keyVal.AsSpan();
        value = valueVal.AsSpan();
        return true;
    }

    private unsafe bool MoveCore(MDBX_cursor_op op, ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value, out bool exact)
    {
        fixed (byte* keyPtr = searchKey)
        fixed (byte* valPtr = searchValue)
        {
            var keyVal = new MDBX_val(keyPtr, searchKey);
            var valueVal = new MDBX_val(valPtr, searchValue);

            if (!this.Get(ref keyVal, ref valueVal, op, out exact))
            {
                key = default;
                value = default;
                return false;
            }

            // Some operations leave input items unchanged, in such case return the caller's span,
            // since a raw pointer to it is not valid after unpinning.
            key = keyVal.iov_base == (nint)keyPtr ? searchKey[..(int)keyVal.iov_len] : keyVal.AsSpan();
            value = valueVal.iov_base == (nint)valPtr ? searchValue[..(int)valueVal.iov_len] : valueVal.AsSpan();
            return true;
        }
    }

    private bool MoveCore(MDBX_cursor_op op, uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value, out bool exact)
        => this.MoveInteger(op, searchKey, searchValue, out key, out value, out exact);

    private bool MoveCore(MDBX_cursor_op op, ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value, out bool exact)
        => this.MoveInteger(op, searchKey, searchValue, out key, out value, out exact);

    // Positioning, named as in the C++ API of libmdbx. All of these return false if no matching item was found,
    // i.e. they behave as the C++ methods with throw_notfound = false.

    /// <summary>Moves to the first item.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToFirst(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_FIRST, out key, out value);

    /// <summary>Moves to the last item.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToLast(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_LAST, out key, out value);

    /// <summary>Moves to the next item, or to the first one if the cursor is not positioned yet.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToNext(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_NEXT, out key, out value);

    /// <summary>Moves to the previous item, or to the last one if the cursor is not positioned yet.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPrevious(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_PREV, out key, out value);

    /// <summary>Returns the item at the current position. Throws if the cursor was never positioned.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool Current(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_GET_CURRENT, out key, out value);

    // Moving over the multi-values (duplicates) of tables with MDBX_DUPSORT.

    /// <summary>Moves to the first value of the current key.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToCurrentFirstMulti(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_FIRST_DUP, out key, out value);

    /// <summary>Moves to the previous value of the current key.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToCurrentPrevMulti(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_PREV_DUP, out key, out value);

    /// <summary>Moves to the next value of the current key.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToCurrentNextMulti(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_NEXT_DUP, out key, out value);

    /// <summary>Moves to the last value of the current key.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToCurrentLastMulti(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_LAST_DUP, out key, out value);

    /// <summary>Moves to the first value of the next key.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToNextFirstMulti(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_NEXT_NODUP, out key, out value);

    /// <summary>Moves to the last value of the previous key.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPreviousLastMulti(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_PREV_NODUP, out key, out value);

    // Seeking by key.

    /// <summary>Moves to the given key.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyExact(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_SET_KEY, searchKey, default, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyExact(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToKeyExact(Utf8Keys.ToArray(searchKey), out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyExact(uint searchKey, out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_SET_KEY, searchKey, default, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyExact(ulong searchKey, out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_SET_KEY, searchKey, default, out key, out value, out _);

    /// <summary>Moves to the last key less than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyLesserThan(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_LESSER_THAN, searchKey, default, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyLesserThan(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToKeyLesserThan(Utf8Keys.ToArray(searchKey), out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyLesserThan(uint searchKey, out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_LESSER_THAN, searchKey, default, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyLesserThan(ulong searchKey, out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_LESSER_THAN, searchKey, default, out key, out value, out _);

    /// <summary>Moves to the last key not greater than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyLesserOrEqual(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_LESSER_OR_EQUAL, searchKey, default, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyLesserOrEqual(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToKeyLesserOrEqual(Utf8Keys.ToArray(searchKey), out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyLesserOrEqual(uint searchKey, out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_LESSER_OR_EQUAL, searchKey, default, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyLesserOrEqual(ulong searchKey, out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_LESSER_OR_EQUAL, searchKey, default, out key, out value, out _);

    /// <summary>Moves to the key equal to the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyEqual(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_EQUAL, searchKey, default, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyEqual(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToKeyEqual(Utf8Keys.ToArray(searchKey), out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyEqual(uint searchKey, out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_EQUAL, searchKey, default, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyEqual(ulong searchKey, out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_EQUAL, searchKey, default, out key, out value, out _);

    /// <summary>Moves to the first key not less than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyGreaterOrEqual(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_GREATER_OR_EQUAL, searchKey, default, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyGreaterOrEqual(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToKeyGreaterOrEqual(Utf8Keys.ToArray(searchKey), out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyGreaterOrEqual(uint searchKey, out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_GREATER_OR_EQUAL, searchKey, default, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyGreaterOrEqual(ulong searchKey, out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_GREATER_OR_EQUAL, searchKey, default, out key, out value, out _);

    /// <summary>Moves to the first key greater than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyGreaterThan(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_GREATER_THAN, searchKey, default, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyGreaterThan(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToKeyGreaterThan(Utf8Keys.ToArray(searchKey), out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyGreaterThan(uint searchKey, out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_GREATER_THAN, searchKey, default, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToKeyGreaterThan(ulong searchKey, out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_KEY_GREATER_THAN, searchKey, default, out key, out value, out _);

    // Seeking by key and value in tables with MDBX_DUPSORT.

    /// <summary>Moves to the given key/value pair.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool FindMultivalue(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_GET_BOTH, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the first value of the given key which is not less than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool LowerBoundMultivalue(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_GET_BOTH_RANGE, searchKey, searchValue, out key, out value, out _);

    /// <summary>
    /// Moves to the first value of the given key which is greater than the given one.
    /// Same as <c>upper_bound_multivalue()</c> of the C++ API.
    /// </summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool UpperBoundMultivalue(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    // Reading many values of the same length at once, in tables with MDBX_DUPFIXED. The value is a part of a page,
    // which holds several values of the key one after another.

    /// <summary>
    /// Moves to the key and returns its first values. Same as <c>seek_multiple_samelength()</c> of the C++ API.
    /// </summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool SeekMultipleSamelength(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> values)
        => this.MoveCore(MDBX_cursor_op.MDBX_SEEK_AND_GET_MULTIPLE, searchKey, default, out key, out values, out _);

    /// <inheritdoc cref="SeekMultipleSamelength(ReadOnlySpan{byte}, out ReadOnlySpan{byte}, out ReadOnlySpan{byte})"/>
    public bool SeekMultipleSamelength(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> values)
        => this.SeekMultipleSamelength(Utf8Keys.ToArray(searchKey), out key, out values);

    /// <summary>
    /// Returns the values of the current key from the current position. Same as <c>get_multiple_samelength()</c> of
    /// the C++ API.
    /// </summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool GetMultipleSamelength(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> values)
        => this.MoveCore(MDBX_cursor_op.MDBX_GET_MULTIPLE, out key, out values);

    /// <summary>
    /// Moves to the next values of the current key, or to the next key. Same as <c>next_multiple_samelength()</c> of
    /// the C++ API.
    /// </summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool NextMultipleSamelength(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> values)
        => this.MoveCore(MDBX_cursor_op.MDBX_NEXT_MULTIPLE, out key, out values);

    /// <summary>
    /// Moves to the previous values of the current key. Same as <c>previous_multiple_samelength()</c> of the C++ API.
    /// </summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool PreviousMultipleSamelength(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> values)
        => this.MoveCore(MDBX_cursor_op.MDBX_PREV_MULTIPLE, out key, out values);

    // Checks of the position, same as in the C++ API.

    /// <summary>Whether the cursor is past the last item or not positioned. Same as <c>eof()</c> of the C++ API.</summary>
    public bool Eof => BooleanResult(Native.mdbx_cursor_eof(this.handle));

    /// <summary>Whether the cursor is at the first key. Same as <c>on_first()</c> of the C++ API.</summary>
    public bool OnFirst => BooleanResult(Native.mdbx_cursor_on_first(this.handle));

    /// <summary>Whether the cursor is at the last key. Same as <c>on_last()</c> of the C++ API.</summary>
    public bool OnLast => BooleanResult(Native.mdbx_cursor_on_last(this.handle));

    /// <summary>
    /// Whether the cursor is at the first value of the current key. Same as <c>on_first_multival()</c> of the C++ API.
    /// </summary>
    public bool OnFirstMultival => BooleanResult(Native.mdbx_cursor_on_first_dup(this.handle));

    /// <summary>
    /// Whether the cursor is at the last value of the current key. Same as <c>on_last_multival()</c> of the C++ API.
    /// </summary>
    public bool OnLastMultival => BooleanResult(Native.mdbx_cursor_on_last_dup(this.handle));

    /// <summary>Same as <c>error::boolean_or_throw()</c> of the C++ API.</summary>
    private static bool BooleanResult(MDBX_error errorCode)
    {
        switch (errorCode)
        {
            case MDBX_error.MDBX_RESULT_TRUE:
                return true;
            case MDBX_error.MDBX_RESULT_FALSE:
                return false;
            default:
                throw Exceptions.Create(errorCode);
        }
    }

    // The given key, with values relative to the given one.

    /// <summary>Moves to the last value of the given key which is less than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueLesserThan(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueLesserThan(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToExactKeyValueLesserThan(Utf8Keys.ToArray(searchKey), searchValue, out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueLesserThan(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueLesserThan(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the last value of the given key which is not greater than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueLesserOrEqual(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueLesserOrEqual(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToExactKeyValueLesserOrEqual(Utf8Keys.ToArray(searchKey), searchValue, out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueLesserOrEqual(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueLesserOrEqual(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the value of the given key which is equal to the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueEqual(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueEqual(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToExactKeyValueEqual(Utf8Keys.ToArray(searchKey), searchValue, out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueEqual(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueEqual(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the first value of the given key which is not less than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueGreaterOrEqual(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueGreaterOrEqual(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToExactKeyValueGreaterOrEqual(Utf8Keys.ToArray(searchKey), searchValue, out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueGreaterOrEqual(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueGreaterOrEqual(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the first value of the given key which is greater than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueGreaterThan(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueGreaterThan(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToExactKeyValueGreaterThan(Utf8Keys.ToArray(searchKey), searchValue, out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueGreaterThan(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToExactKeyValueGreaterThan(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    // Key/value pairs, ordered by keys and then by values, relative to the given pair.

    /// <summary>Moves to the last pair less than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairLesserThan(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_LESSER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairLesserThan(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToPairLesserThan(Utf8Keys.ToArray(searchKey), searchValue, out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairLesserThan(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_LESSER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairLesserThan(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_LESSER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the last pair not greater than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairLesserOrEqual(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_LESSER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairLesserOrEqual(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToPairLesserOrEqual(Utf8Keys.ToArray(searchKey), searchValue, out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairLesserOrEqual(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_LESSER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairLesserOrEqual(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_LESSER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the pair equal to the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairEqual(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairEqual(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToPairEqual(Utf8Keys.ToArray(searchKey), searchValue, out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairEqual(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairEqual(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Same as <c>ToPairEqual</c>.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairExact(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairExact(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToPairExact(Utf8Keys.ToArray(searchKey), searchValue, out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairExact(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairExact(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the first pair not less than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairGreaterOrEqual(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_GREATER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairGreaterOrEqual(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToPairGreaterOrEqual(Utf8Keys.ToArray(searchKey), searchValue, out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairGreaterOrEqual(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_GREATER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairGreaterOrEqual(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_GREATER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the first pair greater than the given one.</summary>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairGreaterThan(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairGreaterThan(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToPairGreaterThan(Utf8Keys.ToArray(searchKey), searchValue, out key, out value);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairGreaterThan(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public bool ToPairGreaterThan(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.MoveCore(MDBX_cursor_op.MDBX_TO_PAIR_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <summary>Retrieves multiple items at once, from a table without MDBX_DUPSORT.</summary>
    /// <param name="items">
    /// The buffer for alternating keys and values. Each item points to borrowed database memory.
    /// </param>
    /// <param name="operation"><see cref="MoveOperation.First"/> or <see cref="MoveOperation.Next"/>.</param>
    /// <param name="isLast">Whether there are no items left.</param>
    /// <returns>The number of key/value pairs stored into the buffer.</returns>
    /// <remarks><inheritdoc cref="Cursor" path="/remarks/node()"/></remarks>
    public unsafe int GetBatch(Span<MDBX_val> items, MoveOperation operation, out bool isLast)
    {
        fixed (MDBX_val* itemsPtr = items)
        {
            var errorCode = Native.mdbx_cursor_get_batch(this.handle, out var count, itemsPtr, (nuint)items.Length,
                (MDBX_cursor_op)operation);

            // The cursor at the end of data is reported by MDBX_ENODATA, which is a system error code.
            if (errorCode == MDBX_error.MDBX_NOTFOUND || errorCode == Exceptions.ENODATA)
            {
                isLast = true;
                return 0;
            }

            isLast = errorCode == MDBX_error.MDBX_RESULT_TRUE;

            if (!isLast)
            {
                Exceptions.ThrowOnError(errorCode);
            }

            return (int)(count / 2);
        }
    }

    /// <summary>Estimates the number of items between the current position and the one the operation would move to.</summary>
    public long Estimate(MoveOperation operation)
    {
        MDBX_val key = default;
        MDBX_val value = default;

        Exceptions.ThrowOnError(Native.mdbx_estimate_move(this.handle, ref key, ref value, (MDBX_cursor_op)operation,
            out var distance));

        return distance;
    }

    /// <summary>
    /// Estimates the number of items between the current position and the one an operation with the key would move to,
    /// without moving. Same as <c>estimate(operation, key)</c> of the C++ API.
    /// </summary>
    public long Estimate(MoveOperation operation, scoped ReadOnlySpan<byte> key) => this.Estimate(operation, key, default);

    /// <summary>
    /// Estimates the number of items between the current position and the first key which is not less than the given
    /// one, without moving. Same as <c>estimate(key)</c> of the C++ API.
    /// </summary>
    public long Estimate(scoped ReadOnlySpan<byte> key) => this.Estimate(MoveOperation.KeyLowerbound, key, default);

    /// <summary>
    /// Estimates the number of items between the current position and the first value of the key which is not less
    /// than the given one, without moving. Same as <c>estimate(key, value)</c> of the C++ API.
    /// </summary>
    public long Estimate(scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<byte> value)
        => this.Estimate(MoveOperation.MultiExactkeyLowerboundvalue, key, value);

    private unsafe long Estimate(MoveOperation operation, scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<byte> value)
    {
        fixed (byte* keyPtr = key)
        fixed (byte* valuePtr = value)
        {
            var keyVal = new MDBX_val(keyPtr, key);
            var valueVal = new MDBX_val(valuePtr, value);

            Exceptions.ThrowOnError(Native.mdbx_estimate_move(this.handle, ref keyVal, ref valueVal,
                (MDBX_cursor_op)operation, out var distance));

            return distance;
        }
    }

    /// <summary>Removes a range of items relative to the current position, which is faster than one by one.</summary>
    /// <returns>The number of removed items.</returns>
    public ulong EraseBunch(BunchDelete action)
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_bunch_delete(this.handle, (MDBX_bunch_action)action, out var affected));

        return affected;
    }

    /// <summary>Writes one value for the key using the specified flags.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="flags"/> includes <see cref="MDBX_put_flags.MDBX_RESERVE"/> or <see cref="MDBX_put_flags.MDBX_MULTIPLE"/>.
    /// </exception>
    public unsafe void Put(ReadOnlySpan<byte> key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
    {
        Exceptions.ValidateSpanWriteFlags(flags);

        fixed (byte* keyPtr = key)
        fixed (byte* valPtr = value)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valSpan = new MDBX_val(valPtr, value);

            Exceptions.ThrowOnError(Native.mdbx_cursor_put(this.handle, in keySpan, ref valSpan, flags));
        }
    }

    /// <inheritdoc cref="Put(ReadOnlySpan{byte}, ReadOnlySpan{byte}, MDBX_put_flags)"/>
    public void Put(scoped ReadOnlySpan<char> key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), value, flags);

    // Overloads for integer keys of maps with KeyMode.Ordinal, which are stored in the native byte order.

    /// <inheritdoc cref="Put(ReadOnlySpan{byte}, ReadOnlySpan{byte}, MDBX_put_flags)"/>
    public void Put(uint key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(IntegerKey.AsBytes(in key), value, flags);

    /// <inheritdoc cref="Put(ReadOnlySpan{byte}, ReadOnlySpan{byte}, MDBX_put_flags)"/>
    public void Put(ulong key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(IntegerKey.AsBytes(in key), value, flags);

    // Reserving writes, which return the space for the value in the database to fill in, avoiding a copy.
    // Same as the *_reserve() methods of the C++ API, using MDBX_RESERVE. The cursor is positioned at the written item.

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
    public Span<byte> InsertReserve(scoped ReadOnlySpan<byte> key, int length)
    {
        Exceptions.ThrowOnError(this.PutReserve(key, length, MDBX_put_flags.MDBX_NOOVERWRITE, out var value));
        return value;
    }

    /// <inheritdoc cref="InsertReserve(ReadOnlySpan{byte}, int)"/>
    public Span<byte> InsertReserve(scoped ReadOnlySpan<char> key, int length) => this.InsertReserve(EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), length);

    /// <inheritdoc cref="InsertReserve(ReadOnlySpan{byte}, int)"/>
    public Span<byte> InsertReserve(uint key, int length) => this.InsertReserve(IntegerKey.AsBytes(in key), length);

    /// <inheritdoc cref="InsertReserve(ReadOnlySpan{byte}, int)"/>
    public Span<byte> InsertReserve(ulong key, int length) => this.InsertReserve(IntegerKey.AsBytes(in key), length);

    /// <summary>
    /// Same as <c>InsertReserve</c>, but doesn't fail if the key already exists.
    /// Same as <c>try_insert_reserve()</c> of the C++ API.
    /// </summary>
    /// <remarks><inheritdoc cref="InsertReserve(ReadOnlySpan{byte}, int)" path="/remarks/node()"/></remarks>
    /// <returns>false if the key already exists, then <paramref name="value"/> is empty and nothing is written.</returns>
    public bool TryInsertReserve(scoped ReadOnlySpan<byte> key, int length, out Span<byte> value)
        => Txn.TryResult(this.PutReserve(key, length, MDBX_put_flags.MDBX_NOOVERWRITE, out value),
            MDBX_error.MDBX_KEYEXIST, ref value);

    /// <inheritdoc cref="TryInsertReserve(ReadOnlySpan{byte}, int, out Span{byte})"/>
    public bool TryInsertReserve(scoped ReadOnlySpan<char> key, int length, out Span<byte> value)
        => this.TryInsertReserve(EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), length, out value);

    /// <inheritdoc cref="TryInsertReserve(ReadOnlySpan{byte}, int, out Span{byte})"/>
    public bool TryInsertReserve(uint key, int length, out Span<byte> value)
        => this.TryInsertReserve(IntegerKey.AsBytes(in key), length, out value);

    /// <inheritdoc cref="TryInsertReserve(ReadOnlySpan{byte}, int, out Span{byte})"/>
    public bool TryInsertReserve(ulong key, int length, out Span<byte> value)
        => this.TryInsertReserve(IntegerKey.AsBytes(in key), length, out value);

    /// <summary>
    /// Inserts the key or overwrites its value with a value of the given length, and returns the space of the value
    /// to fill in. Same as <c>upsert_reserve()</c> of the C++ API.
    /// </summary>
    /// <remarks><inheritdoc cref="InsertReserve(ReadOnlySpan{byte}, int)" path="/remarks/node()"/></remarks>
    public Span<byte> UpsertReserve(scoped ReadOnlySpan<byte> key, int length)
    {
        Exceptions.ThrowOnError(this.PutReserve(key, length, MDBX_put_flags.MDBX_UPSERT, out var value));
        return value;
    }

    /// <inheritdoc cref="UpsertReserve(ReadOnlySpan{byte}, int)"/>
    public Span<byte> UpsertReserve(scoped ReadOnlySpan<char> key, int length) => this.UpsertReserve(EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), length);

    /// <inheritdoc cref="UpsertReserve(ReadOnlySpan{byte}, int)"/>
    public Span<byte> UpsertReserve(uint key, int length) => this.UpsertReserve(IntegerKey.AsBytes(in key), length);

    /// <inheritdoc cref="UpsertReserve(ReadOnlySpan{byte}, int)"/>
    public Span<byte> UpsertReserve(ulong key, int length) => this.UpsertReserve(IntegerKey.AsBytes(in key), length);

    /// <summary>
    /// Overwrites the value at the current position, which must be at the given key, with a value of the given length,
    /// and returns the space of the value to fill in. Same as <c>update_reserve()</c> of the C++ API.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="Txn.UpdateReserve(MapHandle, ReadOnlySpan{byte}, int)"/>, it doesn't search for the key:
    /// position the cursor at it first. <inheritdoc cref="InsertReserve(ReadOnlySpan{byte}, int)" path="/remarks/node()"/>
    /// </remarks>
    /// <exception cref="KeyMismatchException">The cursor isn't positioned at the key.</exception>
    public Span<byte> UpdateReserve(scoped ReadOnlySpan<byte> key, int length)
    {
        Exceptions.ThrowOnError(this.PutReserve(key, length, MDBX_put_flags.MDBX_CURRENT, out var value));
        return value;
    }

    /// <inheritdoc cref="UpdateReserve(ReadOnlySpan{byte}, int)"/>
    public Span<byte> UpdateReserve(scoped ReadOnlySpan<char> key, int length) => this.UpdateReserve(EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), length);

    /// <inheritdoc cref="UpdateReserve(ReadOnlySpan{byte}, int)"/>
    public Span<byte> UpdateReserve(uint key, int length) => this.UpdateReserve(IntegerKey.AsBytes(in key), length);

    /// <inheritdoc cref="UpdateReserve(ReadOnlySpan{byte}, int)"/>
    public Span<byte> UpdateReserve(ulong key, int length) => this.UpdateReserve(IntegerKey.AsBytes(in key), length);

    /// <summary>
    /// Same as <c>UpdateReserve</c>, but doesn't fail if there is no item at the current position.
    /// Same as <c>try_update_reserve()</c> of the C++ API.
    /// </summary>
    /// <remarks><inheritdoc cref="UpdateReserve(ReadOnlySpan{byte}, int)" path="/remarks/node()"/></remarks>
    /// <returns>
    /// false if there is no item at the current position, then <paramref name="value"/> is empty and nothing is written.
    /// </returns>
    /// <exception cref="KeyMismatchException">The cursor is positioned at another key.</exception>
    public bool TryUpdateReserve(scoped ReadOnlySpan<byte> key, int length, out Span<byte> value)
        => Txn.TryResult(this.PutReserve(key, length, MDBX_put_flags.MDBX_CURRENT, out value),
            MDBX_error.MDBX_NOTFOUND, ref value);

    /// <inheritdoc cref="TryUpdateReserve(ReadOnlySpan{byte}, int, out Span{byte})"/>
    public bool TryUpdateReserve(scoped ReadOnlySpan<char> key, int length, out Span<byte> value)
        => this.TryUpdateReserve(EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), length, out value);

    /// <inheritdoc cref="TryUpdateReserve(ReadOnlySpan{byte}, int, out Span{byte})"/>
    public bool TryUpdateReserve(uint key, int length, out Span<byte> value)
        => this.TryUpdateReserve(IntegerKey.AsBytes(in key), length, out value);

    /// <inheritdoc cref="TryUpdateReserve(ReadOnlySpan{byte}, int, out Span{byte})"/>
    public bool TryUpdateReserve(ulong key, int length, out Span<byte> value)
        => this.TryUpdateReserve(IntegerKey.AsBytes(in key), length, out value);

    /// <summary>
    /// Overwrites the value at the current position with a value of the given length, and returns the space of the
    /// value to fill in. Same as <c>reverse_current()</c> of the C++ API (sic, it reserves).
    /// </summary>
    /// <remarks><inheritdoc cref="InsertReserve(ReadOnlySpan{byte}, int)" path="/remarks/node()"/></remarks>
    /// <exception cref="NotFoundException">There is no item at the current position.</exception>
    public Span<byte> UpdateCurrentReserve(int length)
    {
        if (!this.Current(out var key, out _))
        {
            throw Exceptions.Create(MDBX_error.MDBX_NOTFOUND);
        }

        // The key points into a page, which the update may move, so it is copied first like in the C++ API.
        return this.UpdateReserve(key.ToArray(), length);
    }

    /// <inheritdoc cref="Txn.PutMultipleSamelength(MapHandle, ReadOnlySpan{byte}, int, ReadOnlySpan{byte}, PutMode, bool)"/>
    public unsafe nuint PutMultipleSamelength(scoped ReadOnlySpan<byte> key, int valueLength, scoped ReadOnlySpan<byte> values,
        PutMode mode, bool allowPartial = false)
    {
        var count = Txn.MultipleCount(valueLength, values);

        fixed (byte* keyPtr = key)
        fixed (byte* valuesPtr = values)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var args = stackalloc MDBX_val[2];
            args[0] = new MDBX_val(valuesPtr, (nuint)valueLength);
            args[1] = new MDBX_val(null, count);

            var errorCode = Native.mdbx_cursor_put_multiple(this.handle, in keySpan, args,
                (MDBX_put_flags)mode | MDBX_put_flags.MDBX_MULTIPLE);

            if (errorCode == MDBX_error.MDBX_KEYEXIST)
            {
                if (allowPartial)
                {
                    return 0;
                }

                // Same as the C++ API, an existing key breaks the transaction.
                Native.mdbx_txn_break(Native.mdbx_cursor_txn(this.handle));
            }

            Exceptions.ThrowOnError(errorCode);
            return args[1].iov_len;
        }
    }

    /// <inheritdoc cref="Txn.PutMultipleSamelength{T}(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{T}, PutMode, bool)"/>
    public unsafe nuint PutMultipleSamelength<T>(scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<T> values, PutMode mode,
        bool allowPartial = false)
        where T : unmanaged
        => this.PutMultipleSamelength(key, sizeof(T), MemoryMarshal.AsBytes(values), mode, allowPartial);

    /// <inheritdoc cref="Txn.PutMultipleSamelength{T}(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{T}, PutMode, bool)"/>
    public nuint PutMultipleSamelength<T>(scoped ReadOnlySpan<char> key, scoped ReadOnlySpan<T> values, PutMode mode,
        bool allowPartial = false)
        where T : unmanaged
        => this.PutMultipleSamelength(EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), values, mode, allowPartial);

    /// <inheritdoc cref="Txn.PutMultipleSamelength{T}(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{T}, PutMode, bool)"/>
    public nuint PutMultipleSamelength<T>(uint key, scoped ReadOnlySpan<T> values, PutMode mode, bool allowPartial = false)
        where T : unmanaged
        => this.PutMultipleSamelength(IntegerKey.AsBytes(in key), values, mode, allowPartial);

    /// <inheritdoc cref="Txn.PutMultipleSamelength{T}(MapHandle, ReadOnlySpan{byte}, ReadOnlySpan{T}, PutMode, bool)"/>
    public nuint PutMultipleSamelength<T>(ulong key, scoped ReadOnlySpan<T> values, PutMode mode, bool allowPartial = false)
        where T : unmanaged
        => this.PutMultipleSamelength(IntegerKey.AsBytes(in key), values, mode, allowPartial);

    private unsafe MDBX_error PutReserve(scoped ReadOnlySpan<byte> key, int length, MDBX_put_flags flags, out Span<byte> value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        fixed (byte* keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valSpan = new MDBX_val(null, (nuint)length);

            var errorCode = Native.mdbx_cursor_put(this.handle, in keySpan, ref valSpan, flags | MDBX_put_flags.MDBX_RESERVE);

            value = errorCode == MDBX_error.MDBX_SUCCESS ? valSpan.AsWritableSpan() : default;
            return errorCode;
        }
    }

    /// <summary>Deletes the item at the current position.</summary>
    /// <param name="wholeMultivalue">Whether to delete all the values of the current key, not only the current one.</param>
    /// <returns>false if there is no item at the current position.</returns>
    public bool Erase(bool wholeMultivalue = false)
    {
        var errorCode = Native.mdbx_cursor_del(this.handle,
            wholeMultivalue ? MDBX_put_flags.MDBX_ALLDUPS : MDBX_put_flags.MDBX_CURRENT);

        if (errorCode == MDBX_error.MDBX_NOTFOUND)
        {
            return false;
        }

        Exceptions.ThrowOnError(errorCode);
        return true;
    }

    /// <summary>Moves to the key and deletes it.</summary>
    /// <param name="wholeMultivalue">Whether to delete all the values of the key, not only the first one.</param>
    /// <returns>false if the key is not found.</returns>
    public bool Erase(ReadOnlySpan<byte> key, bool wholeMultivalue = true)
        => this.MoveCore(MDBX_cursor_op.MDBX_SET, key, default, out _, out _, out _) && this.Erase(wholeMultivalue);

    public bool Erase(ReadOnlySpan<char> key, bool wholeMultivalue = true)
        => this.Erase(EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), wholeMultivalue);

    /// <summary>Moves to the key/value pair and deletes it.</summary>
    /// <returns>false if the pair is not found.</returns>
    public bool Erase(ReadOnlySpan<byte> key, ReadOnlySpan<byte> value)
        => this.FindMultivalue(key, value, out _, out _) && this.Erase();

    public bool Erase(ReadOnlySpan<char> key, ReadOnlySpan<byte> value)
        => this.Erase(EncodeKey(key, stackalloc byte[Utf8Keys.StackSize]), value);

    public nuint Count()
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_count(this.handle, out var count));

        return count;
    }

    public void Dispose()
    {
        this.handle.Dispose();
    }

    private unsafe bool MoveInteger<T>(MDBX_cursor_op op, T searchKey, ReadOnlySpan<byte> searchValue,
        out T key, out ReadOnlySpan<byte> value, out bool exact)
        where T : unmanaged
    {
        fixed (byte* valPtr = searchValue)
        {
            var keyVal = new MDBX_val((byte*)&searchKey, (nuint)sizeof(T));
            var valueVal = new MDBX_val(valPtr, searchValue);

            if (!this.Get(ref keyVal, ref valueVal, op, out exact))
            {
                key = default;
                value = default;
                return false;
            }

            // The key may still point to searchKey, which is alive until the return.
            key = IntegerKey.Read<T>(keyVal.AsSpan());
            value = valueVal.iov_base == (nint)valPtr ? searchValue[..(int)valueVal.iov_len] : valueVal.AsSpan();
            return true;
        }
    }

    // Into the stack buffer the caller passes, or a new array for a key longer than it. Not for the moves, which can
    // return the search key itself when libmdbx leaves it unchanged: they encode it with Utf8Keys.ToArray.
    private static ReadOnlySpan<byte> EncodeKey(scoped ReadOnlySpan<char> key, Span<byte> buffer)
        => Utf8Keys.Encode(key, buffer);

    private bool Get(ref MDBX_val key, ref MDBX_val value, MDBX_cursor_op op, out bool exact)
    {
        var errorCode = Native.mdbx_cursor_get(this.handle, ref key, ref value, op);

        exact = errorCode == MDBX_error.MDBX_SUCCESS;

        if (errorCode == MDBX_error.MDBX_NOTFOUND)
        {
            return false;
        }

        if (errorCode != MDBX_error.MDBX_RESULT_TRUE)
        {
            Exceptions.ThrowOnError(errorCode);
        }

        // A workaround of a libmdbx bug: for tables with MDBX_DUPSORT these operations position the cursor correctly,
        // but may return the first value of the key instead of the one at the position.
        if (op is >= MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN and <= MDBX_cursor_op.MDBX_TO_PAIR_GREATER_THAN)
        {
            Exceptions.ThrowOnError(
                Native.mdbx_cursor_get(this.handle, ref key, ref value, MDBX_cursor_op.MDBX_GET_CURRENT));
        }

        return true;
    }
}
