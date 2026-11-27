using System.Text;

namespace libmdbx;

public sealed class Cursor : IDisposable
{
    private readonly CursorSafeHandle handle;

    public Cursor(Txn txn, uint dbi)
        : this(txn.Handle, dbi)
    {
    }

    public Cursor(TxnSafeHandle txn, uint dbi)
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_open(txn, dbi, out this.handle));
    }

    public CursorSafeHandle Handle => this.handle;

    public void Renew(Txn txn)
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_renew(txn.Handle, this.handle));
    }

    /// <summary>
    /// Retrieve by cursor, for operations which don't take an input key, e.g. <see cref="MDBX_cursor_op.MDBX_NEXT"/>.
    /// </summary>
    /// <returns>false if no matching item was found.</returns>
    public bool TryGet(MDBX_cursor_op op, out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value)
    {
        MDBX_val keyVal = default;
        MDBX_val valueVal = default;

        if (!this.Get(ref keyVal, ref valueVal, op, out _))
        {
            key = default;
            value = default;
            return false;
        }

        key = keyVal.AsSpan();
        value = valueVal.AsSpan();
        return true;
    }

    /// <summary>
    /// Retrieve by cursor, for operations which take an input key (and value),
    /// e.g. <see cref="MDBX_cursor_op.MDBX_SET_RANGE"/> or <see cref="MDBX_cursor_op.MDBX_GET_BOTH"/>.
    /// </summary>
    /// <param name="exact">false if the operation returned <see cref="MDBX_error.MDBX_RESULT_TRUE"/>,
    /// e.g. <see cref="MDBX_cursor_op.MDBX_SET_LOWERBOUND"/> positioned at a greater item.</param>
    /// <returns>false if no matching item was found.</returns>
    public unsafe bool TryGet(MDBX_cursor_op op, ReadOnlySpan<byte> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value, out bool exact)
    {
        fixed (byte* keyPtr = searchKey)
        fixed (byte* valPtr = searchValue)
        {
            var keyVal = new MDBX_val(keyPtr, searchKey);
            var valueVal = new MDBX_val(valPtr, searchValue);

            if (!this.Get(ref keyVal, ref valueVal, op, out exact))
            {
                key = default;
                value = default;
                return false;
            }

            // Some operations leave input items unchanged, in such case return the caller's span,
            // since a raw pointer to it is not valid after unpinning.
            key = keyVal.iov_base == (nint)keyPtr ? searchKey[..(int)keyVal.iov_len] : keyVal.AsSpan();
            value = valueVal.iov_base == (nint)valPtr ? searchValue[..(int)valueVal.iov_len] : valueVal.AsSpan();
            return true;
        }
    }

    public bool TryGet(MDBX_cursor_op op, ReadOnlySpan<char> searchKey, ReadOnlySpan<byte> searchValue,
        out ReadOnlySpan<byte> key, out ReadOnlySpan<byte> value, out bool exact)
        => this.TryGet(op, EncodeKey(searchKey), searchValue, out key, out value, out exact);

    public unsafe void Put(ReadOnlySpan<byte> key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
    {
        fixed (byte* keyPtr = key)
        fixed (byte* valPtr = value)
        {
            var keySpan = new MDBX_val(keyPtr, key);
            var valSpan = new MDBX_val(valPtr, value);

            Exceptions.ThrowOnError(Native.mdbx_cursor_put(this.handle, in keySpan, ref valSpan, flags));
        }
    }

    public void Put(scoped ReadOnlySpan<char> key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(EncodeKey(key), value, flags);

    // Overloads for integer keys of tables with MDBX_INTEGERKEY, which are stored in the native byte order.

    public bool TryGet(MDBX_cursor_op op, uint searchKey, ReadOnlySpan<byte> searchValue,
        out uint key, out ReadOnlySpan<byte> value, out bool exact)
        => this.TryFindInteger(op, searchKey, searchValue, out key, out value, out exact);

    public bool TryGet(MDBX_cursor_op op, ulong searchKey, ReadOnlySpan<byte> searchValue,
        out ulong key, out ReadOnlySpan<byte> value, out bool exact)
        => this.TryFindInteger(op, searchKey, searchValue, out key, out value, out exact);

    public void Put(uint key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(IntegerKey.AsBytes(in key), value, flags);

    public void Put(ulong key, ReadOnlySpan<byte> value, MDBX_put_flags flags = default)
        => this.Put(IntegerKey.AsBytes(in key), value, flags);

    public void Delete(MDBX_put_flags flags = MDBX_put_flags.MDBX_CURRENT)
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_del(this.handle, flags));
    }

    public nuint Count()
    {
        Exceptions.ThrowOnError(Native.mdbx_cursor_count(this.handle, out var count));

        return count;
    }

    public void Dispose()
    {
        this.handle.Dispose();
    }

    private unsafe bool TryFindInteger<T>(MDBX_cursor_op op, T searchKey, ReadOnlySpan<byte> searchValue,
        out T key, out ReadOnlySpan<byte> value, out bool exact)
        where T : unmanaged
    {
        fixed (byte* valPtr = searchValue)
        {
            var keyVal = new MDBX_val((byte*)&searchKey, (nuint)sizeof(T));
            var valueVal = new MDBX_val(valPtr, searchValue);

            if (!this.Get(ref keyVal, ref valueVal, op, out exact))
            {
                key = default;
                value = default;
                return false;
            }

            // The key may still point to searchKey, which is alive until the return.
            key = IntegerKey.Read<T>(keyVal.AsSpan());
            value = valueVal.iov_base == (nint)valPtr ? searchValue[..(int)valueVal.iov_len] : valueVal.AsSpan();
            return true;
        }
    }

    private static byte[] EncodeKey(scoped ReadOnlySpan<char> key)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(key)];
        Encoding.UTF8.GetBytes(key, bytes);
        return bytes;
    }

    private bool Get(ref MDBX_val key, ref MDBX_val value, MDBX_cursor_op op, out bool exact)
    {
        var errorCode = Native.mdbx_cursor_get(this.handle, ref key, ref value, op);

        exact = errorCode == MDBX_error.MDBX_SUCCESS;

        if (errorCode == MDBX_error.MDBX_NOTFOUND)
        {
            return false;
        }

        if (errorCode != MDBX_error.MDBX_RESULT_TRUE)
        {
            Exceptions.ThrowOnError(errorCode);
        }

        return true;
    }
}
