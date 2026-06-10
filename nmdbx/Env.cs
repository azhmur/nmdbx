using System.Runtime.CompilerServices;

namespace libmdbx;

public sealed class Env : IDisposable
{
    private readonly EnvSafeHandle safeHandle;

    public Env()
    {

        Native.mdbx_env_create(out this.safeHandle);
    }

    public static nint mdbx_limits_pgsize_min => Native.mdbx_limits_pgsize_min();

    public static nint mdbx_limits_pgsize_max => Native.mdbx_limits_pgsize_max();

    public EnvSafeHandle Handle => this.safeHandle;

    public void Dispose() => this.safeHandle.Dispose();

    public void Open(string path, MDBX_env_flags flags, UnixFileMode mode)
    {
        if (OperatingSystem.IsWindows())
        {
            Exceptions.ThrowOnError(Native.mdbx_env_openW(this.safeHandle, path, flags, (ushort)mode));
        }
        else
        {
            Exceptions.ThrowOnError(Native.mdbx_env_open(this.safeHandle, path, flags, (ushort)mode));
        }
    }

    public static void Delete(string path, MDBX_env_delete_mode mode)
    {
        if (OperatingSystem.IsWindows())
        {
            Exceptions.ThrowOnError(Native.mdbx_env_deleteW(path, mode));
        }
        else
        {
            Exceptions.ThrowOnError(Native.mdbx_env_delete(path, mode));
        }
    }

    public void SetOption(MDBX_option option, ulong value)
    {
        Exceptions.ThrowOnError(Native.mdbx_env_set_option(this.Handle, option, value));
    }

    public MDBX_stat GetStats()
    {
        Exceptions.ThrowOnError(Native.mdbx_env_stat_ex(this.Handle, TxnSafeHandle.Zero, out var stat, (nuint)Unsafe.SizeOf<MDBX_stat>()));

        return stat;
    }

    public MDBX_envinfo GetInfo()
    {
        Exceptions.ThrowOnError(Native.mdbx_env_info_ex(this.Handle, TxnSafeHandle.Zero, out var info, (nuint)352/*Unsafe.SizeOf<MDBX_envinfo>()*/));

        return info;
    }
}
