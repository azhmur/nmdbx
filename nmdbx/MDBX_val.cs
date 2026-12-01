using System.Runtime.InteropServices;

namespace libmdbx;

[StructLayout(LayoutKind.Sequential)]
public unsafe struct MDBX_val
{
    public nint iov_base;
    public nuint iov_len;

    public MDBX_val(byte *pinnedPtr, nuint length)
    {
        iov_base = (nint)pinnedPtr;
        iov_len = length;
    }

    public MDBX_val(byte* pinnedPtr, ReadOnlySpan<byte> span)
    {
        iov_base = (nint)pinnedPtr;
        iov_len = (nuint)span.Length;
    }

    public ReadOnlySpan<byte> AsSpan() => new(iov_base.ToPointer(), (int)iov_len);

    /// <summary>Returns the memory as writable, for the space reserved by <see cref="MDBX_put_flags.MDBX_RESERVE"/>.</summary>
    internal Span<byte> AsWritableSpan() => new(iov_base.ToPointer(), (int)iov_len);
};