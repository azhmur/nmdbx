namespace libmdbx;

[Flags]
public enum MDBX_txn_flags : uint
{
    /** Start read-write transaction.
     *
     * Only one write transaction may be active at a time. Writes are fully
     * serialized, which guarantees that writers can never deadlock. */
    MDBX_TXN_READWRITE = 0,

    /** Start read-only transaction.
     *
     * There can be multiple read-only transactions simultaneously that do not
     * block each other and a write transactions. */
    MDBX_TXN_RDONLY = MDBX_env_flags.MDBX_RDONLY,

    /** Prepare but not start read-only transaction.
     *
     * Transaction will not be started immediately, but created transaction handle
     * will be ready for use with \ref mdbx_txn_renew(). This flag allows to
     * preallocate memory and assign a reader slot, thus avoiding these operations
     * at the next start of the transaction. */
    MDBX_TXN_RDONLY_PREPARE = MDBX_env_flags.MDBX_RDONLY | MDBX_env_flags.MDBX_NOMEMINIT,

    /** Do not block when starting a write transaction. */
    MDBX_TXN_TRY = 0x10000000,

    /** Do not weakening durability for a transaction but using mode of the environment. */
    MDBX_TXN_NOWEAKING = 0,

    /** Exactly the same as \ref MDBX_NOMETASYNC,
     * but for this transaction only. */
    MDBX_TXN_NOMETASYNC = MDBX_env_flags.MDBX_NOMETASYNC,

    /** Exactly the same as \ref MDBX_SAFE_NOSYNC,
     * but for this transaction only. */
    MDBX_TXN_NOSYNC = MDBX_env_flags.MDBX_SAFE_NOSYNC,

    /* Transaction state flags ---------------------------------------------- */

    /** Transaction is invalid.
     * \note Transaction state flag. Returned from \ref mdbx_txn_flags()
     * but can't be used with \ref mdbx_txn_begin(). */
    MDBX_TXN_INVALID = unchecked((uint)int.MinValue),

    /** Transaction is finished or never began.
     * \note This is a transaction state flag. Returned from \ref mdbx_txn_flags()
     * but can't be used with \ref mdbx_txn_begin(). */
    MDBX_TXN_FINISHED = 0x01,

    /** Transaction is unusable after an error.
     * \note This is a transaction state flag. Returned from \ref mdbx_txn_flags()
     * but can't be used with \ref mdbx_txn_begin(). */
    MDBX_TXN_ERROR = 0x02,

    /** Transaction must write, even if dirty list is empty.
     * \note This is a transaction state flag. Returned from \ref mdbx_txn_flags()
     * but can't be used with \ref mdbx_txn_begin(). */
    MDBX_TXN_DIRTY = 0x04,

    /** Transaction or a parent has spilled pages.
     * \note This is a transaction state flag. Returned from \ref mdbx_txn_flags()
     * but can't be used with \ref mdbx_txn_begin(). */
    MDBX_TXN_SPILLS = 0x08,

    /** Transaction has a nested child transaction.
     * \note This is a transaction state flag. Returned from \ref mdbx_txn_flags()
     * but can't be used with \ref mdbx_txn_begin(). */
    MDBX_TXN_HAS_CHILD = 0x10,

    /** Transaction is parked by \ref mdbx_txn_park().
     * \note This is a transaction state flag. Returned from \ref mdbx_txn_flags()
     * but can't be used with \ref mdbx_txn_begin(). */
    MDBX_TXN_PARKED = 0x20,

    /** Transaction is parked by \ref mdbx_txn_park() with `autounpark=true`,
     * and therefore it can be used without explicitly calling
     * \ref mdbx_txn_unpark() first.
     * \note This is a transaction state flag. Returned from \ref mdbx_txn_flags()
     * but can't be used with \ref mdbx_txn_begin(). */
    MDBX_TXN_AUTOUNPARK = 0x40,

    /** The transaction was blocked using the \ref mdbx_txn_park() function,
     * and then ousted by a write transaction because
     * this transaction was interfered with garbage recycling.
     * \note This is a transaction state flag. Returned from \ref mdbx_txn_flags()
     * but can't be used with \ref mdbx_txn_begin(). */
    MDBX_TXN_OUSTED = 0x80,

    /** Most operations on the transaction are currently illegal.
     * \note This is a transaction state flag. Returned from \ref mdbx_txn_flags()
     * but can't be used with \ref mdbx_txn_begin(). */
    MDBX_TXN_BLOCKED = MDBX_TXN_FINISHED | MDBX_TXN_ERROR | MDBX_TXN_HAS_CHILD | MDBX_TXN_PARKED
}
