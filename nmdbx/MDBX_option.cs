using System;
using System.Collections.Generic;
using System.Text;

namespace libmdbx;

public enum MDBX_option
{
    /** \brief Controls the maximum number of named tables for the environment.
     *
     * \details By default only unnamed key-value table could used and
     * appropriate value should set by `MDBX_opt_max_db` to using any more named
     * table(s). To reduce overhead, use the minimum sufficient value. This option
     * may only set after \ref mdbx_env_create() and before \ref mdbx_env_open().
     *
     * \see mdbx_env_set_maxdbs() \see mdbx_env_get_maxdbs() */
    MDBX_opt_max_db,

    /** \brief Defines the maximum number of threads/reader slots
     * for all processes interacting with the database.
     *
     * \details This defines the number of slots in the lock table that is used to
     * track readers in the environment. The default is about 100 for 4K
     * system page size. Starting a read-only transaction normally ties a lock
     * table slot to the current thread until the environment closes or the thread
     * exits. If \ref MDBX_NOSTICKYTHREADS is in use, \ref mdbx_txn_begin()
     * instead ties the slot to the \ref MDBX_txn object until it or the \ref
     * MDBX_env object is destroyed. This option may only set after \ref
     * mdbx_env_create() and before \ref mdbx_env_open(), and has an effect only
     * when the database is opened by the first process interacts with the
     * database.
     *
     * \see mdbx_env_set_maxreaders() \see mdbx_env_get_maxreaders() */
    MDBX_opt_max_readers,

    /** \brief Controls interprocess/shared threshold to force flush the data
     * buffers to disk, if \ref MDBX_SAFE_NOSYNC is used.
     *
     * \see mdbx_env_set_syncbytes() \see mdbx_env_get_syncbytes() */
    MDBX_opt_sync_bytes,

    /** \brief Controls interprocess/shared relative period since the last
     * unsteady commit to force flush the data buffers to disk,
     * if \ref MDBX_SAFE_NOSYNC is used.
     * \see mdbx_env_set_syncperiod() \see mdbx_env_get_syncperiod() */
    MDBX_opt_sync_period,

    /** \brief Controls the in-process limit to grow a list of reclaimed/recycled
     * page's numbers for finding a sequence of contiguous pages for large data
     * items.
     * \see MDBX_opt_gc_time_limit
     *
     * \details A long values requires allocation of contiguous database pages.
     * To find such sequences, it may be necessary to accumulate very large lists,
     * especially when placing very long values (more than a megabyte) in a large
     * databases (several tens of gigabytes), which is much expensive in extreme
     * cases. This threshold allows you to avoid such costs by allocating new
     * pages at the end of the database (with its possible growth on disk),
     * instead of further accumulating/reclaiming Garbage Collection records.
     *
     * On the other hand, too small threshold will lead to unreasonable database
     * growth, or/and to the inability of put long values.
     *
     * The `MDBX_opt_rp_augment_limit` controls described limit for the current process.
     * By default, this limit is dynamically adjusted to 1/3 of the number of pages corresponding
     * to the current size of a database, which is usually sufficient for most cases. */
    MDBX_opt_rp_augment_limit,

    /** \brief Controls the in-process limit to grow a cache of dirty
     * pages for reuse in the current transaction.
     *
     * \details A `dirty page` refers to a page that has been updated in memory
     * only, the changes to a dirty page are not yet stored on disk.
     * To reduce overhead, it is reasonable to release not all such pages
     * immediately, but to leave some ones in cache for reuse in the current
     * transaction.
     *
     * The `MDBX_opt_loose_limit` allows you to set a limit for such cache inside
     * the current process. Should be in the range 0..255, default is 64. */
    MDBX_opt_loose_limit,

    /** \brief Controls the in-process limit of a pre-allocated memory items
     * for dirty pages.
     *
     * \details A `dirty page` refers to a page that has been updated in memory
     * only, the changes to a dirty page are not yet stored on disk.
     * Without \ref MDBX_WRITEMAP dirty pages are allocated from memory and
     * released when a transaction is committed. To reduce overhead, it is
     * reasonable to release not all ones, but to leave some allocations in
     * reserve for reuse in the next transaction(s).
     *
     * The `MDBX_opt_dp_reserve_limit` allows you to set a limit for such reserve
     * inside the current process. Default is 1024. */
    MDBX_opt_dp_reserve_limit,

    /** \brief Controls the in-process limit of dirty pages
     * for a write transaction.
     *
     * \details A `dirty page` refers to a page that has been updated in memory
     * only, the changes to a dirty page are not yet stored on disk.
     * Without \ref MDBX_WRITEMAP dirty pages are allocated from memory and will
     * be busy until are written to disk. Therefore for a large transactions is
     * reasonable to limit dirty pages collecting above an some threshold but
     * spill to disk instead.
     *
     * The `MDBX_opt_txn_dp_limit` controls described threshold for the current
     * process. Default is 1/42 of the sum of whole and currently available RAM
     * size, which the same ones are reported by \ref mdbx_get_sysraminfo(). */
    MDBX_opt_txn_dp_limit,

    /** \brief Controls the in-process initial allocation size for dirty pages
     * list of a write transaction. Default is 1024. */
    MDBX_opt_txn_dp_initial,

    /** \brief Controls the in-process how maximal part of the dirty pages may be
     * spilled when necessary.
     *
     * \details The `MDBX_opt_spill_max_denominator` defines the denominator for
     * limiting from the top for part of the current dirty pages may be spilled
     * when the free room for a new dirty pages (i.e. distance to the
     * `MDBX_opt_txn_dp_limit` threshold) is not enough to perform requested
     * operation.
     * Exactly `max_pages_to_spill = dirty_pages - dirty_pages / N`,
     * where `N` is the value set by `MDBX_opt_spill_max_denominator`.
     *
     * Should be in the range 0..255, where zero means no limit, i.e. all dirty
     * pages could be spilled. Default is 8, i.e. no more than 7/8 of the current
     * dirty pages may be spilled when reached the condition described above. */
    MDBX_opt_spill_max_denominator,

    /** \brief Controls the in-process how minimal part of the dirty pages should
     * be spilled when necessary.
     *
     * \details The `MDBX_opt_spill_min_denominator` defines the denominator for
     * limiting from the bottom for part of the current dirty pages should be
     * spilled when the free room for a new dirty pages (i.e. distance to the
     * `MDBX_opt_txn_dp_limit` threshold) is not enough to perform requested
     * operation.
     * Exactly `min_pages_to_spill = dirty_pages / N`,
     * where `N` is the value set by `MDBX_opt_spill_min_denominator`.
     *
     * Should be in the range 0..255, where zero means no restriction at the
     * bottom. Default is 8, i.e. at least the 1/8 of the current dirty pages
     * should be spilled when reached the condition described above. */
    MDBX_opt_spill_min_denominator,

    /** \brief Controls the in-process how much of the parent transaction dirty
     * pages will be spilled while start each child transaction.
     *
     * \details The `MDBX_opt_spill_parent4child_denominator` defines the
     * denominator to determine how much of parent transaction dirty pages will be
     * spilled explicitly while start each child transaction.
     * Exactly `pages_to_spill = dirty_pages / N`,
     * where `N` is the value set by `MDBX_opt_spill_parent4child_denominator`.
     *
     * For a stack of nested transactions each dirty page could be spilled only
     * once, and parent's dirty pages couldn't be spilled while child
     * transaction(s) are running. Therefore a child transaction could reach
     * \ref MDBX_TXN_FULL when parent(s) transaction has  spilled too less (and
     * child reach the limit of dirty pages), either when parent(s) has spilled
     * too more (since child can't spill already spilled pages). So there is no
     * universal golden ratio.
     *
     * Should be in the range 0..255, where zero means no explicit spilling will
     * be performed during starting nested transactions.
     * Default is 0, i.e. by default no spilling performed during starting nested
     * transactions, that correspond historically behaviour. */
    MDBX_opt_spill_parent4child_denominator,

    /** \brief Controls the in-process threshold of semi-empty pages merge.
     * \details This option controls the in-process threshold of minimum page
     * fill, as used space of percentage of a page. Neighbour pages emptier than
     * this value are candidates for merging. The threshold value is specified
     * in 1/65536 points of a whole page, which is equivalent to the 16-dot-16
     * fixed point format.
     * The specified value must be in the range from 12.5% (almost empty page)
     * to 50% (half empty page) which corresponds to the range from 8192 and
     * to 32768 in units respectively.
     * \see MDBX_opt_prefer_waf_insteadof_balance */
    MDBX_opt_merge_threshold,

    /** \brief Controls the choosing between use write-through disk writes and
     * usual ones with followed flush by the `fdatasync()` syscall.
     * \details Depending on the operating system, storage subsystem
     * characteristics and the use case, higher performance can be achieved by
     * either using write-through or a serie of usual/lazy writes followed by
     * the flush-to-disk.
     *
     * Basically for N chunks the latency/cost of write-through is:
     *  latency = N * (emit_cost + round-trip-to-storage + storage-execution);
     * And for serie of lazy writes with flush is:
     *  latency = N * (emit_cost + storage-execution) + flush_cost + round-trip-to-storage.
     *
     * So, for large N and/or noteable round-trip-to-storage the write+flush
     * approach is win. But for small N and/or near-zero NVMe-like latency
     * the write-through is better.
     *
     * To solve this issue libmdbx provide `MDBX_opt_writethrough_threshold`:
     *  - when N described above less or equal specified threshold,
     *    a write-through approach will be used;
     *  - otherwise, when N great than specified threshold,
     *    a write-and-flush approach will be used.
     *
     * \note MDBX_opt_writethrough_threshold affects only \ref MDBX_SYNC_DURABLE
     * mode without \ref MDBX_WRITEMAP, and not supported on Windows.
     * On Windows a write-through is used always but \ref MDBX_NOMETASYNC could
     * be used for switching to write-and-flush. */
    MDBX_opt_writethrough_threshold,

    /** \brief Controls prevention of page-faults of reclaimed and allocated pages
     * in the \ref MDBX_WRITEMAP mode by clearing ones through file handle before
     * touching. */
    MDBX_opt_prefault_write_enable,

    /** \brief Controls the in-process spending time limit of searching consecutive pages inside GC.
     * \see MDBX_opt_rp_augment_limit
     *
     * \details Sets the time limit in 1/65536 fractions of a second that can be spent during a writing transaction
     * searching for page sequences inside GC/freelist after reaching the limit set by the \ref MDBX_opt_rp_augment_limit
     * option. Time control is not performed when searching/allocating single pages and allocating pages to the needs of
     * the GC (when updating the GC during transaction commit).
     *
     * The set time limit is calculated according to the "wall clock" and is controlled within a transaction, inherited
     * for nested transactions and accumulated in a parent when ones are finished. Time control is performed only when the
     * limit set by the \ref MDBX_opt_rp_augment_limit option is reached. This allows you to flexibly control the behavior
     * using both options.
     *
     * By default, the limit is set to 0, which immediately stops the GC search when \ref MDBX_opt_rp_augment_limit is
     * reached in the internal state of the transaction and corresponds to the behavior until the `MDBX_opt_gc_time_limit`
     * option appears. On the other hand, with the minimum value (including 0) of `MDBX_opt_rp_augment_limit`, GC
     * processing will be limited mainly by a time spent. */
    MDBX_opt_gc_time_limit,

    /** \brief Controls the choice between striving for uniformity of page filling/density, either for reducing the number
     * of modified and written-to-filesystem pages.
     *
     * \details After deletion operations, pages containing less than the minimum number of keys, or those emptied before
     * \ref MDBX_opt_merge_threshold, must be merged with one of the neighboring ones. If a pages to the
     * right and left of the current one are both "dirty" (it were modified during the transaction and must be written to
     * filesystem) or both are "clean" (it were not changed in the current transaction), then the less populated page is
     * always chosen as the target for merging. When only one of the neighboring ones is "dirty" and the other is "clean",
     * then two tactics of choosing a target for merging are possible:
     *
     *  - If `MDBX_opt_prefer_waf_insteadof_balance = True`, then an already modified page will be selected, which will
     *    NOT INCREASE the number of modified pages and the amount of writing to filesystem when the current transaction
     *    is committed (aka WAF or Write Amplification Factor), but on average will INCREASE the unevenness of page
     *    filling/density. This is the default behaviour since 2026-01-04.
     *
     *  - If `MDBX_opt_prefer_waf_insteadof_balance = False`, then a less populated page will be selected, which will
     *    INCREASE the number of modified pages and the amount of writing to filesystem when the current transaction is
     *    committed, but on average it will REDUCE the unevenness of pages filling/density.
     *
     * \see MDBX_opt_merge_threshold */
    MDBX_opt_prefer_waf_insteadof_balance,

    /** \brief Specifies the maximum size of nested pages used to accommodate a small number of
     * multi-values associated with a single key.
     *
     * Using nested pages, instead of putting values on separate pages of a nested tree, allows to reduce the amount of
     * unused space and thereby increase the density of data placement.
     *
     * On the other hand, as the size of a nested pages increases, more leaf pages of a main tree are required, which also
     * increases the height of a main tree. In addition, changing data on nested pages requires additional copies, so the
     * cost may be higher in many scenarios.
     *
     * The option value is specified in units of 1/65536 of the page size: minimal 0% (0), maximal 100% (65535),
     * default is 100% (65535). */
    MDBX_opt_subpage_limit,

    /** \brief Sets the minimum amount of free space on a leaf page in the absence of which the nested pages are
     * placed in a separate tree.
     *
     * The option value is specified in units of 1/65536 of the page size: minimal 0, maximal 100% (65535),
     * default is 0. */
    MDBX_opt_subpage_room_threshold,

    /** \brief Sets the minimum amount of free space on the main page, if available, to reserve space in the subpage.
     *
     * If there is not enough free space on a leaf page, then the nested page will be the minimum size. In turn, if there
     * is no reserve in the nested page, each addition of elements to it will require the reform of a leaf page with
     * transfer of all data nodes.
     *
     * Therefore, reserving space is usually advantageous in scenarios with intensive addition of short multi-values, such
     * as indexing. But it reduces the density of data placement, respectively, it increases the volume of databases and
     * I/O operations.
     *
     * The option value is specified in units of 1/65536 of the page size: minimal 0, maximal 100% (65535),
     * default is 42% (27525). */
    MDBX_opt_subpage_reserve_prereq,

    /** \brief Sets the limit for reserving space on nested pages.
     *
     * The option value is specified in units of 1/65536 of the page size: minimal 0, maximal 100% (65535),
     * default is 4.2% (2753). */
    MDBX_opt_subpage_reserve_limit,

    /** \brief Sets the space reservation in 1/65536 of page size when splitting page along the edge.
     *
     * By default, pages are split along the edges when multiple entries are inserted strictly in ascending or descending
     * (in reverse) order, as this leads to dense page filling in the case of mass ordered inserts and, consequently, to a
     * smaller increase in the size of the database. For example, when loading data from a dump or an ordered external
     * source, the most dense filling of the pages and the minimum size of the database will be ensured.
     * However, with such dense padding, any subsequent inserts will require splitting pages immediately, which will lead
     * to a doubling of ones, an increase in database size, and a decrease in performance. In other words, initially dense
     * padding greatly slows down subsequent inserts, as it requires splitting each database page.
     *
     * This option allows you to set additional space in % of the page size, which will be reserved when splitting the
     * page, which helps to smooth out the effect described above of slowing down subsequent inserts:
     *  - with the minimum/zero value, the most densely filled pages will be formed during a mass ordered inserts;
     *  - with the maximum/32768 (means the 50% reservation), a pages will be split in the middle, not on the edge.
     *
     * Thus this option also allows to minor manage the trade-off between volume and balance of the b-tree forming while
     * inserting data.
     *
     * The option value is specified in units of 1/65536 of the page size: minimal 0, maximal 50% (32768),
     * default is 0. */
    MDBX_opt_split_reserve,

    /** \brief Sets threshold in bytes for preliminary flush/sync operation without holding a transaction lock.
     *
     * A preparatory data flush/sync operation could be performed if \ref mdbx_env_sync_poll() or \ref mdbx_env_sync_ex()
     * from a thread that does not own the write transaction. Such a preliminary operation will push the bulk of the data
     * to disk, which will significantly reduce the time to complete the final stage of flush/sync and update metadata
     * that requires holding the lock.
     *
     * This option sets the volume threshold in bytes of non-synced-to disk data, when exceeded, a pre-sync/flush
     * operation is performed. A too large threshold will increase the latency spikes, but a too small will increase
     * number of flush/sync operations and corresponding overheads.
     *
     * \see mdbx_env_sync_poll()
     * \see mdbx_env_sync_ex()
     * \see MDBX_opt_sync_bytes
     * \see MDBX_opt_sync_period
     *
     * The option value is specified in bytes: minimal 1, maximal 2147483648 (2 GiB), default is 256 KiB. */
    MDBX_opt_presync_threshold,

    /** \brief Sets the minimal period between attempts to shrink the database file.
     *
     * Shrinking the file is not always possible right away. In particular, on Windows the file cannot be truncated while
     * it is mapped by another process or while a read transaction of the current process holds the corresponding lock,
     * so the attempt is deferred and repeated by a later commit. Repeating a doomed attempt on every commit is a waste
     * of resources, so such attempts are rate-limited.
     *
     * This option sets how often the shrinking is allowed to be attempted. The zero value disables the rate-limiting,
     * i.e. an attempt will be made on every commit that meets the shrinking condition.
     *
     * \note This option affects the current process only, is not stored in the lock file, and therefore neither is
     * inherited by other processes nor requires any lock-file format change.
     *
     * \see MDBX_opt_sync_period
     *
     * The option value is specified in 1/65536 of second units: minimal 0 (no throttling), default is 5 seconds
     * (327680). */
    MDBX_opt_shrink_retry_period
}
