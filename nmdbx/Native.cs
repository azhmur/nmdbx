using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace libmdbx;

[SuppressMessage("Style", "IDE1006:Naming Styles", Justification = "<Pending>")]
public static partial class Native
{
    [LibraryImport("mdbx")]
    [SuppressGCTransition]
    public static partial MDBX_error mdbx_env_create(out EnvSafeHandle env);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_close_ex(nint env, [MarshalAs(UnmanagedType.Bool)] bool dont_sync);
    
    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_open(EnvSafeHandle env, [MarshalAs(UnmanagedType.LPStr)] string pathname, MDBX_env_flags flags, ushort mode);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_openW(EnvSafeHandle env, [MarshalAs(UnmanagedType.LPWStr)] string pathname, MDBX_env_flags flags, ushort mode);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_delete([MarshalAs(UnmanagedType.LPStr)] string pathname, MDBX_env_delete_mode mode);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_deleteW([MarshalAs(UnmanagedType.LPWStr)] string pathname, MDBX_env_delete_mode mode);

    [LibraryImport("mdbx")]
    [SuppressGCTransition]
    public static partial nint mdbx_strerror(MDBX_error errnum);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_dbi_open(TxnSafeHandle txn, [MarshalAs(UnmanagedType.LPStr)] string name, MDBX_db_flags flags, out uint dbi);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_dbi_close(EnvSafeHandle env, nint dbi);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_begin_ex(EnvSafeHandle env, TxnSafeHandle parent, MDBX_txn_flags flags, out TxnSafeHandle txn, nint context);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_commit_ex(TxnSafeHandle txn, nint latency);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_txn_abort(nint txn);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_get(TxnSafeHandle txn, uint dbi, in MDBX_val key, out MDBX_val data);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_set_option(EnvSafeHandle env, MDBX_option option, ulong value);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_put(TxnSafeHandle txn, uint dbi, in MDBX_val key, in MDBX_val data, MDBX_put_flags flags);

    [LibraryImport("mdbx")]
    public static partial nint mdbx_limits_pgsize_min();

    [LibraryImport("mdbx")]
    public static partial nint mdbx_limits_pgsize_max();

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_stat_ex(EnvSafeHandle env, TxnSafeHandle txn, out MDBX_stat stat, nuint bytes);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_env_info_ex(EnvSafeHandle env, TxnSafeHandle txn, out MDBX_envinfo info, nuint bytes);

    [LibraryImport("mdbx")]
    public static partial MDBX_error mdbx_enumerate_tables(TxnSafeHandle txn, MDBX_table_enum_func func, nint ctx);

    public delegate int MDBX_table_enum_func(nint ctx, nint txn, in MDBX_val name, MDBX_db_flags flags, in MDBX_stat stat, uint dbi);
}
