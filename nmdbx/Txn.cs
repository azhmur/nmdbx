using System.Runtime.CompilerServices;

namespace libmdbx;

public sealed class Txn : IDisposable
{
    private readonly EnvSafeHandle envHandle;
    private readonly TxnSafeHandle handle;
    private readonly bool isReadOnly;

    public Txn(Env env, MDBX_txn_flags flags, TxnSafeHandle? parent = null, nint context = 0)
        : this(env.Handle, flags, parent, context)
    {
    }

    public Txn(EnvSafeHandle env, MDBX_txn_flags flags, TxnSafeHandle? parent, nint context = 0)
    {
        this.envHandle = env;
        this.isReadOnly = flags.HasFlag(MDBX_txn_flags.MDBX_TXN_RDONLY);

        Exceptions.ThrowOnError(Native.mdbx_txn_begin_ex(env, parent ?? TxnSafeHandle.Zero, flags, out this.handle, context));
    }

    private Txn(EnvSafeHandle env, TxnSafeHandle handle)
    {
        this.envHandle = env;
        this.handle = handle;
        this.isReadOnly = true;
    }

    /// <summary>
    /// Creates a read-only transaction which reads the same MVCC-snapshot as this one.
    /// A read-write transaction without changes can be cloned too.
    /// </summary>
    /// <remarks>
    /// Unless the environment was opened with <see cref="MDBX_env_flags.MDBX_NOSTICKYTHREADS"/>, the clone is bound
    /// to the current thread, which must differ from the thread of this transaction.
    /// This transaction must not be used by another thread until the method returns.
    /// </remarks>
    public Txn Clone(nint context = 0)
    {
        var clone = new TxnSafeHandle();

        Exceptions.ThrowOnError(Native.mdbx_txn_clone(this.handle, ref clone, context));

        return new Txn(this.envHandle, clone);
    }

    /// <summary>
    /// Same as <see cref="Clone"/>, but reuses the handle of an existing read-only transaction,
    /// which is restarted on the MVCC-snapshot of this one.
    /// </summary>
    public void CloneTo(Txn target, nint context = 0)
    {
        // Must be checked here: on this error mdbx_txn_clone resets the passed handle as a read-only one,
        // which crashes the process for a read-write transaction.
        if (!target.isReadOnly || ReferenceEquals(target, this))
        {
            throw new ArgumentException("The target must be another read-only transaction.", nameof(target));
        }

        // The library keeps the passed handle, so the target doesn't need to be updated.
        var clone = target.handle;

        Exceptions.ThrowOnError(Native.mdbx_txn_clone(this.handle, ref clone, context));
    }

    public TxnSafeHandle Handle => this.handle;

    /// <summary>
    /// The transaction's ID. For a read-only transaction, this corresponds to the snapshot being read,
    /// so concurrent readers will frequently have the same ID.
    /// </summary>
    public ulong Id => Native.mdbx_txn_id(this.handle);

    public Cursor OpenCursor(uint dbi) => new(this, dbi);

    public uint OpenDbi(string name, MDBX_db_flags flags)
    {
        Exceptions.ThrowOnError(Native.mdbx_dbi_open(this.handle, name, flags, out var dbi));

        return dbi;
    }

    public unsafe ReadOnlySpan<byte> Get(uint dbi, scoped ReadOnlySpan<byte> key)
    {
        fixed (byte *keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);

            Exceptions.ThrowOnError(Native.mdbx_get(this.handle, dbi, in keySpan, out var data));

            return data.AsSpan();
        }
    }

    public unsafe bool TryGet(uint dbi, scoped ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
    {
        fixed (byte* keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);

            var errorCode = Native.mdbx_get(this.handle, dbi, in keySpan, out var data);

            if (errorCode == MDBX_error.MDBX_NOTFOUND)
            {
                value = default;
                return false;
            }

            Exceptions.ThrowOnError(errorCode);

            value = data.AsSpan();
            return true;
        }
    }

    public unsafe void Put(uint dbi, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
    {
        fixed (byte* keyPtr = key)
        fixed (byte* valPtr = value)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valSpan = new MDBX_val(valPtr, value);

            Exceptions.ThrowOnError(Native.mdbx_put(this.handle, dbi, in keySpan, in valSpan, flags));
        }
    }

    // Overloads for integer keys of tables with MDBX_INTEGERKEY, which are stored in the native byte order.

    public ReadOnlySpan<byte> Get(uint dbi, uint key) => this.Get(dbi, IntegerKey.AsBytes(in key));

    public ReadOnlySpan<byte> Get(uint dbi, ulong key) => this.Get(dbi, IntegerKey.AsBytes(in key));

    public bool TryGet(uint dbi, uint key, out ReadOnlySpan<byte> value)
        => this.TryGet(dbi, IntegerKey.AsBytes(in key), out value);

    public bool TryGet(uint dbi, ulong key, out ReadOnlySpan<byte> value)
        => this.TryGet(dbi, IntegerKey.AsBytes(in key), out value);

    public void Put(uint dbi, uint key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(dbi, IntegerKey.AsBytes(in key), value, flags);

    public void Put(uint dbi, ulong key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(dbi, IntegerKey.AsBytes(in key), value, flags);

    public void Commit()
    {
        this.CompleteCommit(Native.mdbx_txn_commit_ex(this.handle, 0));
    }

    /// <summary>Commits the transaction, collecting latencies of the commit stages.</summary>
    public void Commit(out MDBX_commit_latency latency)
    {
        this.CompleteCommit(Native.mdbx_txn_commit_ex(this.handle, out latency));
    }

    private void CompleteCommit(MDBX_error result)
    {
        // Even a failed commit terminates the transaction and frees its handle, so it must not be aborted afterwards.
        // The exception is a call from a wrong thread, which leaves the transaction alive.
        if (result != MDBX_error.MDBX_THREAD_MISMATCH)
        {
            this.handle.SetHandleAsInvalid();
        }

        Exceptions.ThrowOnError(result);
    }

    public void Dispose()
    {
        this.handle.Dispose();
    }

    /// <summary>Returns information about the transaction.</summary>
    /// <param name="scanReadersTable">
    /// Whether to scan the read lock table to provide complete information. Such scan is relatively expensive.
    /// See the description of <see cref="MDBX_txn_info"/> fields.
    /// </param>
    public MDBX_txn_info GetInfo(bool scanReadersTable = false)
    {
        Exceptions.ThrowOnError(Native.mdbx_txn_info(this.handle, out var info, scanReadersTable));

        return info;
    }

    public MDBX_stat GetStats()
    {
        Exceptions.ThrowOnError(Native.mdbx_env_stat_ex(EnvSafeHandle.Zero, this.handle, out var stat, (nuint)Unsafe.SizeOf<MDBX_stat>()));

        return stat;
    }

    public void EnumerateTables(Native.MDBX_table_enum_func callback, nint context)
    {
        Exceptions.ThrowOnError(Native.mdbx_enumerate_tables(this.handle, callback, context));
    }
}
