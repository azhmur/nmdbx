using System.Text;

namespace libmdbx;

public sealed class Cursor : IDisposable
{
    private readonly CursorSafeHandle handle;

    public Cursor(Txn txn, uint dbi)
        : this(txn.Handle, dbi)
    {
    }

    public Cursor(TxnSafeHandle txn, uint dbi)
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_open(txn, dbi, out this.handle));
    }

    public CursorSafeHandle Handle => this.handle;

    public void Renew(Txn txn)
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_renew(txn.Handle, this.handle));
    }

    /// <summary>
    /// Retrieve by cursor, for operations which don't take an input key, e.g. <see cref="MDBX_cursor_op.MDBX_NEXT"/>.
    /// </summary>
    /// <returns>false if no matching item was found.</returns>
    public bool TryGet(MDBX_cursor_op op, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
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

    /// <summary>
    /// Retrieve by cursor, for operations which take an input key (and value),
    /// e.g. <see cref="MDBX_cursor_op.MDBX_SET_RANGE"/> or <see cref="MDBX_cursor_op.MDBX_GET_BOTH"/>.
    /// </summary>
    /// <param name="exact">false if the operation returned <see cref="MDBX_error.MDBX_RESULT_TRUE"/>,
    /// e.g. <see cref="MDBX_cursor_op.MDBX_SET_LOWERBOUND"/> positioned at a greater item.</param>
    /// <returns>false if no matching item was found.</returns>
    public unsafe bool TryGet(MDBX_cursor_op op, ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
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

    public bool TryGet(MDBX_cursor_op op, ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value, out bool exact)
        => this.TryGet(op, EncodeKey(searchKey), searchValue, out key, out value, out exact);

    // Positioning, named as in the C++ API of libmdbx. All of these return false if no matching item was found.

    /// <summary>Moves to the first item.</summary>
    public bool MoveFirst(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_FIRST, out key, out value);

    /// <summary>Moves to the last item.</summary>
    public bool MoveLast(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_LAST, out key, out value);

    /// <summary>Moves to the next item, or to the first one if the cursor is not positioned yet.</summary>
    public bool MoveNext(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_NEXT, out key, out value);

    /// <summary>Moves to the previous item, or to the last one if the cursor is not positioned yet.</summary>
    public bool MovePrevious(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_PREV, out key, out value);

    /// <summary>Returns the item at the current position. Throws if the cursor was never positioned.</summary>
    public bool Current(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_GET_CURRENT, out key, out value);

    // Moving over the multi-values (duplicates) of tables with MDBX_DUPSORT.

    /// <summary>Moves to the first value of the current key.</summary>
    public bool ToCurrentFirstMulti(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_FIRST_DUP, out key, out value);

    /// <summary>Moves to the previous value of the current key.</summary>
    public bool ToCurrentPrevMulti(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_PREV_DUP, out key, out value);

    /// <summary>Moves to the next value of the current key.</summary>
    public bool ToCurrentNextMulti(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_NEXT_DUP, out key, out value);

    /// <summary>Moves to the last value of the current key.</summary>
    public bool ToCurrentLastMulti(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_LAST_DUP, out key, out value);

    /// <summary>Moves to the first value of the next key.</summary>
    public bool ToNextFirstMulti(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_NEXT_NODUP, out key, out value);

    /// <summary>Moves to the last value of the previous key.</summary>
    public bool ToPreviousLastMulti(out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_PREV_NODUP, out key, out value);

    // Seeking by key.

    /// <summary>Moves to the given key.</summary>
    public bool ToKeyExact(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_SET_KEY, searchKey, default, out key, out value, out _);

    public bool ToKeyExact(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToKeyExact(EncodeKey(searchKey), out key, out value);

    public bool ToKeyExact(uint searchKey, out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_SET_KEY, searchKey, default, out key, out value, out _);

    public bool ToKeyExact(ulong searchKey, out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_SET_KEY, searchKey, default, out key, out value, out _);

    /// <summary>Moves to the last key less than the given one.</summary>
    public bool ToKeyLesserThan(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_LESSER_THAN, searchKey, default, out key, out value, out _);

    public bool ToKeyLesserThan(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToKeyLesserThan(EncodeKey(searchKey), out key, out value);

    public bool ToKeyLesserThan(uint searchKey, out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_LESSER_THAN, searchKey, default, out key, out value, out _);

    public bool ToKeyLesserThan(ulong searchKey, out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_LESSER_THAN, searchKey, default, out key, out value, out _);

    /// <summary>Moves to the last key not greater than the given one.</summary>
    public bool ToKeyLesserOrEqual(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_LESSER_OR_EQUAL, searchKey, default, out key, out value, out _);

    public bool ToKeyLesserOrEqual(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToKeyLesserOrEqual(EncodeKey(searchKey), out key, out value);

    public bool ToKeyLesserOrEqual(uint searchKey, out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_LESSER_OR_EQUAL, searchKey, default, out key, out value, out _);

    public bool ToKeyLesserOrEqual(ulong searchKey, out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_LESSER_OR_EQUAL, searchKey, default, out key, out value, out _);

    /// <summary>Moves to the key equal to the given one.</summary>
    public bool ToKeyEqual(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_EQUAL, searchKey, default, out key, out value, out _);

    public bool ToKeyEqual(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToKeyEqual(EncodeKey(searchKey), out key, out value);

    public bool ToKeyEqual(uint searchKey, out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_EQUAL, searchKey, default, out key, out value, out _);

    public bool ToKeyEqual(ulong searchKey, out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_EQUAL, searchKey, default, out key, out value, out _);

    /// <summary>Moves to the first key not less than the given one.</summary>
    public bool ToKeyGreaterOrEqual(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_GREATER_OR_EQUAL, searchKey, default, out key, out value, out _);

    public bool ToKeyGreaterOrEqual(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToKeyGreaterOrEqual(EncodeKey(searchKey), out key, out value);

    public bool ToKeyGreaterOrEqual(uint searchKey, out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_GREATER_OR_EQUAL, searchKey, default, out key, out value, out _);

    public bool ToKeyGreaterOrEqual(ulong searchKey, out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_GREATER_OR_EQUAL, searchKey, default, out key, out value, out _);

    /// <summary>Moves to the first key greater than the given one.</summary>
    public bool ToKeyGreaterThan(ReadOnlySpan<byte> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_GREATER_THAN, searchKey, default, out key, out value, out _);

    public bool ToKeyGreaterThan(ReadOnlySpan<char> searchKey, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToKeyGreaterThan(EncodeKey(searchKey), out key, out value);

    public bool ToKeyGreaterThan(uint searchKey, out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_GREATER_THAN, searchKey, default, out key, out value, out _);

    public bool ToKeyGreaterThan(ulong searchKey, out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_KEY_GREATER_THAN, searchKey, default, out key, out value, out _);

    // Seeking by key and value in tables with MDBX_DUPSORT.

    /// <summary>Moves to the given key/value pair.</summary>
    public bool FindMultivalue(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_GET_BOTH, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the first value of the given key which is not less than the given one.</summary>
    public bool LowerBoundMultivalue(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_GET_BOTH_RANGE, searchKey, searchValue, out key, out value, out _);

    // The given key, with values relative to the given one.

    /// <summary>Moves to the last value of the given key which is less than the given one.</summary>
    public bool ToExactKeyValueLesserThan(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN, searchKey, searchValue, out key, out value, out _);

    public bool ToExactKeyValueLesserThan(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToExactKeyValueLesserThan(EncodeKey(searchKey), searchValue, out key, out value);

    public bool ToExactKeyValueLesserThan(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN, searchKey, searchValue, out key, out value, out _);

    public bool ToExactKeyValueLesserThan(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the last value of the given key which is not greater than the given one.</summary>
    public bool ToExactKeyValueLesserOrEqual(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToExactKeyValueLesserOrEqual(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToExactKeyValueLesserOrEqual(EncodeKey(searchKey), searchValue, out key, out value);

    public bool ToExactKeyValueLesserOrEqual(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToExactKeyValueLesserOrEqual(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the value of the given key which is equal to the given one.</summary>
    public bool ToExactKeyValueEqual(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToExactKeyValueEqual(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToExactKeyValueEqual(EncodeKey(searchKey), searchValue, out key, out value);

    public bool ToExactKeyValueEqual(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToExactKeyValueEqual(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the first value of the given key which is not less than the given one.</summary>
    public bool ToExactKeyValueGreaterOrEqual(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToExactKeyValueGreaterOrEqual(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToExactKeyValueGreaterOrEqual(EncodeKey(searchKey), searchValue, out key, out value);

    public bool ToExactKeyValueGreaterOrEqual(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToExactKeyValueGreaterOrEqual(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the first value of the given key which is greater than the given one.</summary>
    public bool ToExactKeyValueGreaterThan(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    public bool ToExactKeyValueGreaterThan(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToExactKeyValueGreaterThan(EncodeKey(searchKey), searchValue, out key, out value);

    public bool ToExactKeyValueGreaterThan(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    public bool ToExactKeyValueGreaterThan(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    // Key/value pairs, ordered by keys and then by values, relative to the given pair.

    /// <summary>Moves to the last pair less than the given one.</summary>
    public bool ToPairLesserThan(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_LESSER_THAN, searchKey, searchValue, out key, out value, out _);

    public bool ToPairLesserThan(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToPairLesserThan(EncodeKey(searchKey), searchValue, out key, out value);

    public bool ToPairLesserThan(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_LESSER_THAN, searchKey, searchValue, out key, out value, out _);

    public bool ToPairLesserThan(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_LESSER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the last pair not greater than the given one.</summary>
    public bool ToPairLesserOrEqual(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_LESSER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToPairLesserOrEqual(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToPairLesserOrEqual(EncodeKey(searchKey), searchValue, out key, out value);

    public bool ToPairLesserOrEqual(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_LESSER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToPairLesserOrEqual(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_LESSER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the pair equal to the given one.</summary>
    public bool ToPairEqual(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToPairEqual(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToPairEqual(EncodeKey(searchKey), searchValue, out key, out value);

    public bool ToPairEqual(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToPairEqual(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Same as <c>ToPairEqual</c>.</summary>
    public bool ToPairExact(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToPairExact(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToPairExact(EncodeKey(searchKey), searchValue, out key, out value);

    public bool ToPairExact(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToPairExact(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the first pair not less than the given one.</summary>
    public bool ToPairGreaterOrEqual(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_GREATER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToPairGreaterOrEqual(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToPairGreaterOrEqual(EncodeKey(searchKey), searchValue, out key, out value);

    public bool ToPairGreaterOrEqual(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_GREATER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    public bool ToPairGreaterOrEqual(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_GREATER_OR_EQUAL, searchKey, searchValue, out key, out value, out _);

    /// <summary>Moves to the first pair greater than the given one.</summary>
    public bool ToPairGreaterThan(ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    public bool ToPairGreaterThan(ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
        => this.ToPairGreaterThan(EncodeKey(searchKey), searchValue, out key, out value);

    public bool ToPairGreaterThan(uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    public bool ToPairGreaterThan(ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(MDBX_cursor_op.MDBX_TO_PAIR_GREATER_THAN, searchKey, searchValue, out key, out value, out _);

    /// <summary>Retrieves multiple items at once, from a table without MDBX_DUPSORT.</summary>
    /// <param name="items">
    /// The buffer for keys and values, which are stored alternately. The memory they point to is valid
    /// until the end of the transaction or the next change made by it.
    /// </param>
    /// <param name="op"><see cref="MDBX_cursor_op.MDBX_FIRST"/> or <see cref="MDBX_cursor_op.MDBX_NEXT"/>.</param>
    /// <param name="isLast">Whether there are no items left.</param>
    /// <returns>The number of key/value pairs stored into the buffer.</returns>
    public unsafe int GetBatch(Span<MDBX_val> items, MDBX_cursor_op op, out bool isLast)
    {
        fixed (MDBX_val* itemsPtr = items)
        {
            var errorCode = Native.mdbx_cursor_get_batch(this.handle, out var count, itemsPtr, (nuint)items.Length, op);

            // The cursor at the end of data is reported by MDBX_ENODATA, which is a system error code.
            var noData = (MDBX_error)(OperatingSystem.IsWindows() ? 38 : 61);

            if (errorCode == MDBX_error.MDBX_NOTFOUND || errorCode == noData)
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
    public long Estimate(MDBX_cursor_op op)
    {
        MDBX_val key = default;
        MDBX_val value = default;

        Exceptions.ThrowOnError(Native.mdbx_estimate_move(this.handle, ref key, ref value, op, out var distance));

        return distance;
    }

    /// <summary>Removes a range of items relative to the current position, which is faster than one by one.</summary>
    /// <returns>The number of removed items.</returns>
    public ulong EraseBunch(MDBX_bunch_action action)
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_bunch_delete(this.handle, action, out var affected));

        return affected;
    }

    public unsafe void Put(ReadOnlySpan<byte> key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
    {
        fixed (byte* keyPtr = key)
        fixed (byte* valPtr = value)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valSpan = new MDBX_val(valPtr, value);

            Exceptions.ThrowOnError(Native.mdbx_cursor_put(this.handle, in keySpan, ref valSpan, flags));
        }
    }

    public void Put(scoped ReadOnlySpan<char> key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(EncodeKey(key), value, flags);

    // Overloads for integer keys of tables with MDBX_INTEGERKEY, which are stored in the native byte order.

    public bool TryGet(MDBX_cursor_op op, uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value, out bool exact)
        => this.TryFindInteger(op, searchKey, searchValue, out key, out value, out exact);

    public bool TryGet(MDBX_cursor_op op, ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value, out bool exact)
        => this.TryFindInteger(op, searchKey, searchValue, out key, out value, out exact);

    public void Put(uint key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(IntegerKey.AsBytes(in key), value, flags);

    public void Put(ulong key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(IntegerKey.AsBytes(in key), value, flags);

    public void Delete(MDBX_put_flags flags = MDBX_put_flags.MDBX_CURRENT)
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_del(this.handle, flags));
    }

    public nuint Count()
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_count(this.handle, out var count));

        return count;
    }

    public void Dispose()
    {
        this.handle.Dispose();
    }

    private unsafe bool TryFindInteger<T>(MDBX_cursor_op op, T searchKey, ReadOnlySpan<byte> searchValue,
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

    private static byte[] EncodeKey(scoped ReadOnlySpan<char> key)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(key)];
        Encoding.UTF8.GetBytes(key, bytes);
        return bytes;
    }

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
