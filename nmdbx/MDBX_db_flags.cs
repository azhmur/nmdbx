namespace libmdbx;

[Flags]
public enum MDBX_db_flags : uint
{
    /** Variable length unique keys with usual byte-by-byte string comparison. */
    MDBX_DB_DEFAULTS = 0,

    /** Use reverse string comparison for keys. */
    MDBX_REVERSEKEY = 0x02,

    /** Use sorted duplicates, i.e. allow multi-values for a keys. */
    MDBX_DUPSORT = 0x04,

    /** Numeric keys in native byte order either uint32_t or uint64_t
     * (must be one of uint32_t or uint64_t, other integer types, for example,
     * signed integer or uint16_t will not work).
     * The keys must all be of the same size and must be aligned while passing as
     * arguments. */
    MDBX_INTEGERKEY = 0x08,

    /** With \ref MDBX_DUPSORT; sorted dup items have fixed size. The data values
     * must all be of the same size. */
    MDBX_DUPFIXED = 0x10,

    /** With \ref MDBX_DUPSORT and with \ref MDBX_DUPFIXED; dups are fixed size
     * like \ref MDBX_INTEGERKEY -style integers. The data values must all be of
     * the same size and must be aligned while passing as arguments. */
    MDBX_INTEGERDUP = 0x20,

    /** With \ref MDBX_DUPSORT; use reverse string comparison for data values. */
    MDBX_REVERSEDUP = 0x40,

    /** Create DB if not already existing. */
    MDBX_CREATE = 0x40000,

    /** Opens an existing table created with unknown flags.
     *
     * The `MDBX_DB_ACCEDE` flag is intend to open a existing table which
     * was created with unknown flags (\ref MDBX_REVERSEKEY, \ref MDBX_DUPSORT,
     * \ref MDBX_INTEGERKEY, \ref MDBX_DUPFIXED, \ref MDBX_INTEGERDUP and
     * \ref MDBX_REVERSEDUP).
     *
     * In such cases, instead of returning the \ref MDBX_INCOMPATIBLE error, the
     * table will be opened with flags which it was created, and then an
     * application could determine the actual flags by \ref mdbx_dbi_flags(). */
    MDBX_DB_ACCEDE = MDBX_env_flags.MDBX_ACCEDE
}
