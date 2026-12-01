namespace libmdbx;

/// <summary>
/// The handle of a key-value map (table), same as <c>mdbx::map_handle</c> of the C++ API.
/// Returned by <see cref="Txn.OpenMap(string?, KeyMode, ValueMode)"/> and <see cref="Txn.CreateMap(string?, KeyMode, ValueMode)"/>.
/// </summary>
/// <remarks>
/// Use the handle only with transactions and cursors from the open <see cref="Env"/> that supplied it.
/// Open the map again after reopening the database. Equality compares the numeric DBI, so handles from
/// different environments can compare equal and refer to different maps.
/// </remarks>
/// <param name="Dbi">The DBI of the C API.</param>
public readonly record struct MapHandle(uint Dbi);

/// <summary>
/// The flags and the state of a map, same as <c>mdbx::map_handle::info</c> of the C++ API.
/// Returned by <see cref="Txn.GetMapFlags"/>.
/// </summary>
/// <param name="Flags">The flags the map was created with.</param>
/// <param name="State">The state of the map handle in the transaction.</param>
public readonly record struct MapInfo(MDBX_db_flags Flags, MDBX_dbi_state State)
{
    /// <summary>The kind of keys of the map.</summary>
    public KeyMode KeyMode => (KeyMode)(this.Flags & (MDBX_db_flags.MDBX_REVERSEKEY | MDBX_db_flags.MDBX_INTEGERKEY));

    /// <summary>The kind of values of the map.</summary>
    public ValueMode ValueMode => (ValueMode)(this.Flags & (MDBX_db_flags.MDBX_DUPSORT | MDBX_db_flags.MDBX_REVERSEDUP
        | MDBX_db_flags.MDBX_DUPFIXED | MDBX_db_flags.MDBX_INTEGERDUP));
}

/// <summary>The kind of keys of a map, same as <c>mdbx::key_mode</c> of the C++ API.</summary>
public enum KeyMode : uint
{
    /// <summary>Variable length keys with byte-by-byte lexicographic comparison.</summary>
    Usual = MDBX_db_flags.MDBX_DB_DEFAULTS,

    /// <summary>Variable length keys with byte-by-byte lexicographic comparison in reverse order.</summary>
    Reverse = MDBX_db_flags.MDBX_REVERSEKEY,

    /// <summary>Keys are 32-bit or 64-bit unsigned integers in native byte order.</summary>
    Ordinal = MDBX_db_flags.MDBX_INTEGERKEY,
}

/// <summary>The kind of values of a map, same as <c>mdbx::value_mode</c> of the C++ API.</summary>
public enum ValueMode : uint
{
    /// <summary>A single value for each key.</summary>
    Single = MDBX_db_flags.MDBX_DB_DEFAULTS,

    /// <summary>Multiple sorted values for each key.</summary>
    Multi = MDBX_db_flags.MDBX_DUPSORT,

    /// <summary>Multiple values for each key, sorted in reverse order.</summary>
    MultiReverse = MDBX_db_flags.MDBX_DUPSORT | MDBX_db_flags.MDBX_REVERSEDUP,

    /// <summary>Multiple sorted values of the same length for each key.</summary>
    MultiSamelength = MDBX_db_flags.MDBX_DUPSORT | MDBX_db_flags.MDBX_DUPFIXED,

    /// <summary>Multiple values for each key, which are 32-bit or 64-bit unsigned integers in native byte order.</summary>
    MultiOrdinal = MDBX_db_flags.MDBX_DUPSORT | MDBX_db_flags.MDBX_DUPFIXED | MDBX_db_flags.MDBX_INTEGERDUP,

    /// <summary>Multiple values of the same length for each key, sorted in reverse order.</summary>
    MultiReverseSamelength = MDBX_db_flags.MDBX_DUPSORT | MDBX_db_flags.MDBX_REVERSEDUP | MDBX_db_flags.MDBX_DUPFIXED,
}
