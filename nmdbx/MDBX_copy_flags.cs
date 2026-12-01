namespace libmdbx;

/* Environment copy flags, see mdbx_env_copy() and mdbx_env_copy2fd(). */
[Flags]
public enum MDBX_copy_flags : uint
{
    MDBX_CP_DEFAULTS = 0,

    /* Copy with compactification: Omit free space from copy and renumber all
     * pages sequentially */
    MDBX_CP_COMPACT = 1u,

    /* Force to make resizable copy, i.e. dynamic size instead of fixed */
    MDBX_CP_FORCE_DYNAMIC_SIZE = 2u,

    /* Don't explicitly flush the written data to an output media */
    MDBX_CP_DONT_FLUSH = 4u,

    /* Use read transaction parking during copying MVCC-snapshot,
     * so a writer may oust the copying, which then fails. */
    MDBX_CP_THROTTLE_MVCC = 8u,

    /* Abort/dispose passed transaction after copy (for mdbx_txn_copy2fd() only) */
    MDBX_CP_DISPOSE_TXN = 16u,

    /* Enable renew/restart read transaction in case it use outdated
     * MVCC snapshot (for mdbx_txn_copy2fd() only) */
    MDBX_CP_RENEW_TXN = 32u,

    /* Silently overwrite the target file, if it exists, instead of returning an error */
    MDBX_CP_OVERWRITE = 64u,
}
