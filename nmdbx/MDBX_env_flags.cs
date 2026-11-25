using System;
using System.Collections.Generic;
using System.Text;

namespace libmdbx;

[Flags]
public enum MDBX_env_flags : uint
{
    MDBX_ENV_DEFAULTS = 0,

    /** Extra validation of DB structure and pages content.
     *
     * The `MDBX_VALIDATION` enabled the simple safe/careful mode for working
     * with damaged or untrusted DB. However, a notable performance
     * degradation should be expected. */
    MDBX_VALIDATION = 0x00002000,

    /** No environment directory.
     *
     * By default, MDBX creates its environment in a directory whose pathname is
     * given in path, and creates its data and lock files under that directory.
     * With this option, path is used as-is for the database main data file.
     * The database lock file is the path with "-lck" appended.
     *
     * - with `MDBX_NOSUBDIR` = in a filesystem we have the pair of MDBX-files
     *   which names derived from given pathname by appending predefined suffixes.
     *
     * - without `MDBX_NOSUBDIR` = in a filesystem we have the MDBX-directory with
     *   given pathname, within that a pair of MDBX-files with predefined names.
     *
     * This flag affects only at new environment creating by \ref mdbx_env_open(),
     * otherwise at opening an existing environment libmdbx will choice this
     * automatically. */
    MDBX_NOSUBDIR = 0x4000,

    /** Read only mode.
     *
     * Open the environment in read-only mode. No write operations will be
     * allowed. MDBX will still modify the lock file - except on read-only
     * filesystems, where MDBX does not use locks.
     *
     * - with `MDBX_RDONLY` = open environment in read-only mode.
     *   MDBX supports pure read-only mode (i.e. without opening LCK-file) only
     *   when environment directory and/or both files are not writable (and the
     *   LCK-file may be missing). In such case allowing file(s) to be placed
     *   on a network read-only share.
     *
     * - without `MDBX_RDONLY` = open environment in read-write mode.
     *
     * This flag affects only at environment opening but can't be changed after.
     */
    MDBX_RDONLY = 0x20000,

    /** Open environment in exclusive/monopolistic mode.
     *
     * `MDBX_EXCLUSIVE` flag can be used as a replacement for `MDB_NOLOCK`,
     * which don't supported by MDBX.
     * In this way, you can get the minimal overhead, but with the correct
     * multi-process and multi-thread locking.
     *
     * - with `MDBX_EXCLUSIVE` = open environment in exclusive/monopolistic mode
     *   or return \ref MDBX_BUSY if environment already used by other process.
     *   The main feature of the exclusive mode is the ability to open the
     *   environment placed on a network share.
     *
     * - without `MDBX_EXCLUSIVE` = open environment in cooperative mode,
     *   i.e. for multi-process access/interaction/cooperation.
     *   The main requirements of the cooperative mode are:
     *
     *   1. data files MUST be placed in the LOCAL file system,
     *      but NOT on a network share.
     *   2. environment MUST be opened only by LOCAL processes,
     *      but NOT over a network.
     *   3. OS kernel (i.e. file system and memory mapping implementation) and
     *      all processes that open the given environment MUST be running
     *      in the physically single RAM with cache-coherency. The only
     *      exception for cache-consistency requirement is Linux on MIPS
     *      architecture, but this case has not been tested for a long time).
     *
     * This flag affects only at environment opening but can't be changed after.
     */
    MDBX_EXCLUSIVE = 0x400000,

    /** Using database/environment which already opened by another process(es).
     *
     * The `MDBX_ACCEDE` flag is useful to avoid \ref MDBX_INCOMPATIBLE error
     * while opening a database/environment which is already used by another
     * process(es) with unknown mode/flags. In such cases, if there is a
     * difference in the specified flags (\ref MDBX_NOMETASYNC,
     * \ref MDBX_SAFE_NOSYNC, \ref MDBX_UTTERLY_NOSYNC, \ref MDBX_LIFORECLAIM
     * and \ref MDBX_NORDAHEAD), instead of returning an error,
     * the database will be opened in a compatibility with the already used mode.
     *
     * `MDBX_ACCEDE` has no effect if the current process is the only one either
     * opening the DB in read-only mode or other process(es) uses the DB in
     * read-only mode. */
    MDBX_ACCEDE = 0x40000000,

    /** Map data into memory with write permission.
     *
     * Use a writeable memory map unless \ref MDBX_RDONLY is set. This uses fewer
     * mallocs and requires much less work for tracking database pages, but
     * loses protection from application bugs like wild pointer writes and other
     * bad updates into the database. This may be slightly faster for DBs that
     * fit entirely in RAM, but is slower for DBs larger than RAM. Also adds the
     * possibility for stray application writes thru pointers to silently
     * corrupt the database.
     *
     * - with `MDBX_WRITEMAP` = all data will be mapped into memory in the
     *   read-write mode. This offers a significant performance benefit, since the
     *   data will be modified directly in mapped memory and then flushed to disk
     *   by single system call, without any memory management nor copying.
     *
     * - without `MDBX_WRITEMAP` = data will be mapped into memory in the
     *   read-only mode. This requires stocking all modified database pages in
     *   memory and then writing them to disk through file operations.
     *
     * \warning On the other hand, `MDBX_WRITEMAP` adds the possibility for stray
     * application writes thru pointers to silently corrupt the database.
     *
     * \note The `MDBX_WRITEMAP` mode is incompatible with nested transactions,
     * since this is unreasonable. I.e. nested transactions requires mallocation
     * of database pages and more work for tracking ones, which neuters a
     * performance boost caused by the `MDBX_WRITEMAP` mode.
     *
     * This flag affects only at environment opening but can't be changed after.
     */
    MDBX_WRITEMAP = 0x80000,

    /** Unlinks transactions from threads as much as possible.
     *
     * This option is intended for applications that multiplex multiple user-defined lightweight execution threads across
     * separate operating system threads, such as in the GoLang and Rust runtimes. It is also recommended for such
     * applications to serialize write transactions in a single operating system thread, since MDBX write locking uses
     * basic synchronization system primitives and knows nothing about user threads and/or lightweight runtime threads.
     * Anyway, at a minimum, it is absolutely necessary to ensure that each writing transaction is finished strictly in
     * the same thread of the operating system where it was started.
     *
     * \note Starting from version 0.13, the \ref MDBX_NOSTICKYTHREADS option completely replaces the `MDBX_NOTLS` option.
     *
     * When using `MDBX_NOSTICKYTHREADS`, transactions become unrelated to system threads that created ones. Therefore,
     * the API functions do not check the correspondence between the transaction and the current execution thread. Most
     * functions that work with transactions and cursors can be called from any execution thread. However, it also becomes
     * impossible to detect mistakes when transactions and/or cursors are used simultaneously in different threads.
     *
     * Using `MDBX_NOSTICKYTHREADS` also narrows down the possibilities for resizing the database, as it loses the ability
     * to track execution threads working with the database and suspend ones while the database is unmapped in RAM. Thus
     * unmapping  and remapping of a database file becomes impossible while at least one transaction in still present. In
     * particular, for this reason, on Windows, reducing the database file is not possible until the database is closed by
     * the last process working with it or until the database is subsequently opened in read-write mode.
     *
     * \warning Regardless of \ref MDBX_NOSTICKYTHREADS, it is not allowed to use API objects from
     * different execution threads at the same time! It is entirely your responsibility to ensure that API objects are not
     * used simultaneously from different execution threads!
     *
     * \warning Write transactions can only be finished in the same system execution thread where ones were started. This
     * restriction follows from the requirements of most operating systems that the acquired synchronization primitive
     * (mutex, semaphore, critical section) should be released only by the same system execution thread which acquires it.
     *
     * \warning Creating a cursor in the context of a transaction, binding a cursor to a transaction, unlinking a cursor
     * from a transaction, and closing a cursor bound to a transaction are operations that use both a cursor itself and a
     * corresponding transaction. Similarly, completing or aborting a transaction is an operation that uses both a
     * transaction itself and all a cursors associated with it. In order to avoid damage to internal data structures,
     * unpredictable behavior, database destruction and data loss, it is necessary to avoid the possibility of
     * simultaneous use of any cursor or transactions from different execution threads.
     *
     * When using `MDBX_NOSTICKYTHREADS`, reading transactions do not use TLS (Thread Local Storage), and the
     * MVCC-snapshot lock slots in a readers table are becomes linked only to transactions. The completion of any threads
     * does not lead to the release of MVCC snapshot locks until the transactions are explicitly completed, or until the
     * corresponding process as a whole is completed. For writing transactions, there is no checking of the correspondence
     * between the current execution thread and the thread that created the transaction. However, the commit or
     * interruption of writing transactions must be performed strictly in the thread that started the transaction, since
     * these operations are associated with the acquire and release of synchronization primitives (mutexes, semaphores,
     * critical sections), for which most operating systems require the release only by the thread that acquired the
     * resource.
     *
     * This flag takes effect when the environment is opened and cannot be changed after. */
    MDBX_NOSTICKYTHREADS = 0x200000,

    /** \deprecated Please use \ref MDBX_NOSTICKYTHREADS instead. */
    [Obsolete]
    MDBX_NOTLS = MDBX_NOSTICKYTHREADS,

    /** Don't do readahead.
     *
     * Turn off readahead. Most operating systems perform readahead on read
     * requests by default. This option turns it off if the OS supports it.
     * Turning it off may help random read performance when the DB is larger
     * than RAM and system RAM is full.
     *
     * By default libmdbx dynamically enables/disables readahead depending on
     * the actual database size and currently available memory. On the other
     * hand, such automation has some limitation, i.e. could be performed only
     * when DB size changing but can't tracks and reacts changing a free RAM
     * availability, since it changes independently and asynchronously.
     *
     * \note The mdbx_is_readahead_reasonable() function allows to quickly find
     * out whether to use readahead or not based on the size of the data and the
     * amount of available memory.
     *
     * This flag affects only at environment opening and can't be changed after.
     */
    MDBX_NORDAHEAD = 0x800000,

    /** Don't initialize malloc'ed memory before writing to datafile.
     *
     * Don't initialize malloc'ed memory before writing to unused spaces in the
     * data file. By default, memory for pages written to the data file is
     * obtained using malloc. While these pages may be reused in subsequent
     * transactions, freshly malloc'ed pages will be initialized to zeroes before
     * use. This avoids persisting leftover data from other code (that used the
     * heap and subsequently freed the memory) into the data file.
     *
     * Note that many other system libraries may allocate and free memory from
     * the heap for arbitrary uses. E.g., stdio may use the heap for file I/O
     * buffers. This initialization step has a modest performance cost so some
     * applications may want to disable it using this flag. This option can be a
     * problem for applications which handle sensitive data like passwords, and
     * it makes memory checkers like Valgrind noisy. This flag is not needed
     * with \ref MDBX_WRITEMAP, which writes directly to the mmap instead of using
     * malloc for pages. The initialization is also skipped if \ref MDBX_RESERVE
     * is used; the caller is expected to overwrite all of the memory that was
     * reserved in that case.
     *
     * This flag may be changed at any time using `mdbx_env_set_flags()`. */
    MDBX_NOMEMINIT = 0x1000000,

    /** Aims to coalesce a Garbage Collection items.
     * \deprecated Always enabled since v0.12 and deprecated since v0.13.
     *
     * With `MDBX_COALESCE` flag MDBX will aims to coalesce items while recycling
     * a Garbage Collection. Technically, when possible short lists of pages
     * will be combined into longer ones, but to fit on one database page. As a
     * result, there will be fewer items in Garbage Collection and a page lists
     * are longer, which slightly increases the likelihood of returning pages to
     * Unallocated space and reducing the database file.
     *
     * This flag may be changed at any time using mdbx_env_set_flags(). */
    [Obsolete]
    MDBX_COALESCE = 0x2000000,

    /** LIFO policy for recycling a Garbage Collection items.
     *
     * `MDBX_LIFORECLAIM` flag turns on LIFO policy for recycling a Garbage
     * Collection items, instead of FIFO by default. On systems with a disk
     * write-back cache, this can significantly increase write performance, up
     * to several times in a best case scenario.
     *
     * LIFO recycling policy means that for reuse pages will be taken which became
     * unused the lastest (i.e. just now or most recently). Therefore the loop of
     * database pages circulation becomes as short as possible. In other words,
     * the number of pages, that are overwritten in memory and on disk during a
     * series of write transactions, will be as small as possible. Thus creates
     * ideal conditions for the efficient operation of the disk write-back cache.
     *
     * \ref MDBX_LIFORECLAIM is compatible with all no-sync flags, but gives NO
     * noticeable impact in combination with \ref MDBX_SAFE_NOSYNC or
     * \ref MDBX_UTTERLY_NOSYNC. Because MDBX will reused pages only before the
     * last "steady" MVCC-snapshot, i.e. the loop length of database pages
     * circulation will be mostly defined by frequency of calling
     * \ref mdbx_env_sync() rather than LIFO and FIFO difference.
     *
     * This flag may be changed at any time using mdbx_env_set_flags(). */
    MDBX_LIFORECLAIM = 0x4000000,

    /** Debugging option, fill/perturb released pages. */
    MDBX_PAGEPERTURB = 0x8000000,

    /* SYNC MODES****************************************************************/
    /** \defgroup sync_modes SYNC MODES
     *
     * \attention Using any combination of \ref MDBX_SAFE_NOSYNC, \ref
     * MDBX_NOMETASYNC and especially \ref MDBX_UTTERLY_NOSYNC is always a deal to
     * reduce durability for gain write performance. You must know exactly what
     * you are doing and what risks you are taking!
     *
     * \note for LMDB users: \ref MDBX_SAFE_NOSYNC is NOT similar to LMDB_NOSYNC,
     * but \ref MDBX_UTTERLY_NOSYNC is exactly match LMDB_NOSYNC. See details
     * below.
     *
     * TWO CLASSES OF FAILURES:
     *  - Application failure, only the process crashes. Database integrity is not affected in such cases.
     *    When only the process crashes, data not yet written to storage remains in the OS kernel page cache.
     *    Therefore database integrity is not affected regardless of the operating mode: the data remains
     *    available to the kernel and survives the process crash.
     *  - System-wide failure: OS kernel panic, power outage, etc.
     *    In a system-wide failure or power loss the kernel page cache is lost together with all data not yet written to
     *    storage. Therefore the database may be corrupted or lose the last transactions if an operating mode that does
     *    not provide full durability (for example, async-write) is chosen.
     *
     * THE SCENE:
     * - The DAT-file contains several MVCC-snapshots of B-tree at same time,
     *   each of those B-tree has its own root page.
     * - Each of meta pages at the beginning of the DAT file contains a
     *   pointer to the root page of B-tree which is the result of the particular
     *   transaction, and a number of this transaction.
     * - For data durability, MDBX must first write all MVCC-snapshot data
     *   pages and ensure that are written to the disk, then update a meta page
     *   with the new transaction number and a pointer to the corresponding new
     *   root page, and flush any buffers yet again.
     * - Thus during commit a I/O buffers should be flushed to the disk twice;
     *   i.e. fdatasync(), FlushFileBuffers() or similar syscall should be
     *   called twice for each commit. This is very expensive for performance,
     *   but guaranteed durability even on unexpected system failure or power
     *   outage. Of course, provided that the operating system and the
     *   underlying hardware (e.g. disk) work correctly.
     *
     * TRADE-OFF:
     *  - By skipping some stages described above, you can significantly benefit in
     *    speed, while partially or completely losing in the guarantee of data
     *    durability and/or consistency in the event of system/kernel or power failure.
     *  - Besides, if for any reason disk write order is not preserved, then at
     *    moment of a system crash, a meta-page with a pointer to the new B-tree may
     *    be written to disk, while the itself B-tree not yet. In that case, the
     *    database will be corrupted!
     *
     * \see MDBX_SYNC_DURABLE \see MDBX_NOMETASYNC \see MDBX_SAFE_NOSYNC
     * \see MDBX_UTTERLY_NOSYNC
     *
     * @{ */

    /** Default robust and durable sync mode.
     *
     * Metadata is written and flushed to disk after a data is written and
     * flushed, which guarantees the integrity of the database in the event
     * of a crash at any time.
     *
     * \attention Please do not use other modes until you have studied all the
     * details and are sure. Otherwise, you may lose your users' data, as happens
     * in [Miranda NG](https://www.miranda-ng.org/) messenger. */
    MDBX_SYNC_DURABLE = 0,

    /** Don't sync the meta-page after commit.
     *
     * Flush system buffers to disk only once per transaction commit, omit the
     * metadata flush. Defer that until the system flushes files to disk,
     * or next non-\ref MDBX_RDONLY commit or \ref mdbx_env_sync(). Depending on
     * the platform and hardware, with \ref MDBX_NOMETASYNC you may get a doubling
     * of write performance.
     *
     * This trade-off maintains database integrity, but a system crash may
     * undo the last committed transaction. I.e. it preserves the ACI
     * (atomicity, consistency, isolation) but not D (durability) database
     * property.
     *
     * `MDBX_NOMETASYNC` flag may be changed at any time using
     * \ref mdbx_env_set_flags() or by passing to \ref mdbx_txn_begin() for
     * particular write transaction. \see sync_modes */
    MDBX_NOMETASYNC = 0x40000,

    /** Don't sync anything but keep previous steady commits.
     *
     * Like \ref MDBX_UTTERLY_NOSYNC the `MDBX_SAFE_NOSYNC` flag disable similarly
     * flush system buffers to disk when committing a transaction. But there is a
     * huge difference in how are recycled the MVCC snapshots corresponding to
     * previous "steady" transactions (see below).
     *
     * With \ref MDBX_WRITEMAP the `MDBX_SAFE_NOSYNC` instructs MDBX to use
     * asynchronous mmap-flushes to disk. Asynchronous mmap-flushes means that
     * actually all writes will scheduled and performed by operation system on it
     * own manner, i.e. unordered. MDBX itself just notify operating system that
     * it would be nice to write data to disk, but no more.
     *
     * Depending on the platform and hardware, with `MDBX_SAFE_NOSYNC` you may get
     * a multiple increase of write performance, even 10 times or more.
     *
     * In contrast to \ref MDBX_UTTERLY_NOSYNC mode, with `MDBX_SAFE_NOSYNC` flag
     * MDBX will keeps untouched pages within B-tree of the last transaction
     * "steady" which was synced to disk completely. This has big implications for
     * both data durability and (unfortunately) performance:
     *  - a system crash can't corrupt the database, but you will lose the last
     *    transactions; because MDBX will rollback to last steady commit since it
     *    kept explicitly.
     *  - the last steady transaction makes an effect similar to "long-lived" read
     *    transaction (see above in the \ref restrictions section) since prevents
     *    reuse of pages freed by newer write transactions, thus the any data
     *    changes will be placed in newly allocated pages.
     *  - to avoid rapid database growth, the system will sync data and issue
     *    a steady commit-point to resume reuse pages, each time there is
     *    insufficient space and before increasing the size of the file on disk.
     *
     * In other words, with `MDBX_SAFE_NOSYNC` flag MDBX ensures you from the
     * whole database corruption, at the cost increasing database size and/or
     * number of disk IOPs. So, `MDBX_SAFE_NOSYNC` flag could be used with
     * \ref mdbx_env_sync() as alternatively for batch committing or nested
     * transaction (in some cases). As well, auto-sync feature exposed by
     * \ref mdbx_env_set_syncbytes() and \ref mdbx_env_set_syncperiod() functions
     * could be very useful with `MDBX_SAFE_NOSYNC` flag.
     *
     * The number and volume of disk IOPs with MDBX_SAFE_NOSYNC flag will
     * exactly the as without any no-sync flags. However, you should expect a
     * larger process's [work set](https://bit.ly/2kA2tFX) and significantly worse
     * a [locality of reference](https://bit.ly/2mbYq2J), due to the more
     * intensive allocation of previously unused pages and increase the size of
     * the database.
     *
     * `MDBX_SAFE_NOSYNC` flag may be changed at any time using
     * \ref mdbx_env_set_flags() or by passing to \ref mdbx_txn_begin() for
     * particular write transaction. */
    MDBX_SAFE_NOSYNC = 0x10000,

    /** \deprecated Please use \ref MDBX_SAFE_NOSYNC instead of `MDBX_MAPASYNC`.
     *
     * Since version 0.9.x the `MDBX_MAPASYNC` is deprecated and has the same
     * effect as \ref MDBX_SAFE_NOSYNC with \ref MDBX_WRITEMAP. This just API
     * simplification is for convenience and clarity. */
    [Obsolete]
    MDBX_MAPASYNC = MDBX_SAFE_NOSYNC,

    /** Don't sync anything and wipe previous steady commits.
     *
     * Don't flush system buffers to disk when committing a transaction. This
     * optimization means a system crash can corrupt the database, if buffers are
     * not yet flushed to disk. Depending on the platform and hardware, with
     * `MDBX_UTTERLY_NOSYNC` you may get a multiple increase of write performance,
     * even 100 times or more.
     *
     * If the filesystem preserves write order (which is rare and never provided
     * unless explicitly noted) and the \ref MDBX_WRITEMAP and \ref
     * MDBX_LIFORECLAIM flags are not used, then a system crash can't corrupt the
     * database, but you can lose the last transactions, if at least one buffer is
     * not yet flushed to disk. The risk is governed by how often the system
     * flushes dirty buffers to disk and how often \ref mdbx_env_sync() is called.
     * So, transactions exhibit ACI (atomicity, consistency, isolation) properties
     * and only lose `D` (durability). I.e. database integrity is maintained, but
     * a system crash may undo the final transactions.
     *
     * Otherwise, if the filesystem not preserves write order (which is
     * typically) or \ref MDBX_WRITEMAP or \ref MDBX_LIFORECLAIM flags are used,
     * you should expect the corrupted database after a system crash.
     *
     * So, most important thing about `MDBX_UTTERLY_NOSYNC`:
     *  - a system crash immediately after commit the write transaction
     *    high likely lead to database corruption.
     *  - successful completion of mdbx_env_sync(force = true) after one or
     *    more committed transactions guarantees consistency and durability.
     *  - BUT by committing two or more transactions you back database into
     *    a weak state, in which a system crash may lead to database corruption!
     *    In case single transaction after mdbx_env_sync, you may lose transaction
     *    itself, but not a whole database.
     *
     * Nevertheless, `MDBX_UTTERLY_NOSYNC` provides "weak" durability in case
     * of an application crash (but no durability on system failure), and
     * therefore may be very useful in scenarios where data durability is
     * not required over a system failure (e.g for short-lived data), or if you
     * can take such risk.
     *
     * `MDBX_UTTERLY_NOSYNC` flag may be changed at any time using
     * \ref mdbx_env_set_flags(), but don't has effect if passed to
     * \ref mdbx_txn_begin() for particular write transaction. \see sync_modes */
    MDBX_UTTERLY_NOSYNC = MDBX_SAFE_NOSYNC | 0x100000,

    /** end of sync_modes @} */
}
