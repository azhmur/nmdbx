using System.Runtime.InteropServices;

namespace libmdbx;

/** \brief Information about the transaction
 * \see mdbx_txn_info */
[StructLayout(LayoutKind.Sequential)]
public struct MDBX_txn_info
{
    /** The ID of the transaction. For a READ-ONLY transaction, this corresponds
        to the snapshot being read. */
    public ulong txn_id;

    /** For READ-ONLY transaction: the lag from a recent MVCC-snapshot, i.e. the
       number of committed transaction since read transaction started.
       For WRITE transaction (provided if `scan_rlt=true`): the lag of the oldest
       reader from current transaction (i.e. at least 1 if any reader running). */
    public ulong txn_reader_lag;

    /** Used space by this transaction, i.e. corresponding to the last used
     * database page. */
    public ulong txn_space_used;

    /** Current size of database file. */
    public ulong txn_space_limit_soft;

    /** Upper bound for size the database file, i.e. the value `size_upper`
       argument of the appropriate call of \ref mdbx_env_set_geometry(). */
    public ulong txn_space_limit_hard;

    /** For READ-ONLY transaction: The total size of the database pages that were
       retired by committed write transactions after the reader's MVCC-snapshot,
       i.e. the space which would be freed after the Reader releases the
       MVCC-snapshot for reuse by completion read transaction.
       For WRITE transaction: The summarized size of the database pages that were
       retired for now due Copy-On-Write during this transaction. */
    public ulong txn_space_retired;

    /** For READ-ONLY transaction: the space available for writer(s) and that
       must be exhausted for reason to call the Handle-Slow-Readers callback for
       this read transaction.
       For WRITE transaction: the space inside transaction
       that left to `MDBX_TXN_FULL` error. */
    public ulong txn_space_leftover;

    /** For READ-ONLY transaction (provided if `scan_rlt=true`): The space that
       actually become available for reuse when only this transaction will be
       finished.
       For WRITE transaction: The summarized size of the dirty database
       pages that generated during this transaction. */
    public ulong txn_space_dirty;

    /** Number of page get operations within this transaction
       if corresponding statistics enabled via \ref MDBX_ENABLE_PGET_STAT build option. */
    public ulong txn_pget;

    public override readonly string ToString()
    {
        return @$"txn_id: {txn_id}
txn_reader_lag: {txn_reader_lag}
txn_space_used: {txn_space_used}
txn_space_limit_soft: {txn_space_limit_soft}
txn_space_limit_hard: {txn_space_limit_hard}
txn_space_retired: {txn_space_retired}
txn_space_leftover: {txn_space_leftover}
txn_space_dirty: {txn_space_dirty}
txn_pget: {txn_pget}";
    }
}
