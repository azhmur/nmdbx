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
};