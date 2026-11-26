namespace libmdbx;

/** \brief Cursor operations
 * This is the set of all operations for retrieving data using a cursor.
 * \see mdbx_cursor_get() */
public enum MDBX_cursor_op
{
    /** Position at first key/data item */
    MDBX_FIRST,

    /** \ref MDBX_DUPSORT -only: Position at first data item of current key. */
    MDBX_FIRST_DUP,

    /** \ref MDBX_DUPSORT -only: Position at key/data pair. */
    MDBX_GET_BOTH,

    /** \ref MDBX_DUPSORT -only: Position at given key and at first data greater
     * than or equal to specified data. */
    MDBX_GET_BOTH_RANGE,

    /** Return key/data at current cursor position */
    MDBX_GET_CURRENT,

    /** \ref MDBX_DUPFIXED -only: Return up to a page of duplicate data items
     * from current cursor position. Move cursor to prepare
     * for \ref MDBX_NEXT_MULTIPLE. \see MDBX_SEEK_AND_GET_MULTIPLE */
    MDBX_GET_MULTIPLE,

    /** Position at last key/data item */
    MDBX_LAST,

    /** \ref MDBX_DUPSORT -only: Position at last data item of current key. */
    MDBX_LAST_DUP,

    /** Position at next data item */
    MDBX_NEXT,

    /** \ref MDBX_DUPSORT -only: Position at next data item of current key. */
    MDBX_NEXT_DUP,

    /** \ref MDBX_DUPFIXED -only: Return up to a page of duplicate data items
     * from next cursor position. Move cursor to prepare for `MDBX_NEXT_MULTIPLE`.
     * \see MDBX_SEEK_AND_GET_MULTIPLE \see MDBX_GET_MULTIPLE */
    MDBX_NEXT_MULTIPLE,

    /** Position at first data item of next key */
    MDBX_NEXT_NODUP,

    /** Position at previous data item */
    MDBX_PREV,

    /** \ref MDBX_DUPSORT -only: Position at previous data item of current key. */
    MDBX_PREV_DUP,

    /** Position at last data item of previous key */
    MDBX_PREV_NODUP,

    /** Position at specified key */
    MDBX_SET,

    /** Position at specified key, return both key and data */
    MDBX_SET_KEY,

    /** Position at first key greater than or equal to specified key. */
    MDBX_SET_RANGE,

    /** \ref MDBX_DUPFIXED -only: Position at previous page and return up to
     * a page of duplicate data items.
     * \see MDBX_SEEK_AND_GET_MULTIPLE \see MDBX_GET_MULTIPLE */
    MDBX_PREV_MULTIPLE,

    /** Positions cursor at first key-value pair greater than or equal to
     * specified, return both key and data, and the return code depends on whether
     * a exact match.
     *
     * For non DUPSORT-ed collections this work the same to \ref MDBX_SET_RANGE,
     * but returns \ref MDBX_SUCCESS if key found exactly or
     * \ref MDBX_RESULT_TRUE if greater key was found.
     *
     * For DUPSORT-ed a data value is taken into account for duplicates,
     * i.e. for a pairs/tuples of a key and an each data value of duplicates.
     * Returns \ref MDBX_SUCCESS if key-value pair found exactly or
     * \ref MDBX_RESULT_TRUE if the next pair was returned. */
    MDBX_SET_LOWERBOUND,

    /** Positions cursor at first key-value pair greater than specified,
     * return both key and data, and the return code depends on whether a
     * upper-bound was found.
     *
     * For non DUPSORT-ed collections this work like \ref MDBX_SET_RANGE,
     * but returns \ref MDBX_SUCCESS if the greater key was found or
     * \ref MDBX_NOTFOUND otherwise.
     *
     * For DUPSORT-ed a data value is taken into account for duplicates,
     * i.e. for a pairs/tuples of a key and an each data value of duplicates.
     * Returns \ref MDBX_SUCCESS if the greater pair was returned or
     * \ref MDBX_NOTFOUND otherwise. */
    MDBX_SET_UPPERBOUND,

    /** Doubtless cursor positioning at a specified key. */
    MDBX_TO_KEY_LESSER_THAN,
    MDBX_TO_KEY_LESSER_OR_EQUAL /** \copydoc MDBX_TO_KEY_LESSER_THAN */,
    MDBX_TO_KEY_EQUAL /** \copydoc MDBX_TO_KEY_LESSER_THAN */,
    MDBX_TO_KEY_GREATER_OR_EQUAL /** \copydoc MDBX_TO_KEY_LESSER_THAN */,
    MDBX_TO_KEY_GREATER_THAN /** \copydoc MDBX_TO_KEY_LESSER_THAN */,

    /** Doubtless cursor positioning at a specified key-value pair
     * for dupsort/multi-value hives. */
    MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN,
    MDBX_TO_EXACT_KEY_VALUE_LESSER_OR_EQUAL /** \copydoc MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN */,
    MDBX_TO_EXACT_KEY_VALUE_EQUAL /** \copydoc MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN */,
    MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL /** \copydoc MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN */,
    MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN /** \copydoc MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN */,

    /** Doubtless cursor positioning at a specified key-value pair
     * for dupsort/multi-value hives. */
    MDBX_TO_PAIR_LESSER_THAN,
    MDBX_TO_PAIR_LESSER_OR_EQUAL /** \copydoc MDBX_TO_PAIR_LESSER_THAN */,
    MDBX_TO_PAIR_EQUAL /** \copydoc MDBX_TO_PAIR_LESSER_THAN */,
    MDBX_TO_PAIR_GREATER_OR_EQUAL /** \copydoc MDBX_TO_PAIR_LESSER_THAN */,
    MDBX_TO_PAIR_GREATER_THAN /** \copydoc MDBX_TO_PAIR_LESSER_THAN */,

    /** \ref MDBX_DUPFIXED -only: Seek to given key and return up to a page of
     * duplicate data items from current cursor position. Move cursor to prepare
     * for \ref MDBX_NEXT_MULTIPLE. \see MDBX_GET_MULTIPLE */
    MDBX_SEEK_AND_GET_MULTIPLE
}
