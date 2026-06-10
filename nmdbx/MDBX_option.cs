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
     * The `MDBX_opt_rp_augment_limit` controls described limit for the current
     * process. By default this limit adjusted dynamically to 1/3 of current
     * quantity of DB pages, which is usually enough for most cases. */
    MDBX_opt_rp_augment_limit,

    /** \brief Controls the in-process limit to grow a cache of dirty
     * pages for reuse in the current transaction.
     *
     * \details A 'dirty page' refers to a page that has been updated in memory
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
     * \details A 'dirty page' refers to a page that has been updated in memory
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
     * \details A 'dirty page' refers to a page that has been updated in memory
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
    MDBX_opt_merge_threshold_16dot16_percent,

    /** \brief Controls the choosing between use write-through disk writes and
     * usual ones with followed flush by the `fdatasync()` syscall.
     * \details Depending on the operating system, storage subsystem
     * characteristics and the use case, higher performance can be achieved by
     * either using write-through or a serie of usual/lazy writes followed by
     * the flush-to-disk.
     *
     * Basically for N chunks the latency/cost of write-through is:
     *  latency = N * (emit + round-trip-to-storage + storage-execution);
     * And for serie of lazy writes with flush is:
     *  latency = N * (emit + storage-execution) + flush + round-trip-to-storage.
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

    /** \brief Controls the in-process spending time limit of searching
     *  consecutive pages inside GC.
     * \see MDBX_opt_rp_augment_limit
     *
     * \details Задаёт ограничение времени в 1/65536 долях секунды, которое может
     * быть потрачено в ходе пишущей транзакции на поиск последовательностей
     * страниц внутри GC/freelist после достижения ограничения задаваемого опцией
     * \ref MDBX_opt_rp_augment_limit. Контроль по времени не выполняется при
     * поиске/выделении одиночных страниц и выделении страниц под нужды GC (при
     * обновлении GC в ходе фиксации транзакции).
     *
     * Задаваемый лимит времени исчисляется по "настенным часам" и контролируется
     * в рамках транзакции, наследуется для вложенных транзакций и с
     * аккумулированием в родительской при их фиксации. Контроль по времени
     * производится только при достижении ограничения задаваемого опцией \ref
     * MDBX_opt_rp_augment_limit. Это позволяет гибко управлять поведением
     * используя обе опции.
     *
     * По умолчанию ограничение устанавливается в 0, что приводит к
     * незамедлительной остановке поиска в GC при достижении \ref
     * MDBX_opt_rp_augment_limit во внутреннем состоянии транзакции и
     * соответствует поведению до появления опции `MDBX_opt_gc_time_limit`.
     * С другой стороны, при минимальном значении (включая 0)
     * `MDBX_opt_rp_augment_limit` переработка GC будет ограничиваться
     * преимущественно затраченным временем. */
    MDBX_opt_gc_time_limit,

    /** \brief Управляет выбором между стремлением к равномерности наполнения
     * страниц, либо уменьшением количества измененных и записанных страниц.
     *
     * \details После операций удаления страницы содержащие меньше минимума
     * ключей, либо опустошенные до \ref MDBX_opt_merge_threshold_16dot16_percent
     * подлежат слиянию с одной из соседних. Если страницы справа и слева от
     * текущей обе «грязные» (были изменены в ходе транзакции и должны быть
     * записаны на диск), либо обе «чисты» (не изменялись в текущей транзакции),
     * то целью для слияния всегда выбирается менее заполненная страница.
     * Когда же только одна из соседствующих является «грязной», а другая
     * «чистой», то возможны две тактики выбора цели для слияния:
     *
     *  - Если `MDBX_opt_prefer_waf_insteadof_balance = True`, то будет выбрана
     *    уже измененная страница, что НЕ УВЕЛИЧИТ количество измененных страниц
     *    и объем записи на диск при фиксации текущей транзакции, но в среднем
     *    будет УВЕЛИЧИВАТЬ неравномерность заполнения страниц.
     *
     *  - Если `MDBX_opt_prefer_waf_insteadof_balance = False`, то будет выбрана
     *    менее заполненная страница, что УВЕЛИЧИТ количество измененных страниц
     *    и объем записи на диск при фиксации текущей транзакции, но в среднем
     *    будет УМЕНЬШАТЬ неравномерность заполнения страниц.
     *
     * \see MDBX_opt_merge_threshold_16dot16_percent */
    MDBX_opt_prefer_waf_insteadof_balance,

    /** \brief Задаёт в % максимальный размер вложенных страниц, используемых для
     * размещения небольшого количества мульти-значений связанных с одном ключем.
     *
     * Использование вложенных страниц, вместо выноса значений на отдельные
     * страницы вложенного дерева, позволяет уменьшить объем неиспользуемого места
     * и этим увеличить плотность размещения данных.
     *
     * Но с увеличением размера вложенных страниц требуется больше листовых
     * страниц основного дерева, что также увеличивает высоту основного дерева.
     * Кроме этого, изменение данных на вложенных страницах требует дополнительных
     * копирований, поэтому стоимость может быть больше во многих сценариях.
     *
     * min 12.5% (8192), max 100% (65535), default = 100% */
    MDBX_opt_subpage_limit,

    /** \brief Задаёт в % минимальный объём свободного места на основной странице,
     * при отсутствии которого вложенные страницы выносятся в отдельное дерево.
     *
     * min 0, max 100% (65535), default = 0 */
    MDBX_opt_subpage_room_threshold,

    /** \brief Задаёт в % минимальный объём свободного места на основной странице,
     * при наличии которого, производится резервирование места во вложенной.
     *
     * Если на основной странице свободного места недостаточно, то вложенная
     * страница будет минимального размера. В свою очередь, при отсутствии резерва
     * во вложенной странице, каждое добавлении в неё элементов будет требовать
     * переформирования основной страниц с переносом всех узлов данных.
     *
     * Поэтому резервирование места, как правило, выгодно в сценариях с
     * интенсивным добавлением коротких мульти-значений, например при
     * индексировании. Но уменьшает плотность размещения данных, соответственно
     * увеличивает объем БД и операций ввода-вывода.
     *
     * min 0, max 100% (65535), default = 42% (27525) */
    MDBX_opt_subpage_reserve_prereq,

    /** \brief Задаёт в % ограничение резервирования места на вложенных страницах.
     *
     * min 0, max 100% (65535), default = 4.2% (2753) */
    MDBX_opt_subpage_reserve_limit
}
