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
    public static partial MDBX_error mdbx_txn_abort_ex(nint txn, out MDBX_commit_latency latency);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_reset(TxnSafeHandle txn);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_renew(TxnSafeHandle txn);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_checkpoint(TxnSafeHandle txn, MDBX_txn_flags weakening_durability, nint latency);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_checkpoint(TxnSafeHandle txn, MDBX_txn_flags weakening_durability,
        out MDBX_commit_latency latency);

    /// <summary>Takes the raw handle, since it replaces the transaction with a new one.</summary>
    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_commit_embark_read(ref nint ptxn, nint latency);

    /// <summary>Takes the raw handle, since it replaces the transaction with a new one.</summary>
    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_commit_embark_read(ref nint ptxn, out MDBX_commit_latency latency);

    /// <summary>Takes the raw handles, since it replaces the read transaction with a write one.</summary>
    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_amend(nint read_txn, ref nint ptr_write_txn, MDBX_txn_flags flags, nint context);

    [LibraryImport("mdbx")]
    public static partial nint mdbx_txn_get_userctx(TxnSafeHandle txn);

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

    /// <summary>Returns an invalid handle on failure.</summary>
    [LibraryImport("mdbx")]
    public static partial CursorSafeHandle mdbx_cursor_create(nint context);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_copy(CursorSafeHandle src, CursorSafeHandle dest);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_bind(TxnSafeHandle txn, CursorSafeHandle cursor, uint dbi);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_unbind(CursorSafeHandle cursor);

    [LibraryImport("mdbx")]
    public static partial uint mdbx_cursor_dbi(CursorSafeHandle cursor);

    [LibraryImport("mdbx")]
    public static partial int mdbx_cursor_compare(CursorSafeHandle left, CursorSafeHandle right,
        [MarshalAs(UnmanagedType.U1)] bool ignore_multival);

    /// <summary>Takes raw handles, since either cursor may be null for the beginning or the end of the table.</summary>
    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_distance(nint first, nint last, out nint distance, uint deepness);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_scroll(CursorSafeHandle cursor, nint amount, uint deepness);

    /// <summary>Takes raw handles, since either bound may be null for the beginning or the end of the table.</summary>
    [LibraryImport("mdbx")]
    public static unsafe partial MDBX_error mdbx_cursor_distribute(nint first, nint last, nint* array, nint count, uint deepness);

    /// <summary>The predicate is a <c>delegate* unmanaged&lt;nint, MDBX_val*, MDBX_val*, nint, int&gt;</c>.</summary>
    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_cursor_scan(CursorSafeHandle cursor, nint predicate, nint context,
        MDBX_cursor_op start_op, MDBX_cursor_op turn_op, nint arg);

    /// <summary>The predicate is a <c>delegate* unmanaged&lt;nint, MDBX_val*, MDBX_val*, nint, int&gt;</c>.</summary>
    [LibraryImport("mdbx")]
    public static unsafe partial MDBX_error mdbx_cursor_scan_from(CursorSafeHandle cursor, nint predicate, nint context,
        MDBX_cursor_op from_op, MDBX_val* from_key, MDBX_val* from_value, MDBX_cursor_op turn_op, nint arg);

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
    [SuppressGCTransition]
    public static partial nint mdbx_limits_keysize_max(nint pagesize, MDBX_db_flags flags);

    [LibraryImport("mdbx")]
    [SuppressGCTransition]
    public static partial nint mdbx_limits_valsize_max(nint pagesize, MDBX_db_flags flags);

    [LibraryImport("mdbx")]
    public static partial int mdbx_env_get_maxkeysize_ex(EnvSafeHandle env, MDBX_db_flags flags);

    [LibraryImport("mdbx")]
    public static partial int mdbx_env_get_maxvalsize_ex(EnvSafeHandle env, MDBX_db_flags flags);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_dbi_dupsort_depthmask(TxnSafeHandle txn, uint dbi, out uint mask);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_stat_ex(EnvSafeHandle env, TxnSafeHandle txn, out MDBX_stat stat, nuint bytes);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_info_ex(EnvSafeHandle env, TxnSafeHandle txn, out MDBX_envinfo info, nuint bytes);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_copy(EnvSafeHandle env, [MarshalAs(UnmanagedType.LPUTF8Str)] string dest, MDBX_copy_flags flags);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_copyW(EnvSafeHandle env, [MarshalAs(UnmanagedType.LPWStr)] string dest, MDBX_copy_flags flags);

    /// <summary>The Windows variant of <c>mdbx_env_copy2fd</c>, where the file handle is a HANDLE.</summary>
    [LibraryImport("mdbx", EntryPoint = "mdbx_env_copy2fd")]
    public static partial MDBX_error mdbx_env_copy2fd_windows(EnvSafeHandle env, nint fd, MDBX_copy_flags flags);

    /// <summary>The POSIX variant of <c>mdbx_env_copy2fd</c>, where the file handle is an int file descriptor.</summary>
    [LibraryImport("mdbx", EntryPoint = "mdbx_env_copy2fd")]
    public static partial MDBX_error mdbx_env_copy2fd_posix(EnvSafeHandle env, int fd, MDBX_copy_flags flags);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_set_flags(EnvSafeHandle env, MDBX_env_flags flags, [MarshalAs(UnmanagedType.U1)] bool onoff);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_get_flags(EnvSafeHandle env, out MDBX_env_flags flags);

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

    /// <summary>The keys and values are pointers to <see cref="MDBX_val"/>, which may be null.</summary>
    [LibraryImport("mdbx")]
    public static unsafe partial MDBX_error mdbx_estimate_range(TxnSafeHandle txn, uint dbi, MDBX_val* begin_key,
        MDBX_val* begin_data, MDBX_val* end_key, MDBX_val* end_data, out nint distance_items);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_dbi_flags_ex(TxnSafeHandle txn, uint dbi, out MDBX_db_flags flags, out MDBX_dbi_state state);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_dbi_sequence(TxnSafeHandle txn, uint dbi, out ulong result, ulong increment);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_canary_put(TxnSafeHandle txn, in MDBX_canary canary);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_canary_get(TxnSafeHandle txn, out MDBX_canary canary);

    [LibraryImport("mdbx")]
    public static partial int mdbx_cmp(TxnSafeHandle txn, uint dbi, in MDBX_val a, in MDBX_val b);

    [LibraryImport("mdbx")]
    public static partial int mdbx_dcmp(TxnSafeHandle txn, uint dbi, in MDBX_val a, in MDBX_val b);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_dbi_open2(TxnSafeHandle txn, in MDBX_val name, MDBX_db_flags flags, out uint dbi);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_dbi_rename2(TxnSafeHandle txn, uint dbi, in MDBX_val name);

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
