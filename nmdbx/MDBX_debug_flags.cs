namespace libmdbx;

/** \brief Runtime debug flags
 *
 * \details `MDBX_DBG_DUMP` and `MDBX_DBG_LEGACY_MULTIOPEN` always have an
 * effect, but `MDBX_DBG_ASSERT`, `MDBX_DBG_AUDIT` and `MDBX_DBG_JITTER` only if
 * libmdbx built with \ref MDBX_DEBUG.
 *
 * \see mdbx_setup_debug() \see MDBX_debug_flags_t */
[Flags]
public enum MDBX_debug_flags : int
{
    /** for mdbx_setup_debug() only: Don't change current settings */
    MDBX_DBG_DONTCHANGE = -1,

    MDBX_DBG_NONE = 0,

    /** Enables costly check of debug-like assertions.
     * \note Has effect only for debugging builds with the build option \ref MDBX_CHECKING >= 2. */
    MDBX_DBG_ASSERT = 1,

    /** Enables extra costly checks and deep verification of page lists,
     * including page usage audit at commit transactions.
     * \note Has effect only for debugging builds with the build option \ref MDBX_CHECKING >= 3. */
    MDBX_DBG_AUDIT = 2,

    /** Enables small random delays in critical points.
     * \note Requires build with \ref MDBX_DEBUG > 0 */
    MDBX_DBG_JITTER = 4,

    /** Controls including of a database(s) meta-pages in coredump files.
     * \note May affect performance in \ref MDBX_WRITEMAP mode */
    MDBX_DBG_DUMP = 8,

    /** Allow multi-opening environment(s) */
    MDBX_DBG_LEGACY_MULTIOPEN = 16,

    /** Allow read and write transactions overlapping for the same thread. */
    MDBX_DBG_LEGACY_OVERLAP = 32,

    /** Disables automatic updating of the database format signature, i.e. upgrade database format on a media.
     * \note Nonetheless a new write transactions will use and store the last signature regardless this flag */
    MDBX_DBG_DONT_UPGRADE = 64,

    /** Avoids UBSAN false-positive issues/traps. */
    MDBX_DBG_MAX = (int)MDBX_log_level.MDBX_LOG_MAX << 16 | 127
}
