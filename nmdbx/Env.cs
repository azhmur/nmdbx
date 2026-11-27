using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace libmdbx;

public sealed class Env : IDisposable
{
    private readonly EnvSafeHandle safeHandle;
    private Delegate? handleSlowReaders;

    public Env()
    {

        Native.mdbx_env_create(out this.safeHandle);
    }

    public static nint mdbx_limits_pgsize_min => Native.mdbx_limits_pgsize_min();

    public static nint mdbx_limits_pgsize_max => Native.mdbx_limits_pgsize_max();

    public EnvSafeHandle Handle => this.safeHandle;

    public void Dispose() => this.safeHandle.Dispose();

    /// <summary>The flags used by <see cref="Open"/> by default, same as in the C++ API of libmdbx.</summary>
    public const MDBX_env_flags DefaultOpenFlags =
        MDBX_env_flags.MDBX_NOSUBDIR | MDBX_env_flags.MDBX_WRITEMAP | MDBX_env_flags.MDBX_ACCEDE;

    /// <summary>The permissions of created files used by <see cref="Open"/> by default (0640).</summary>
    public const UnixFileMode DefaultFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;

    /// <summary>Opens the environment, creating the database if it does not exist.</summary>
    /// <param name="path">
    /// The database file, or its directory if <paramref name="flags"/> don't include <see cref="MDBX_env_flags.MDBX_NOSUBDIR"/>.
    /// </param>
    /// <param name="flags">
    /// The given value replaces <see cref="DefaultOpenFlags"/> as a whole, it is not combined with them.
    /// Note that the default <see cref="MDBX_env_flags.MDBX_WRITEMAP"/> is incompatible with nested transactions.
    /// </param>
    /// <param name="mode">The permissions of created files, ignored on Windows.</param>
    public void Open(string path, MDBX_env_flags flags = DefaultOpenFlags, UnixFileMode mode = DefaultFileMode)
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

    /// <summary>Deletes the database, if it exists.</summary>
    /// <returns>false if there was nothing to delete.</returns>
    public static bool Remove(string path, MDBX_env_delete_mode mode = MDBX_env_delete_mode.MDBX_ENV_JUST_DELETE)
    {
        var errorCode = OperatingSystem.IsWindows()
            ? Native.mdbx_env_deleteW(path, mode)
            : Native.mdbx_env_delete(path, mode);

        if (errorCode == MDBX_error.MDBX_RESULT_TRUE)
        {
            return false;
        }

        Exceptions.ThrowOnError(errorCode);
        return true;
    }

    /// <summary>
    /// Sets the size limits of the database. May be called before <see cref="Open"/> or on an open environment.
    /// All sizes are in bytes, <c>-1</c> keeps the current or the default value.
    /// </summary>
    public void SetGeometry(nint sizeLower = -1, nint sizeNow = -1, nint sizeUpper = -1, nint growthStep = -1,
        nint shrinkThreshold = -1, nint pageSize = -1)
    {
        Exceptions.ThrowOnError(Native.mdbx_env_set_geometry(this.Handle, sizeLower, sizeNow, sizeUpper, growthStep,
            shrinkThreshold, pageSize));
    }

    public ulong GetOption(MDBX_option option)
    {
        Exceptions.ThrowOnError(Native.mdbx_env_get_option(this.Handle, option, out var value));

        return value;
    }

    /// <summary>Flushes the data to disk.</summary>
    /// <returns>false if there was nothing to flush.</returns>
    public bool Sync(bool force = true, bool nonBlocking = false)
    {
        var errorCode = Native.mdbx_env_sync_ex(this.Handle, force, nonBlocking);

        if (errorCode == MDBX_error.MDBX_RESULT_TRUE)
        {
            return false;
        }

        Exceptions.ThrowOnError(errorCode);
        return true;
    }

    /// <summary>Opens the database in the recovery mode, using the given meta-page (0..2).</summary>
    public void OpenForRecovery(string path, uint targetMeta, bool writeable)
    {
        Exceptions.ThrowOnError(OperatingSystem.IsWindows()
            ? Native.mdbx_env_open_for_recoveryW(this.Handle, path, targetMeta, writeable)
            : Native.mdbx_env_open_for_recovery(this.Handle, path, targetMeta, writeable));
    }

    /// <summary>Defragments the database. See <c>mdbx_env_defrag()</c> of libmdbx for the parameters.</summary>
    /// <param name="timeAtLeastDot16">In 1/65536 fractions of a second.</param>
    /// <param name="timeLimitDot16">In 1/65536 fractions of a second.</param>
    public MDBX_defrag_result Defrag(nuint defragAtLeast = 0, nuint timeAtLeastDot16 = 0, nuint defragEnough = 0,
        nuint timeLimitDot16 = 0, nint acceptableBacklash = -1, nint preferredBatch = -1)
    {
        var errorCode = Native.mdbx_env_defrag(this.Handle, defragAtLeast, timeAtLeastDot16, defragEnough,
            timeLimitDot16, acceptableBacklash, preferredBatch, 0, 0, out var result);

        if (errorCode != MDBX_error.MDBX_RESULT_TRUE)
        {
            Exceptions.ThrowOnError(errorCode);
        }

        return result;
    }

    /// <summary>Clears the slots of dead readers.</summary>
    /// <returns>The number of cleared slots.</returns>
    public int CheckReaders()
    {
        var errorCode = Native.mdbx_reader_check(this.Handle, out var dead);

        if (errorCode != MDBX_error.MDBX_RESULT_TRUE)
        {
            Exceptions.ThrowOnError(errorCode);
        }

        return dead;
    }

    /// <summary>Returns the used slots of the reader lock table.</summary>
    public IReadOnlyList<ReaderInfo> EnumerateReaders()
    {
        var readers = new List<ReaderInfo>();

        var errorCode = OperatingSystem.IsWindows()
            ? Native.mdbx_reader_list_windows(this.Handle, (_, num, slot, pid, thread, txnid, lag, used, retained) =>
            {
                readers.Add(new ReaderInfo(num, slot, pid, thread, txnid, lag, used, retained));
                return 0;
            }, 0)
            : Native.mdbx_reader_list_posix(this.Handle, (_, num, slot, pid, thread, txnid, lag, used, retained) =>
            {
                readers.Add(new ReaderInfo(num, slot, (ulong)pid, thread, txnid, lag, used, retained));
                return 0;
            }, 0);

        // MDBX_RESULT_TRUE means that the table is empty.
        if (errorCode != MDBX_error.MDBX_RESULT_TRUE)
        {
            Exceptions.ThrowOnError(errorCode);
        }

        return readers;
    }

    /// <summary>
    /// Sets the callback which is invoked when the database is full because of readers holding old snapshots,
    /// or removes it if <c>null</c>.
    /// </summary>
    /// <remarks>
    /// An exception can't pass through the native code, so one thrown by the callback is treated as its failure.
    /// </remarks>
    public void SetHandleSlowReaders(HandleSlowReaders? callback)
    {
        Delegate? native = null;

        if (callback is not null)
        {
            int Invoke(ulong pid, ulong tid, ulong laggard, uint gap, nuint space, int retry)
            {
                try
                {
                    return callback(pid, tid, laggard, gap, space, retry);
                }
                catch (Exception)
                {
                    return -2;
                }
            }

            native = OperatingSystem.IsWindows()
                ? new Native.MDBX_hsr_func_windows((_, _, pid, tid, laggard, gap, space, retry)
                    => Invoke(pid, tid, laggard, gap, space, retry))
                : new Native.MDBX_hsr_func_posix((_, _, pid, tid, laggard, gap, space, retry)
                    => Invoke((ulong)pid, tid, laggard, gap, space, retry));
        }

        var pointer = native is null ? 0 : Marshal.GetFunctionPointerForDelegate(native);

        Exceptions.ThrowOnError(Native.mdbx_env_set_hsr(this.Handle, pointer));

        // Keeps the delegate alive while the library holds the pointer to it.
        this.handleSlowReaders = native;
    }

    public void SetOption(MDBX_option option, ulong value)
    {
        Exceptions.ThrowOnError(Native.mdbx_env_set_option(this.Handle, option, value));
    }

    /// <summary>Starts a read-only transaction.</summary>
    public Txn StartRead() => new(this, MDBX_txn_flags.MDBX_TXN_RDONLY);

    /// <summary>Starts a read-write transaction.</summary>
    /// <param name="dontWait">Whether to fail instead of blocking while another write transaction is active.</param>
    /// <exception cref="ApplicationException">
    /// Another write transaction is active and <paramref name="dontWait"/> is set, or another error occurred.
    /// </exception>
    public Txn StartWrite(bool dontWait = false)
        => new(this, dontWait ? MDBX_txn_flags.MDBX_TXN_TRY : MDBX_txn_flags.MDBX_TXN_READWRITE);

    /// <summary>Starts a read-write transaction nested into the given one.</summary>
    public Txn StartWrite(Txn parent) => new(this, MDBX_txn_flags.MDBX_TXN_READWRITE, parent.Handle);

    public MDBX_stat GetStats()
    {
        Exceptions.ThrowOnError(Native.mdbx_env_stat_ex(this.Handle, TxnSafeHandle.Zero, out var stat, (nuint)Unsafe.SizeOf<MDBX_stat>()));

        return stat;
    }

    public MDBX_envinfo GetInfo()
    {
        Exceptions.ThrowOnError(Native.mdbx_env_info_ex(this.Handle, TxnSafeHandle.Zero, out var info, (nuint)Unsafe.SizeOf<MDBX_envinfo>()));

        return info;
    }
}
