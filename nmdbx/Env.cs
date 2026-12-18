using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace nmdbx;

/// <summary>A libmdbx database environment.</summary>
/// <remarks>
/// Dispose all cursors and finish all transactions before closing or disposing the environment.
/// Closing releases the database's memory mapping, so using a live transaction or cursor afterward can crash the process.
/// </remarks>
public sealed class Env : IDisposable
{
    // The slow-reader callbacks of the environments, by their native pointers, which the native callback receives.
    // Weak, so a forgotten environment isn't kept alive through its callback: the environment holds it strongly.
    private static readonly ConcurrentDictionary<nint, WeakReference<HandleSlowReaders>> slowReaderCallbacks = new();

    private readonly EnvSafeHandle safeHandle;
    private HandleSlowReaders? handleSlowReaders;

    /// <summary>Creates an environment which is not opened yet, see <see cref="Open"/>.</summary>
    public Env()
    {
        Exceptions.ThrowOnError(Native.mdbx_env_create(out this.safeHandle));
    }

    /// <summary>
    /// Opens the environment, creating the database if it does not exist, same as the constructor of
    /// <c>mdbx::env_managed</c> with <c>create_parameters</c>.
    /// </summary>
    /// <param name="path">
    /// The database file, or its directory if <see cref="CreateParameters.UseSubdirectory"/> is set.
    /// </param>
    /// <param name="accede">Whether to accept the flags with which the database is already opened by other processes.</param>
    public Env(string path, CreateParameters create, OperateParameters operate, bool accede = true)
        : this()
    {
        try
        {
            this.Setup(operate);
            this.SetGeometry(create.Geometry);
            this.Open(path, operate.MakeFlags(accede, create.UseSubdirectory), create.FileModeBits);
        }
        catch
        {
            this.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Opens an existing database, without creating it, same as the constructor of <c>mdbx::env_managed</c>
    /// without <c>create_parameters</c>.
    /// </summary>
    /// <param name="accede">Whether to accept the flags with which the database is already opened by other processes.</param>
    public Env(string path, OperateParameters operate, bool accede = true)
        : this()
    {
        try
        {
            this.Setup(operate);
            this.Open(path, operate.MakeFlags(accede), UnixFileMode.None);
        }
        catch
        {
            this.Dispose();
            throw;
        }
    }

    /// <summary>The minimal page size supported by libmdbx.</summary>
    public static nint PageSizeMin => Native.mdbx_limits_pgsize_min();

    /// <summary>The maximal page size supported by libmdbx.</summary>
    public static nint PageSizeMax => Native.mdbx_limits_pgsize_max();

    // The limits of the sizes of keys and values, same as mdbx::env::limits of the C++ API.

    /// <summary>
    /// Returns the maximal key size in bytes for the page size and the map flags.
    /// Same as <c>env::limits::key_max()</c> of the C++ API.
    /// </summary>
    /// <param name="pageSize">The page size, or -1 for the default one.</param>
    /// <param name="flags">
    /// The flags of the map. Multi-value maps (<see cref="MDBX_db_flags.MDBX_DUPSORT"/>) have shorter keys.
    /// </param>
    /// <exception cref="ArgumentException">The page size or the flags are invalid.</exception>
    public static nint KeyMax(nint pageSize, MDBX_db_flags flags)
        => CheckLimit(Native.mdbx_limits_keysize_max(pageSize, flags));

    /// <inheritdoc cref="KeyMax(nint, MDBX_db_flags)"/>
    /// <param name="pageSize">The page size, or -1 for the default one.</param>
    /// <param name="mode">The kind of keys of the map.</param>
    public static nint KeyMax(nint pageSize, KeyMode mode) => KeyMax(pageSize, (MDBX_db_flags)mode);

    /// <summary>
    /// Returns the maximal value size in bytes for the page size and the map flags.
    /// Same as <c>env::limits::value_max()</c> of the C++ API.
    /// </summary>
    /// <param name="pageSize">The page size, or -1 for the default one.</param>
    /// <param name="flags">The flags of the map. Multi-value maps have much shorter values.</param>
    /// <exception cref="ArgumentException">The page size or the flags are invalid.</exception>
    public static nint ValueMax(nint pageSize, MDBX_db_flags flags)
        => CheckLimit(Native.mdbx_limits_valsize_max(pageSize, flags));

    /// <inheritdoc cref="ValueMax(nint, MDBX_db_flags)"/>
    /// <param name="pageSize">The page size, or -1 for the default one.</param>
    /// <param name="mode">The kind of values of the map.</param>
    public static nint ValueMax(nint pageSize, ValueMode mode) => ValueMax(pageSize, (MDBX_db_flags)mode);

    /// <summary>
    /// Returns the maximal key size in bytes for the map flags, with the page size of this environment.
    /// Same as <c>env::key_max()</c> of the C++ API.
    /// </summary>
    /// <param name="flags">
    /// The flags of the map. Multi-value maps (<see cref="MDBX_db_flags.MDBX_DUPSORT"/>) have shorter keys.
    /// </param>
    /// <exception cref="ArgumentException">The flags are invalid.</exception>
    public nint KeyMax(MDBX_db_flags flags) => CheckLimit(Native.mdbx_env_get_maxkeysize_ex(this.Handle, flags));

    /// <inheritdoc cref="KeyMax(MDBX_db_flags)"/>
    /// <param name="mode">The kind of keys of the map.</param>
    public nint KeyMax(KeyMode mode) => this.KeyMax((MDBX_db_flags)mode);

    /// <summary>
    /// Returns the maximal value size in bytes for the map flags, with the page size of this environment.
    /// Same as <c>env::value_max()</c> of the C++ API.
    /// </summary>
    /// <param name="flags">The flags of the map. Multi-value maps have much shorter values.</param>
    /// <exception cref="ArgumentException">The flags are invalid.</exception>
    public nint ValueMax(MDBX_db_flags flags) => CheckLimit(Native.mdbx_env_get_maxvalsize_ex(this.Handle, flags));

    /// <inheritdoc cref="ValueMax(MDBX_db_flags)"/>
    /// <param name="mode">The kind of values of the map.</param>
    public nint ValueMax(ValueMode mode) => this.ValueMax((MDBX_db_flags)mode);

    /// <summary>libmdbx returns -1 for invalid arguments of the limits, where the C++ API throws EINVAL.</summary>
    private static nint CheckLimit(nint result)
        => result >= 0 ? result : throw new ArgumentException("Invalid page size or map flags for libmdbx limits.");

    public EnvSafeHandle Handle => this.safeHandle;

    /// <summary>Closes the environment.</summary>
    /// <remarks>
    /// Dispose all cursors and finish all transactions first. Use <see cref="Close"/> to receive native close errors.
    /// </remarks>
    public void Dispose()
    {
        ForgetSlowReaders(this.safeHandle);
        this.safeHandle.Dispose();
    }

    /// <summary>Closes the environment and reports native close errors.</summary>
    /// <param name="dontSync">Whether to skip flushing the data to disk.</param>
    /// <exception cref="SomethingBusyException">
    /// A write transaction is active on another thread. The environment remains open, so the close can be retried
    /// after the writer finishes.
    /// </exception>
    /// <remarks>
    /// Dispose all cursors and finish all transactions before calling this method.
    /// Let other operations on the environment finish before closing it from a single thread.
    /// If the environment is already closed, this method returns immediately.
    /// </remarks>
    public void Close(bool dontSync = false)
    {
        if (this.safeHandle.IsClosed || this.safeHandle.IsInvalid)
        {
            return;
        }

        var errorCode = Native.mdbx_env_close_ex(this.safeHandle.DangerousGetHandle(), dontSync);

        // Except for MDBX_BUSY, the environment is released even if an error is returned.
        if (errorCode != MDBX_error.MDBX_BUSY)
        {
            ForgetSlowReaders(this.safeHandle);
            this.safeHandle.SetHandleAsInvalid();
        }

        Exceptions.ThrowOnError(errorCode);
    }

    /// <summary>The flags which correspond to the default <see cref="OperateParameters"/> of the C++ API.</summary>
    public const MDBX_env_flags DefaultOpenFlags =
        MDBX_env_flags.MDBX_NOSUBDIR | MDBX_env_flags.MDBX_WRITEMAP | MDBX_env_flags.MDBX_ACCEDE;

    /// <summary>The permissions of created files used by default (0640).</summary>
    public const UnixFileMode DefaultFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;

    /// <summary>
    /// Opens the environment with the flags of the C API, creating the database if it does not exist.
    /// The constructors which take <see cref="OperateParameters"/> are the counterpart of the C++ API.
    /// </summary>
    /// <param name="path">
    /// The database file, or its directory if <paramref name="flags"/> don't include <see cref="MDBX_env_flags.MDBX_NOSUBDIR"/>.
    /// </param>
    /// <param name="flags">
    /// See <see cref="DefaultOpenFlags"/>. Note that <see cref="MDBX_env_flags.MDBX_WRITEMAP"/> is incompatible
    /// with nested transactions.
    /// </param>
    /// <param name="mode">The permissions of created files, ignored on Windows. Zero prevents creating the database.</param>
    public void Open(string path, MDBX_env_flags flags, UnixFileMode mode = DefaultFileMode)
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
    /// </summary>
    public Env SetGeometry(Geometry geometry)
    {
        Exceptions.ThrowOnError(Native.mdbx_env_set_geometry(this.Handle, geometry.SizeLower, geometry.SizeNow,
            geometry.SizeUpper, geometry.GrowthStep, geometry.ShrinkThreshold, geometry.PageSize));

        return this;
    }

    /// <summary>Returns the value of the runtime option.</summary>
    public ulong GetExtraOption(ExtraRuntimeOption option)
    {
        Exceptions.ThrowOnError(Native.mdbx_env_get_option(this.Handle, (MDBX_option)option, out var value));

        return value;
    }

    /// <summary>Sets the value of the runtime option.</summary>
    public Env SetExtraOption(ExtraRuntimeOption option, ulong value)
    {
        Exceptions.ThrowOnError(Native.mdbx_env_set_option(this.Handle, (MDBX_option)option, value));

        return this;
    }

    /// <summary>The maximum number of named maps (tables).</summary>
    public uint GetMaxMaps() => (uint)this.GetExtraOption(ExtraRuntimeOption.MaxMaps);

    /// <summary>The maximum number of reader slots.</summary>
    public uint GetMaxReaders() => (uint)this.GetExtraOption(ExtraRuntimeOption.MaxReaders);

    /// <summary>
    /// The amount of unsynced data which triggers flushing to disk in the lazy durability modes, 0 means none.
    /// </summary>
    public nuint GetSyncThreshold() => (nuint)this.GetExtraOption(ExtraRuntimeOption.SyncBytes);

    /// <inheritdoc cref="GetSyncThreshold"/>
    public Env SetSyncThreshold(nuint bytes) => this.SetExtraOption(ExtraRuntimeOption.SyncBytes, bytes);

    /// <summary>
    /// The period after which unsynced data is flushed to disk in the lazy durability modes, zero means none.
    /// </summary>
    public TimeSpan GetSyncPeriod() => TimeSpan.FromSeconds(this.GetExtraOption(ExtraRuntimeOption.SyncPeriod) / 65536.0);

    /// <inheritdoc cref="GetSyncPeriod"/>
    public Env SetSyncPeriod(TimeSpan period)
        => this.SetExtraOption(ExtraRuntimeOption.SyncPeriod, (ulong)Math.Round(period.TotalSeconds * 65536));

    /// <summary>Flushes the data to disk.</summary>
    /// <param name="force">Whether to flush regardless of the durability mode and the thresholds.</param>
    /// <param name="nonBlock">Whether to skip flushing instead of waiting for a lock.</param>
    /// <returns>false if there was nothing to flush.</returns>
    public bool SyncToDisk(bool force = true, bool nonBlock = false)
    {
        var errorCode = Native.mdbx_env_sync_ex(this.Handle, force, nonBlock);

        if (errorCode == MDBX_error.MDBX_RESULT_TRUE)
        {
            return false;
        }

        Exceptions.ThrowOnError(errorCode);
        return true;
    }

    /// <summary>Flushes the data to disk if it is required by the thresholds, without waiting for a lock.</summary>
    public bool PollSyncToDisk() => this.SyncToDisk(false, true);

    /// <summary>Opens the database in the recovery mode, using the given meta-page (0..2).</summary>
    public static Env OpenForRecovery(string path, uint targetMeta, bool writeable)
    {
        var env = new Env();

        try
        {
            Exceptions.ThrowOnError(OperatingSystem.IsWindows()
                ? Native.mdbx_env_open_for_recoveryW(env.Handle, path, targetMeta, writeable)
                : Native.mdbx_env_open_for_recovery(env.Handle, path, targetMeta, writeable));

            return env;
        }
        catch
        {
            env.Dispose();
            throw;
        }
    }

    /// <summary>Restores the environment in a child process after <c>fork()</c>.</summary>
    public void ResurrectAfterFork()
    {
        Exceptions.ThrowOnError(Native.mdbx_env_resurrect_after_fork(this.Handle));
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
        var env = this.safeHandle.DangerousGetHandle();
        if (callback is null)
        {
            Exceptions.ThrowOnError(Native.mdbx_env_set_hsr(this.Handle, 0));
            slowReaderCallbacks.TryRemove(env, out _);
            this.handleSlowReaders = null;
            return;
        }

        // Before the native callback is set, which looks the managed one up.
        this.handleSlowReaders = callback;
        slowReaderCallbacks[env] = new WeakReference<HandleSlowReaders>(callback);
        Exceptions.ThrowOnError(Native.mdbx_env_set_hsr(this.Handle, SlowReadersPointer()));
    }

    /// <summary>Removes the slow-reader callback of a closing environment, whose pointer a new one can get.</summary>
    internal static void ForgetSlowReaders(SafeHandle env)
    {
        if (!env.IsInvalid && !env.IsClosed)
        {
            ForgetSlowReaders(env.DangerousGetHandle());
        }
    }

    /// <inheritdoc cref="ForgetSlowReaders(SafeHandle)"/>
    internal static void ForgetSlowReaders(nint env) => slowReaderCallbacks.TryRemove(env, out _);

    // The native callback of the platform: pid_t and the thread ID differ in size between Windows and POSIX.
    private static unsafe nint SlowReadersPointer() => OperatingSystem.IsWindows()
        ? (nint)(delegate* unmanaged<nint, nint, uint, uint, ulong, uint, nuint, int, int>)&SlowReadersWindows
        : (nint)(delegate* unmanaged<nint, nint, int, nuint, ulong, uint, nuint, int, int>)&SlowReadersPosix;

    [UnmanagedCallersOnly]
    private static int SlowReadersWindows(nint env, nint txn, uint pid, uint tid, ulong laggard, uint gap, nuint space, int retry)
        => InvokeSlowReaders(env, pid, tid, laggard, gap, space, retry);

    [UnmanagedCallersOnly]
    private static int SlowReadersPosix(nint env, nint txn, int pid, nuint tid, ulong laggard, uint gap, nuint space, int retry)
        => InvokeSlowReaders(env, (ulong)pid, tid, laggard, gap, space, retry);

    private static int InvokeSlowReaders(nint env, ulong pid, ulong tid, ulong laggard, uint gap, nuint space, int retry)
    {
        // An exception can't pass through the native code: it's the callback's failure. Without a callback, which
        // was just removed, the writer gives up.
        try
        {
            return slowReaderCallbacks.TryGetValue(env, out var reference) && reference.TryGetTarget(out var callback)
                ? callback(pid, tid, laggard, gap, space, retry)
                : -1;
        }
        catch (Exception)
        {
            return -2;
        }
    }

    /// <summary>Starts a read-only transaction.</summary>
    public Txn StartRead() => new(this, MDBX_txn_flags.MDBX_TXN_RDONLY);

    /// <summary>Starts a read-write transaction.</summary>
    /// <param name="dontWait">Whether to fail instead of blocking while another write transaction is active.</param>
    /// <exception cref="SomethingBusyException">
    /// Another write transaction is active and <paramref name="dontWait"/> is set.
    /// </exception>
    public Txn StartWrite(bool dontWait = false)
        => new(this, dontWait ? MDBX_txn_flags.MDBX_TXN_TRY : MDBX_txn_flags.MDBX_TXN_READWRITE);

    /// <summary>Returns the statistics of the environment.</summary>
    public MDBX_stat GetStat()
    {
        Exceptions.ThrowOnError(Native.mdbx_env_stat_ex(this.Handle, TxnSafeHandle.Zero, out var stat, (nuint)Unsafe.SizeOf<MDBX_stat>()));

        return stat;
    }

    /// <summary>Returns the statistics of the environment, as seen by the transaction.</summary>
    public MDBX_stat GetStat(Txn txn)
    {
        Exceptions.ThrowOnError(Native.mdbx_env_stat_ex(this.Handle, txn.Handle, out var stat, (nuint)Unsafe.SizeOf<MDBX_stat>()));

        return stat;
    }

    /// <summary>Returns information about the environment. Same as <c>get_info()</c> of the C++ API.</summary>
    public MDBX_envinfo GetInfo()
    {
        Exceptions.ThrowOnError(Native.mdbx_env_info_ex(this.Handle, TxnSafeHandle.Zero, out var info, (nuint)Unsafe.SizeOf<MDBX_envinfo>()));

        return info;
    }

    /// <summary>
    /// Returns information about the environment, as seen by the transaction. Same as <c>get_info(txn)</c> of the C++ API.
    /// </summary>
    public MDBX_envinfo GetInfo(Txn txn)
    {
        Exceptions.ThrowOnError(Native.mdbx_env_info_ex(this.Handle, txn.Handle, out var info, (nuint)Unsafe.SizeOf<MDBX_envinfo>()));

        return info;
    }

    /// <summary>Returns the flags of the environment. Same as <c>get_flags()</c> of the C++ API.</summary>
    public MDBX_env_flags GetFlags()
    {
        Exceptions.ThrowOnError(Native.mdbx_env_get_flags(this.Handle, out var flags));

        return flags;
    }

    /// <summary>
    /// Sets or clears flags of an open environment, e.g. <see cref="MDBX_env_flags.MDBX_SAFE_NOSYNC"/> or
    /// <see cref="MDBX_env_flags.MDBX_NOMETASYNC"/>. Same as <c>alter_flags()</c> of the C++ API.
    /// </summary>
    /// <remarks>
    /// Only some flags may be changed after opening. Waits for a write transaction of another thread to finish.
    /// </remarks>
    /// <param name="flags">The flags to change.</param>
    /// <param name="onOff">true to set the flags, false to clear them.</param>
    /// <exception cref="SomethingBusyException">Called within a write transaction.</exception>
    public Env AlterFlags(MDBX_env_flags flags, bool onOff)
    {
        Exceptions.ThrowOnError(Native.mdbx_env_set_flags(this.Handle, flags, onOff));

        return this;
    }

    // Online backup, which copies a consistent snapshot of the database while it is in use.

    /// <summary>
    /// Copies the database to a new file, making a backup while the database is in use.
    /// Same as <c>copy()</c> of the C++ API.
    /// </summary>
    /// <remarks>
    /// The copy is made from a read transaction, so a long copy keeps writers from reusing old pages.
    /// No lock file is created for the copy.
    /// </remarks>
    /// <param name="destination">
    /// The path of the copy. The file must not exist, unless <see cref="MDBX_copy_flags.MDBX_CP_OVERWRITE"/> is given.
    /// </param>
    /// <param name="compactify">Whether to omit the free space and renumber the pages.</param>
    /// <param name="forceDynamicSize">Whether to make the copy resizable even if the database has a fixed size.</param>
    public Env Copy(string destination, bool compactify, bool forceDynamicSize = false)
        => this.Copy(destination, CopyFlags(compactify, forceDynamicSize));

    /// <inheritdoc cref="Copy(string, bool, bool)"/>
    /// <param name="destination">
    /// The path of the copy. The file must not exist, unless <see cref="MDBX_copy_flags.MDBX_CP_OVERWRITE"/> is given.
    /// </param>
    /// <param name="flags">The options of the copy.</param>
    public Env Copy(string destination, MDBX_copy_flags flags)
    {
        Exceptions.ThrowOnError(OperatingSystem.IsWindows()
            ? Native.mdbx_env_copyW(this.Handle, destination, flags)
            : Native.mdbx_env_copy(this.Handle, destination, flags));

        return this;
    }

    /// <summary>
    /// Copies the database to an open file, e.g. a pipe or a socket, making a backup while the database is in use.
    /// Same as <c>copy()</c> of the C++ API with a file handle.
    /// </summary>
    /// <remarks>
    /// <inheritdoc cref="Copy(string, bool, bool)" path="/remarks/node()"/>
    /// On Windows the handle must be opened for synchronous writes.
    /// </remarks>
    /// <param name="file">A file opened for writing, e.g. <see cref="FileStream.SafeFileHandle"/>.</param>
    /// <param name="compactify">Whether to omit the free space and renumber the pages.</param>
    /// <param name="forceDynamicSize">Whether to make the copy resizable even if the database has a fixed size.</param>
    public Env Copy(SafeHandle file, bool compactify, bool forceDynamicSize = false)
        => this.Copy(file, CopyFlags(compactify, forceDynamicSize));

    /// <inheritdoc cref="Copy(SafeHandle, bool, bool)"/>
    /// <param name="file">A file opened for writing, e.g. <see cref="FileStream.SafeFileHandle"/>.</param>
    /// <param name="flags">The options of the copy.</param>
    public Env Copy(SafeHandle file, MDBX_copy_flags flags)
    {
        var added = false;

        try
        {
            file.DangerousAddRef(ref added);
            var fd = file.DangerousGetHandle();

            Exceptions.ThrowOnError(OperatingSystem.IsWindows()
                ? Native.mdbx_env_copy2fd_windows(this.Handle, fd, flags)
                : Native.mdbx_env_copy2fd_posix(this.Handle, (int)fd, flags));
        }
        finally
        {
            if (added)
            {
                file.DangerousRelease();
            }
        }

        return this;
    }

    private static MDBX_copy_flags CopyFlags(bool compactify, bool forceDynamicSize)
        => (compactify ? MDBX_copy_flags.MDBX_CP_COMPACT : MDBX_copy_flags.MDBX_CP_DEFAULTS)
           | (forceDynamicSize ? MDBX_copy_flags.MDBX_CP_FORCE_DYNAMIC_SIZE : MDBX_copy_flags.MDBX_CP_DEFAULTS);

    private void Setup(OperateParameters operate)
    {
        if (operate.MaxReaders > 0)
        {
            this.SetExtraOption(ExtraRuntimeOption.MaxReaders, operate.MaxReaders);
        }

        if (operate.MaxMaps > 0)
        {
            this.SetExtraOption(ExtraRuntimeOption.MaxMaps, operate.MaxMaps);
        }
    }
}
