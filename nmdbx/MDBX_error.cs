using System;
using System.Collections.Generic;
using System.Text;

namespace libmdbx;

public enum MDBX_error : int
{
    /** Successful result */
    MDBX_SUCCESS = 0,

    /** Alias for \ref MDBX_SUCCESS */
    MDBX_RESULT_FALSE = MDBX_SUCCESS,

    /** Successful result with special meaning or a flag */
    MDBX_RESULT_TRUE = -1,

    /** key/data pair already exists */
    MDBX_KEYEXIST = -30799,

    /** The first LMDB-compatible defined error code */
    MDBX_FIRST_LMDB_ERRCODE = MDBX_KEYEXIST,

    /** key/data pair not found (EOF) */
    MDBX_NOTFOUND = -30798,

    /** Requested page not found - this usually indicates corruption */
    MDBX_PAGE_NOTFOUND = -30797,

    /** Database is corrupted (page was wrong type and so on) */
    MDBX_CORRUPTED = -30796,

    /** Environment had fatal error,
     * i.e. update of meta page failed and so on. */
    MDBX_PANIC = -30795,

    /** DB file version mismatch with libmdbx */
    MDBX_VERSION_MISMATCH = -30794,

    /** File is not a valid MDBX file */
    MDBX_INVALID = -30793,

    /** Environment mapsize reached */
    MDBX_MAP_FULL = -30792,

    /** Environment maxdbs reached */
    MDBX_DBS_FULL = -30791,

    /** Environment maxreaders reached */
    MDBX_READERS_FULL = -30790,

    /** Transaction has too many dirty pages, i.e transaction too big */
    MDBX_TXN_FULL = -30788,

    /** Cursor stack too deep - this usually indicates corruption,
     * i.e branch-pages loop */
    MDBX_CURSOR_FULL = -30787,

    /** Page has not enough space - internal error */
    MDBX_PAGE_FULL = -30786,

    /** Database engine was unable to extend mapping, e.g. since address space
     * is unavailable or busy. This can mean:
     *  - Database size extended by other process beyond to environment mapsize
     *    and engine was unable to extend mapping while starting read
     *    transaction. Environment should be reopened to continue.
     *  - Engine was unable to extend mapping during write transaction
     *    or explicit call of \ref mdbx_env_set_geometry(). */
    MDBX_UNABLE_EXTEND_MAPSIZE = -30785,

    /** Environment or table is not compatible with the requested operation
     * or the specified flags. This can mean:
     *  - The operation expects an \ref MDBX_DUPSORT / \ref MDBX_DUPFIXED
     *    table.
     *  - Opening a named DB when the unnamed DB has \ref MDBX_DUPSORT /
     *    \ref MDBX_INTEGERKEY.
     *  - Accessing a data record as a named table, or vice versa.
     *  - The table was dropped and recreated with different flags. */
    MDBX_INCOMPATIBLE = -30784,

    /** Reader locktable slot was unexpectly reused or cleared by an enemy thread */
    MDBX_BAD_RSLOT = -30783,

    /** Transaction is not valid for requested operation,
     * e.g. had errored and be must aborted, has a child/nested transaction,
     * or is invalid */
    MDBX_BAD_TXN = -30782,

    /** Invalid size or alignment of key or data for target table,
     * either invalid table name */
    MDBX_BAD_VALSIZE = -30781,

    /** The specified DBI-handle is invalid
     * or changed by another thread/transaction */
    MDBX_BAD_DBI = -30780,

    /** Unexpected internal error, transaction should be aborted */
    MDBX_PROBLEM = -30779,

    /** The last LMDB-compatible defined error code */
    MDBX_LAST_LMDB_ERRCODE = MDBX_PROBLEM,

    /** Another write transaction is running or environment is already used while
     * opening with \ref MDBX_EXCLUSIVE flag */
    MDBX_BUSY = -30778,

    /** The first of MDBX-added error codes */
    MDBX_FIRST_ADDED_ERRCODE = MDBX_BUSY,

    /** The specified key has more than one associated value */
    MDBX_EMULTIVAL = -30421,

    /** Bad signature of a runtime object(s), this can mean:
     *  - memory corruption or double-free;
     *  - ABI version mismatch (rare case); */
    MDBX_EBADSIGN = -30420,

    /** Database should be recovered, but this could NOT be done for now
     * since it opened in read-only mode */
    MDBX_WANNA_RECOVERY = -30419,

    /** The given key value is mismatched to the current cursor position */
    MDBX_EKEYMISMATCH = -30418,

    /** Database is too large for current system,
     * e.g. could NOT be mapped into RAM. */
    MDBX_TOO_LARGE = -30417,

    /** A thread has attempted to use a not owned object,
     * e.g. a transaction that started by another thread */
    MDBX_THREAD_MISMATCH = -30416,

    /** Overlapping read and write transactions for the current thread */
    MDBX_TXN_OVERLAPPING = -30415,

    /** An internal error returned if there is a shortage of available pages when updating the GC.
     *  It is used as an auxiliary tool for debugging.
     * \note From the user's point of view, it is semantically equivalent to \ref MDBX_PROBLEM. */
    MDBX_BACKLOG_DEPLETED = -30414,

    /** Alternative/Duplicate LCK-file is exists and should be removed manually */
    MDBX_DUPLICATED_LCK = -30413,

    /** Some cursors and/or other resources should be closed before table or
     *  corresponding DBI-handle could be (re)used and/or closed. */
    MDBX_DANGLING_DBI = -30412,

    /** The parked read transaction was outed for the sake of
     * recycling old MVCC snapshots. */
    MDBX_OUSTED = -30411,

    /** MVCC snapshot used by parked transaction was bygone. */
    MDBX_MVCC_RETARDED = -30410,

    /** An operation cannot continue because a lagging reader is interfering
     *  with the reclaiming of GC and old MVCC-snapshots. */
    MDBX_LAGGARD_READER = -30409,

    /* The last of MDBX-added error codes */
    MDBX_LAST_ADDED_ERRCODE = MDBX_LAGGARD_READER,
}
