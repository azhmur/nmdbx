using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace libmdbx;

internal static class IntegerKey
{
    public static ReadOnlySpan<byte> AsBytes<T>(ref readonly T key)
        where T : unmanaged
        => MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in key));

    public static T Read<T>(ReadOnlySpan<byte> bytes)
        where T : unmanaged
    {
        if (bytes.Length != Unsafe.SizeOf<T>())
        {
            throw new InvalidOperationException(
                $"The key has {bytes.Length} bytes, while a {typeof(T).Name} one was expected.");
        }

        return MemoryMarshal.Read<T>(bytes);
    }
}
