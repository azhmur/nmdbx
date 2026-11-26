namespace libmdbx;

/** Log level
 * \note Levels detailed than (great than) \ref MDBX_LOG_NOTICE
 * requires build libmdbx with \ref MDBX_DEBUG option.
 *
 * \see mdbx_setup_debug() \see MDBX_log_level_t */
public enum MDBX_log_level : int
{
    /** for \ref mdbx_setup_debug() only: Don't change current settings */
    MDBX_LOG_DONTCHANGE = -1,

    /** Critical conditions, i.e. assertion failures.
     * \note libmdbx always produces such messages regardless
     * of \ref MDBX_DEBUG build option. */
    MDBX_LOG_FATAL = 0,

    /** Enables logging for error conditions
     * and \ref MDBX_LOG_FATAL.
     * \note libmdbx always produces such messages regardless
     * of \ref MDBX_DEBUG build option. */
    MDBX_LOG_ERROR = 1,

    /** Enables logging for warning conditions
     * and \ref MDBX_LOG_ERROR ... \ref MDBX_LOG_FATAL.
     * \note libmdbx always produces such messages regardless
     * of \ref MDBX_DEBUG build option. */
    MDBX_LOG_WARN = 2,

    /** Enables logging for normal but significant condition
     * and \ref MDBX_LOG_WARN ... \ref MDBX_LOG_FATAL.
     * \note libmdbx always produces such messages regardless
     * of \ref MDBX_DEBUG build option. */
    MDBX_LOG_NOTICE = 3,

    /** Enables logging for verbose informational
     * and \ref MDBX_LOG_NOTICE ... \ref MDBX_LOG_FATAL.
     * \note Requires build libmdbx with \ref MDBX_DEBUG option. */
    MDBX_LOG_VERBOSE = 4,

    /** Enables logging for debug-level messages
     * and \ref MDBX_LOG_VERBOSE ... \ref MDBX_LOG_FATAL.
     * \note Requires build libmdbx with \ref MDBX_DEBUG option. */
    MDBX_LOG_DEBUG = 5,

    /** Enables logging for trace debug-level messages
     * and \ref MDBX_LOG_DEBUG ... \ref MDBX_LOG_FATAL.
     * \note Requires build libmdbx with \ref MDBX_DEBUG option. */
    MDBX_LOG_TRACE = 6,

    /** Enables extra debug-level messages (dump pgno lists)
     * and all other log-messages.
     * \note Requires build libmdbx with \ref MDBX_DEBUG option. */
    MDBX_LOG_EXTRA = 7,

    /** The maximum log-level value. */
    MDBX_LOG_MAX = 7
}
