using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace libmdbx;

[SuppressMessage("Style", "IDE1006:Naming Styles", Justification = "<Pending>")]
public static partial class Native
{
    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_create(out EnvSafeHandle env);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_close_ex(nint env, [MarshalAs(UnmanagedType.Bool)] bool dont_sync);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_resurrect_after_fork(EnvSafeHandle env);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_open(EnvSafeHandle env, [MarshalAs(UnmanagedType.LPStr)] string pathname, MDBX_env_flags flags, ushort mode);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_openW(EnvSafeHandle env, [MarshalAs(UnmanagedType.LPWStr)] string pathname, MDBX_env_flags flags, ushort mode);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_delete([MarshalAs(UnmanagedType.LPStr)] string pathname, MDBX_env_delete_mode mode);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_deleteW([MarshalAs(UnmanagedType.LPWStr)] string pathname, MDBX_env_delete_mode mode);

    [LibraryImport("mdbx")]
    public static partial nint mdbx_strerror(MDBX_error errnum);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_dbi_open(TxnSafeHandle txn, [MarshalAs(UnmanagedType.LPUTF8Str)] string? name, MDBX_db_flags flags, out uint dbi);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_dbi_close(EnvSafeHandle env, nint dbi);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_dbi_rename(TxnSafeHandle txn, uint dbi, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_drop(TxnSafeHandle txn, uint dbi, [MarshalAs(UnmanagedType.U1)] bool del);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_begin_ex(EnvSafeHandle env, TxnSafeHandle parent, MDBX_txn_flags flags, out TxnSafeHandle txn, nint context);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_clone(TxnSafeHandle origin, ref TxnSafeHandle in_out_clone, nint context);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_info(TxnSafeHandle txn, out MDBX_txn_info info, [MarshalAs(UnmanagedType.U1)] bool scan_rlt);

    [LibraryImport("mdbx")]
    [SuppressGCTransition]
    public static partial ulong mdbx_txn_id(TxnSafeHandle txn);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_commit_ex(TxnSafeHandle txn, nint latency);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_commit_ex(TxnSafeHandle txn, out MDBX_commit_latency latency);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_abort(nint txn);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_get(TxnSafeHandle txn, uint dbi, in MDBX_val key, out MDBX_val data);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_del(TxnSafeHandle txn, uint dbi, in MDBX_val key, in MDBX_val data);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_del(TxnSafeHandle txn, uint dbi, in MDBX_val key, nint data);

    /* The entry is accessed by the library with atomic operations, so it must not be copied while shared by threads. */
    [LibraryImport("mdbx")]
    public static partial MDBX_cache_result mdbx_cache_get(TxnSafeHandle txn, uint dbi, in MDBX_val key, out MDBX_val data, ref MDBX_cache_entry entry);

    [LibraryImport("mdbx")]
    public static partial MDBX_cache_result mdbx_cache_get_SingleThreaded(TxnSafeHandle txn, uint dbi, in MDBX_val key, out MDBX_val data, ref MDBX_cache_entry entry);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_set_option(EnvSafeHandle env, MDBX_option option, ulong value);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_put(TxnSafeHandle txn, uint dbi, in MDBX_val key, in MDBX_val data, MDBX_put_flags flags);

    /// <summary>Same as <see cref="mdbx_put"/>, but the data is also an output, as <see cref="MDBX_put_flags.MDBX_RESERVE"/> needs.</summary>
    [LibraryImport("mdbx", EntryPoint = "mdbx_put")]
    internal static partial MDBX_error mdbx_put_ref(TxnSafeHandle txn, uint dbi, in MDBX_val key, ref MDBX_val data, MDBX_put_flags flags);

    /// <summary>
    /// Same as <see cref="mdbx_put"/>, but the data is the array of two items which <see cref="MDBX_put_flags.MDBX_MULTIPLE"/> needs.
    /// </summary>
    [LibraryImport("mdbx", EntryPoint = "mdbx_put")]
    internal static unsafe partial MDBX_error mdbx_put_multiple(TxnSafeHandle txn, uint dbi, in MDBX_val key, MDBX_val* data, MDBX_put_flags flags);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_get_ex(TxnSafeHandle txn, uint dbi, ref MDBX_val key, out MDBX_val data, out nuint valuesCount);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_break(TxnSafeHandle txn);

    [LibraryImport("mdbx", EntryPoint = "mdbx_txn_break")]
    internal static partial MDBX_error mdbx_txn_break(nint txn);

    [LibraryImport("mdbx")]
    internal static partial nint mdbx_cursor_txn(CursorSafeHandle cursor);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_replace(TxnSafeHandle txn, uint dbi, in MDBX_val key,
        in MDBX_val newData, ref MDBX_val oldData, MDBX_put_flags flags);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_replace(TxnSafeHandle txn, uint dbi, in MDBX_val key,
        nint newData, ref MDBX_val oldData, MDBX_put_flags flags);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_replace(TxnSafeHandle txn, uint dbi, in MDBX_val key,
        in MDBX_val newData, nint oldData, MDBX_put_flags flags);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_replace(TxnSafeHandle txn, uint dbi, in MDBX_val key,
        nint newData, nint oldData, MDBX_put_flags flags);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_open(TxnSafeHandle txn, uint dbi, out CursorSafeHandle cursor);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_close2(nint cursor);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_renew(TxnSafeHandle txn, CursorSafeHandle cursor);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_get(CursorSafeHandle cursor, ref MDBX_val key, ref MDBX_val data, MDBX_cursor_op op);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_put(CursorSafeHandle cursor, in MDBX_val key, ref MDBX_val data, MDBX_put_flags flags);

    /// <summary>
    /// Same as <see cref="mdbx_cursor_put"/>, but the data is the array of two items which
    /// <see cref="MDBX_put_flags.MDBX_MULTIPLE"/> needs.
    /// </summary>
    [LibraryImport("mdbx", EntryPoint = "mdbx_cursor_put")]
    internal static unsafe partial MDBX_error mdbx_cursor_put_multiple(CursorSafeHandle cursor, in MDBX_val key, MDBX_val* data, MDBX_put_flags flags);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_eof(CursorSafeHandle cursor);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_on_first(CursorSafeHandle cursor);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_on_last(CursorSafeHandle cursor);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_on_first_dup(CursorSafeHandle cursor);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_on_last_dup(CursorSafeHandle cursor);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_del(CursorSafeHandle cursor, MDBX_put_flags flags);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_count(CursorSafeHandle cursor, out nuint count);

    [LibraryImport("mdbx")]
    [SuppressGCTransition]
    public static partial nint mdbx_limits_pgsize_min();

    [LibraryImport("mdbx")]
    [SuppressGCTransition]
    public static partial nint mdbx_limits_pgsize_max();

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_stat_ex(EnvSafeHandle env, TxnSafeHandle txn, out MDBX_stat stat, nuint bytes);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_info_ex(EnvSafeHandle env, TxnSafeHandle txn, out MDBX_envinfo info, nuint bytes);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_enumerate_tables(TxnSafeHandle txn, MDBX_table_enum_func func, nint ctx);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_set_geometry(EnvSafeHandle env, nint size_lower, nint size_now,
        nint size_upper, nint growth_step, nint shrink_threshold, nint pagesize);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_get_option(EnvSafeHandle env, MDBX_option option, out ulong value);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_sync_ex(EnvSafeHandle env, [MarshalAs(UnmanagedType.U1)] bool force,
        [MarshalAs(UnmanagedType.U1)] bool nonblock);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_open_for_recovery(EnvSafeHandle env,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string pathname, uint target_meta, [MarshalAs(UnmanagedType.U1)] bool writeable);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_open_for_recoveryW(EnvSafeHandle env,
        [MarshalAs(UnmanagedType.LPWStr)] string pathname, uint target_meta, [MarshalAs(UnmanagedType.U1)] bool writeable);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_defrag(EnvSafeHandle env, nuint defrag_atleast, nuint time_atleast_dot16,
        nuint defrag_enough, nuint time_limit_dot16, nint acceptable_backlash, nint preferred_batch,
        nint progress_callback, nint ctx, out MDBX_defrag_result result);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_reader_check(EnvSafeHandle env, out int dead);

    [LibraryImport("mdbx", EntryPoint = "mdbx_reader_list")]
    public static partial MDBX_error mdbx_reader_list_windows(EnvSafeHandle env, MDBX_reader_list_func_windows func, nint ctx);

    [LibraryImport("mdbx", EntryPoint = "mdbx_reader_list")]
    public static partial MDBX_error mdbx_reader_list_posix(EnvSafeHandle env, MDBX_reader_list_func_posix func, nint ctx);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_set_hsr(EnvSafeHandle env, nint hsr_callback);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_park(TxnSafeHandle txn, [MarshalAs(UnmanagedType.U1)] bool autounpark);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_unpark(TxnSafeHandle txn, [MarshalAs(UnmanagedType.U1)] bool restart_if_ousted);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_dbi_stat(TxnSafeHandle txn, uint dbi, out MDBX_stat stat, nuint bytes);

    [LibraryImport("mdbx")]
    public static unsafe partial MDBX_error mdbx_cursor_get_batch(CursorSafeHandle cursor, out nuint count,
        MDBX_val* pairs, nuint limit, MDBX_cursor_op op);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_bunch_delete(CursorSafeHandle cursor, MDBX_bunch_action action,
        out ulong number_of_affected);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_estimate_move(CursorSafeHandle cursor, ref MDBX_val key, ref MDBX_val data,
        MDBX_cursor_op move_op, out nint distance_items);

    public delegate int MDBX_reader_list_func_windows(nint ctx, int num, int slot, uint pid, uint thread, ulong txnid,
        ulong lag, nuint bytes_used, nuint bytes_retained);

    public delegate int MDBX_reader_list_func_posix(nint ctx, int num, int slot, int pid, nuint thread, ulong txnid,
        ulong lag, nuint bytes_used, nuint bytes_retained);

    public delegate int MDBX_hsr_func_windows(nint env, nint txn, uint pid, uint tid, ulong laggard, uint gap, nuint space,
        int retry);

    public delegate int MDBX_hsr_func_posix(nint env, nint txn, int pid, nuint tid, ulong laggard, uint gap, nuint space,
        int retry);

    /* The "don't change `logger`" value for mdbx_setup_debug() and mdbx_setup_debug_nofmt() */
    public const nint MDBX_LOGGER_DONTCHANGE = -1;

    /* \brief Setups global log-level, debug options and logger for format string and `va_list`.
     *
     * The delegate must be kept alive while the logger is installed.
     * The `args` is a native `va_list`, which can't be consumed portably from .NET,
     * so prefer mdbx_setup_debug_nofmt() to receive messages.
     *
     * \returns A non-negative value on success, in which the previous value `debug_flags` is in 0-15 bits,
     *          and `log_level` is in 16-31 bits.
     *          Otherwise, a negative value will be returned, indicating that some parameters are invalid. */
    [LibraryImport("mdbx")]
    public static partial int mdbx_setup_debug(MDBX_log_level log_level, MDBX_debug_flags debug_flags, MDBX_debug_func? logger);

    /* Overload to pass \ref MDBX_LOGGER_DONTCHANGE as `logger`. */
    [LibraryImport("mdbx")]
    public static partial int mdbx_setup_debug(MDBX_log_level log_level, MDBX_debug_flags debug_flags, nint logger);

    /* \brief Setups global log-level, debug options, buffer and logger for plain preformatted messages.
     *
     * The delegate must be kept alive, and `logger_buffer` must stay allocated at a fixed address,
     * while the logger is installed.
     *
     * \returns The same as mdbx_setup_debug(). */
    [LibraryImport("mdbx")]
    public static partial int mdbx_setup_debug_nofmt(MDBX_log_level log_level, MDBX_debug_flags debug_flags,
        MDBX_debug_func_nofmt? logger, nint logger_buffer, nuint logger_buffer_size);

    public delegate void MDBX_debug_func(MDBX_log_level log_level, nint function, int line, nint fmt, nint args);

    public delegate void MDBX_debug_func_nofmt(MDBX_log_level log_level, nint function, int line, nint msg, uint length);

    public delegate int MDBX_table_enum_func(nint ctx, nint txn, in MDBX_val name, MDBX_db_flags flags, in MDBX_stat stat, uint dbi);
}
