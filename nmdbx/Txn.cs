using System.Runtime.CompilerServices;

namespace libmdbx;

public sealed class Txn : IDisposable
{
    private readonly EnvSafeHandle envHandle;
    private readonly TxnSafeHandle handle;

    public Txn(Env env, MDBX_txn_flags flags, TxnSafeHandle? parent = null, nint context = 0)
        : this(env.Handle, flags, parent, context)
    {
    }

    public Txn(EnvSafeHandle env, MDBX_txn_flags flags, TxnSafeHandle? parent, nint context = 0)
    {
        this.envHandle = env;

        Exceptions.ThrowOnError(Native.mdbx_txn_begin_ex(env, parent ?? TxnSafeHandle.Zero, flags, out this.handle, context));
    }

    public TxnSafeHandle Handle => this.handle;

    public Cursor OpenCursor(uint dbi) => new(this, dbi);

    public uint OpenDbi(string name, MDBX_db_flags flags)
    {
        Exceptions.ThrowOnError(Native.mdbx_dbi_open(this.handle, name, flags, out var dbi));

        return dbi;
    }

    public unsafe ReadOnlySpan<byte> Get(uint dbi, ReadOnlySpan<byte> key)
    {
        fixed (byte *keyPtr = key)
        {
            var keySpan = new MDBX_val(keyPtr, key);

            Exceptions.ThrowOnError(Native.mdbx_get(this.handle, dbi, in keySpan, out var data));

            return data.AsSpan();
        }
    }

    public unsafe bool TryGet(uint dbi, ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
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

    public void Commit()
    {
        Exceptions.ThrowOnError(Native.mdbx_txn_commit_ex(this.handle, 0));

        this.handle.SetHandleAsInvalid();
    }

    public void Dispose()
    {
        this.handle.Dispose();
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
