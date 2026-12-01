namespace libmdbx;

/// <summary>The cursor operations, same as <c>mdbx::cursor::move_operation</c> of the C++ API.</summary>
public enum MoveOperation
{
    First = MDBX_cursor_op.MDBX_FIRST,
    Last = MDBX_cursor_op.MDBX_LAST,
    Next = MDBX_cursor_op.MDBX_NEXT,
    Previous = MDBX_cursor_op.MDBX_PREV,
    GetCurrent = MDBX_cursor_op.MDBX_GET_CURRENT,

    MultiPrevkeyLastvalue = MDBX_cursor_op.MDBX_PREV_NODUP,
    MultiCurrentkeyFirstvalue = MDBX_cursor_op.MDBX_FIRST_DUP,
    MultiCurrentkeyPrevvalue = MDBX_cursor_op.MDBX_PREV_DUP,
    MultiCurrentkeyNextvalue = MDBX_cursor_op.MDBX_NEXT_DUP,
    MultiCurrentkeyLastvalue = MDBX_cursor_op.MDBX_LAST_DUP,
    MultiNextkeyFirstvalue = MDBX_cursor_op.MDBX_NEXT_NODUP,

    MultiFindPair = MDBX_cursor_op.MDBX_GET_BOTH,
    MultiExactkeyLowerboundvalue = MDBX_cursor_op.MDBX_GET_BOTH_RANGE,

    SeekKey = MDBX_cursor_op.MDBX_SET,
    KeyExact = MDBX_cursor_op.MDBX_SET_KEY,
    KeyLowerbound = MDBX_cursor_op.MDBX_SET_RANGE,

    // These two have no counterpart in the C++ API.
    SetLowerbound = MDBX_cursor_op.MDBX_SET_LOWERBOUND,
    SetUpperbound = MDBX_cursor_op.MDBX_SET_UPPERBOUND,

    KeyLesserThan = MDBX_cursor_op.MDBX_TO_KEY_LESSER_THAN,
    KeyLesserOrEqual = MDBX_cursor_op.MDBX_TO_KEY_LESSER_OR_EQUAL,
    KeyEqual = MDBX_cursor_op.MDBX_TO_KEY_EQUAL,
    KeyGreaterOrEqual = MDBX_cursor_op.MDBX_TO_KEY_GREATER_OR_EQUAL,
    KeyGreaterThan = MDBX_cursor_op.MDBX_TO_KEY_GREATER_THAN,

    MultiExactkeyValueLesserThan = MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN,
    MultiExactkeyValueLesserOrEqual = MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_LESSER_OR_EQUAL,
    MultiExactkeyValueEqual = MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_EQUAL,
    MultiExactkeyValueGreaterOrEqual = MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL,
    MultiExactkeyValueGreater = MDBX_cursor_op.MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN,

    PairLesserThan = MDBX_cursor_op.MDBX_TO_PAIR_LESSER_THAN,
    PairLesserOrEqual = MDBX_cursor_op.MDBX_TO_PAIR_LESSER_OR_EQUAL,
    PairEqual = MDBX_cursor_op.MDBX_TO_PAIR_EQUAL,
    PairGreaterOrEqual = MDBX_cursor_op.MDBX_TO_PAIR_GREATER_OR_EQUAL,
    PairGreaterThan = MDBX_cursor_op.MDBX_TO_PAIR_GREATER_THAN,

    BatchSamelength = MDBX_cursor_op.MDBX_GET_MULTIPLE,
    BatchSamelengthNext = MDBX_cursor_op.MDBX_NEXT_MULTIPLE,
    BatchSamelengthPrevious = MDBX_cursor_op.MDBX_PREV_MULTIPLE,
    SeekAndBatchSamelength = MDBX_cursor_op.MDBX_SEEK_AND_GET_MULTIPLE,
}

/// <summary>The scope of items removed by <see cref="Cursor.EraseBunch"/>, same as <c>mdbx::cursor::bunch_delete</c>.</summary>
public enum BunchDelete
{
    DeleteCurrentValue = MDBX_bunch_action.MDBX_DELETE_CURRENT_VALUE,
    DeleteCurrentMultivalBeforeExcluding = MDBX_bunch_action.MDBX_DELETE_CURRENT_MULTIVAL_BEFORE_EXCLUDING,
    DeleteCurrentMultivalBeforeIncluding = MDBX_bunch_action.MDBX_DELETE_CURRENT_MULTIVAL_BEFORE_INCLUDING,
    DeleteCurrentMultivalAfterIncluding = MDBX_bunch_action.MDBX_DELETE_CURRENT_MULTIVAL_AFTER_INCLUDING,
    DeleteCurrentMultivalAfterExcluding = MDBX_bunch_action.MDBX_DELETE_CURRENT_MULTIVAL_AFTER_EXCLUDING,
    DeleteCurrentMultivalAll = MDBX_bunch_action.MDBX_DELETE_CURRENT_MULTIVAL_ALL,
    DeleteBeforeExcluding = MDBX_bunch_action.MDBX_DELETE_BEFORE_EXCLUDING,
    DeleteBeforeIncluding = MDBX_bunch_action.MDBX_DELETE_BEFORE_INCLUDING,
    DeleteAfterIncluding = MDBX_bunch_action.MDBX_DELETE_AFTER_INCLUDING,
    DeleteAfterExcluding = MDBX_bunch_action.MDBX_DELETE_AFTER_EXCLUDING,
    DeleteWhole = MDBX_bunch_action.MDBX_DELETE_WHOLE,
}

/// <summary>The mode of a write, same as <c>mdbx::put_mode</c> of the C++ API.</summary>
public enum PutMode : uint
{
    /// <summary>Insert only unique keys.</summary>
    InsertUnique = MDBX_put_flags.MDBX_NOOVERWRITE,

    /// <summary>Insert or update.</summary>
    Upsert = MDBX_put_flags.MDBX_UPSERT,

    /// <summary>Update existing, don't insert new.</summary>
    Update = MDBX_put_flags.MDBX_CURRENT,
}
