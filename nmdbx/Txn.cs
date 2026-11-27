using System.Runtime.CompilerServices;
using System.Text;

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

    /// <summary>Opens the table with the given name, or the main (unnamed) one if the name is <c>null</c>, which is the default.</summary>
    public uint OpenDbi(string? name = null, MDBX_db_flags flags = MDBX_db_flags.MDBX_DB_DEFAULTS)
    {
        Exceptions.ThrowOnError(Native.mdbx_dbi_open(this.handle, name, flags, out var dbi));

        return dbi;
    }

    /// <summary>Renames the named table associated with the given handle. Requires a read-write transaction.</summary>
    public void RenameDbi(uint dbi, string name)
    {
        Exceptions.ThrowOnError(Native.mdbx_dbi_rename(this.handle, dbi, name));
    }

    /// <summary>Empties the table, or deletes it from the environment and closes its handle.</summary>
    /// <param name="delete"><c>false</c> to only remove all the records, <c>true</c> to delete the table itself.</param>
    public void DropDbi(uint dbi, bool delete)
    {
        Exceptions.ThrowOnError(Native.mdbx_drop(this.handle, dbi, delete));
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

    public ReadOnlySpan<byte> Get(uint dbi, scoped ReadOnlySpan<char> key) => this.Get(dbi, EncodeKey(key));

    public bool TryGet(uint dbi, scoped ReadOnlySpan<char> key, out ReadOnlySpan<byte> value)
        => this.TryGet(dbi, EncodeKey(key), out value);

    /// <summary>
    /// Same as <see cref="Get(uint, ReadOnlySpan{byte})"/>, but uses the cache entry of the key to check quickly
    /// whether the value has changed, instead of a full B-tree search.
    /// </summary>
    /// <param name="entry">
    /// The cache entry of the key, <c>default</c> before the first use. It is updated in place,
    /// so it must be a variable, a field or an array element, not a copy.
    /// </param>
    /// <param name="singleThreaded">
    /// Whether the entry is used by a single thread only, which allows a faster code path.
    /// Sharing the entry between threads requires <see cref="MDBX_env_flags.MDBX_NOSTICKYTHREADS"/>.
    /// </param>
    /// <exception cref="ApplicationException">The key is not found or another error occurred.</exception>
    public ReadOnlySpan<byte> CacheGet(uint dbi, scoped ReadOnlySpan<byte> key, ref MDBX_cache_entry entry, bool singleThreaded = false)
    {
        var result = this.CacheGetCore(dbi, key, ref entry, singleThreaded, out var data);

        Exceptions.ThrowOnError(result.errcode);

        return data.AsSpan();
    }

    /// <summary>
    /// Same as <see cref="TryGet(uint, ReadOnlySpan{byte}, out ReadOnlySpan{byte})"/>, but uses the cache entry of the key.
    /// See <see cref="CacheGet"/> for details.
    /// </summary>
    /// <param name="status">How the cache entry was used to get the result.</param>
    public bool TryCacheGet(uint dbi, scoped ReadOnlySpan<byte> key, ref MDBX_cache_entry entry,
        out ReadOnlySpan<byte> value, out MDBX_cache_status status, bool singleThreaded = false)
    {
        var result = this.CacheGetCore(dbi, key, ref entry, singleThreaded, out var data);

        status = result.status;

        if (result.errcode == MDBX_error.MDBX_NOTFOUND)
        {
            value = default;
            return false;
        }

        Exceptions.ThrowOnError(result.errcode);

        value = data.AsSpan();
        return true;
    }

    public ReadOnlySpan<byte> CacheGet(uint dbi, scoped ReadOnlySpan<char> key, ref MDBX_cache_entry entry,
        bool singleThreaded = false)
        => this.CacheGet(dbi, EncodeKey(key), ref entry, singleThreaded);

    public bool TryCacheGet(uint dbi, scoped ReadOnlySpan<char> key, ref MDBX_cache_entry entry,
        out ReadOnlySpan<byte> value, out MDBX_cache_status status, bool singleThreaded = false)
        => this.TryCacheGet(dbi, EncodeKey(key), ref entry, out value, out status, singleThreaded);

    private unsafe MDBX_cache_result CacheGetCore(uint dbi, scoped ReadOnlySpan<byte> key, ref MDBX_cache_entry entry,
        bool singleThreaded, out MDBX_val data)
    {
        fixed (byte* keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);

            return singleThreaded
                ? Native.mdbx_cache_get_SingleThreaded(this.handle, dbi, in keySpan, out data, ref entry)
                : Native.mdbx_cache_get(this.handle, dbi, in keySpan, out data, ref entry);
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

    public void Put(uint dbi, scoped ReadOnlySpan<char> key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(dbi, EncodeKey(key), value, flags);

    /// <summary>
    /// Inserts a new key with the value, without overwriting. Same as <c>Put</c> with
    /// <see cref="MDBX_put_flags.MDBX_NOOVERWRITE"/>.
    /// </summary>
    /// <exception cref="ApplicationException">The key already exists or another error occurred.</exception>
    public void Insert(uint dbi, scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<byte> value)
        => this.Put(dbi, key, value, MDBX_put_flags.MDBX_NOOVERWRITE);

    public void Insert(uint dbi, scoped ReadOnlySpan<char> key, scoped ReadOnlySpan<byte> value)
        => this.Insert(dbi, EncodeKey(key), value);

    /// <summary>Inserts the value of the key or overwrites the existing one.</summary>
    public void Upsert(uint dbi, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value) => this.Put(dbi, key, value);

    public void Upsert(uint dbi, scoped ReadOnlySpan<char> key, ReadOnlySpan<byte> value)
        => this.Put(dbi, EncodeKey(key), value);

    public void Upsert(uint dbi, ulong key, ReadOnlySpan<byte> value) => this.Put(dbi, key, value);

    /// <summary>Overwrites the value of an existing key.</summary>
    /// <exception cref="MdbxException">The key is not found or another error occurred.</exception>
    public void Update(uint dbi, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value)
        => this.Put(dbi, key, value, MDBX_put_flags.MDBX_CURRENT);

    public void Update(uint dbi, scoped ReadOnlySpan<char> key, ReadOnlySpan<byte> value)
        => this.Update(dbi, EncodeKey(key), value);

    /// <summary>Appends a key which is greater than all the keys of the table, which is faster than inserting.</summary>
    public void Append(uint dbi, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value)
        => this.Put(dbi, key, value, MDBX_put_flags.MDBX_APPEND);

    public void Append(uint dbi, scoped ReadOnlySpan<char> key, ReadOnlySpan<byte> value)
        => this.Append(dbi, EncodeKey(key), value);

    /// <summary>Same as <c>Insert</c>, but doesn't fail if the key already exists.</summary>
    /// <returns>false if the key already exists.</returns>
    public unsafe bool TryInsert(uint dbi, scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<byte> value)
    {
        fixed (byte* keyPtr = key)
        fixed (byte* valPtr = value)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valSpan = new MDBX_val(valPtr, value);

            var errorCode = Native.mdbx_put(this.handle, dbi, in keySpan, in valSpan, MDBX_put_flags.MDBX_NOOVERWRITE);

            if (errorCode == MDBX_error.MDBX_KEYEXIST)
            {
                return false;
            }

            Exceptions.ThrowOnError(errorCode);
            return true;
        }
    }

    public bool TryInsert(uint dbi, scoped ReadOnlySpan<char> key, scoped ReadOnlySpan<byte> value)
        => this.TryInsert(dbi, EncodeKey(key), value);

    /// <summary>Same as <c>Delete</c>, but doesn't fail if the key is not found.</summary>
    /// <returns>false if the key is not found.</returns>
    public unsafe bool TryDelete(uint dbi, scoped ReadOnlySpan<byte> key)
    {
        fixed (byte* keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);

            var errorCode = Native.mdbx_del(this.handle, dbi, in keySpan, 0);

            if (errorCode == MDBX_error.MDBX_NOTFOUND)
            {
                return false;
            }

            Exceptions.ThrowOnError(errorCode);
            return true;
        }
    }

    public bool TryDelete(uint dbi, scoped ReadOnlySpan<char> key) => this.TryDelete(dbi, EncodeKey(key));

    /// <summary>
    /// Parks a read-only transaction, so it doesn't prevent writers from reusing the space while it is idle.
    /// </summary>
    /// <param name="autoUnpark">Whether the transaction may be used again without calling <see cref="Unpark"/>.</param>
    public void Park(bool autoUnpark = false)
    {
        Exceptions.ThrowOnError(Native.mdbx_txn_park(this.handle, autoUnpark));
    }

    /// <summary>Resumes a parked transaction.</summary>
    /// <param name="restartIfOusted">
    /// Whether to restart the transaction on a new snapshot if a writer has reclaimed the parked one.
    /// </param>
    /// <returns>true if the transaction was restarted.</returns>
    public bool Unpark(bool restartIfOusted = true)
    {
        var errorCode = Native.mdbx_txn_unpark(this.handle, restartIfOusted);

        if (errorCode == MDBX_error.MDBX_RESULT_TRUE)
        {
            return true;
        }

        Exceptions.ThrowOnError(errorCode);
        return false;
    }

    /// <summary>Returns the statistics of the table.</summary>
    public MDBX_stat GetStats(uint dbi)
    {
        Exceptions.ThrowOnError(Native.mdbx_dbi_stat(this.handle, dbi, out var stat, (nuint)Unsafe.SizeOf<MDBX_stat>()));

        return stat;
    }

    /// <summary>Deletes the key and all of its values.</summary>
    public unsafe void Delete(uint dbi, scoped ReadOnlySpan<byte> key)
    {
        fixed (byte* keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);

            Exceptions.ThrowOnError(Native.mdbx_del(this.handle, dbi, in keySpan, 0));
        }
    }

    /// <summary>Deletes the key/value pair, if present.</summary>
    public unsafe void Delete(uint dbi, scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<byte> value)
    {
        fixed (byte* keyPtr = key)
        fixed (byte* valuePtr = value)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valueSpan = new MDBX_val(valuePtr, value);

            Exceptions.ThrowOnError(Native.mdbx_del(this.handle, dbi, in keySpan, in valueSpan));
        }
    }

    public void Delete(uint dbi, scoped ReadOnlySpan<char> key) => this.Delete(dbi, EncodeKey(key));

    public void Delete(uint dbi, scoped ReadOnlySpan<char> key, scoped ReadOnlySpan<byte> value)
        => this.Delete(dbi, EncodeKey(key), value);

    /// <summary>Replaces the value for a key, inserting it if it does not exist.</summary>
    public unsafe void Replace(uint dbi, scoped ReadOnlySpan<byte> key, scoped ReadOnlySpan<byte> value,
        MDBX_put_flags flags = default)
    {
        if ((flags & (MDBX_put_flags.MDBX_CURRENT | MDBX_put_flags.MDBX_NOOVERWRITE)) ==
            (MDBX_put_flags.MDBX_CURRENT | MDBX_put_flags.MDBX_NOOVERWRITE))
        {
            throw new ArgumentException("Selecting a duplicate value requires an old-value argument.", nameof(flags));
        }

        var oldValueLength = this.TryGet(dbi, key, out var oldValue) ? oldValue.Length : 0;
        var oldValueBuffer = new byte[Math.Max(oldValueLength, 1)];

        fixed (byte* keyPtr = key)
        fixed (byte* valuePtr = value)
        fixed (byte* oldValuePtr = oldValueBuffer)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valueSpan = new MDBX_val(valuePtr, value);
            var oldValueSpan = new MDBX_val(oldValuePtr, (nuint)oldValueBuffer.Length);

            Exceptions.ThrowOnError(Native.mdbx_replace(this.handle, dbi, in keySpan, in valueSpan, ref oldValueSpan, flags));
        }
    }

    public void Replace(uint dbi, scoped ReadOnlySpan<char> key, scoped ReadOnlySpan<byte> value,
        MDBX_put_flags flags = default)
        => this.Replace(dbi, EncodeKey(key), value, flags);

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

    public void Insert(uint dbi, uint key, scoped ReadOnlySpan<byte> value)
        => this.Insert(dbi, IntegerKey.AsBytes(in key), value);

    public void Insert(uint dbi, ulong key, scoped ReadOnlySpan<byte> value)
        => this.Insert(dbi, IntegerKey.AsBytes(in key), value);

    public void Delete(uint dbi, uint key)=> this.Delete(dbi, IntegerKey.AsBytes(in key));

    public void Delete(uint dbi, ulong key) => this.Delete(dbi, IntegerKey.AsBytes(in key));

    public void Delete(uint dbi, uint key, ReadOnlySpan<byte> value)
        => this.Delete(dbi, IntegerKey.AsBytes(in key), value);

    public void Delete(uint dbi, ulong key, ReadOnlySpan<byte> value)
        => this.Delete(dbi, IntegerKey.AsBytes(in key), value);

    public void Replace(uint dbi, uint key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Replace(dbi, IntegerKey.AsBytes(in key), value, flags);

    public void Replace(uint dbi, ulong key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Replace(dbi, IntegerKey.AsBytes(in key), value, flags);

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

    private static byte[] EncodeKey(scoped ReadOnlySpan<char> key)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(key)];
        Encoding.UTF8.GetBytes(key, bytes);
        return bytes;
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
