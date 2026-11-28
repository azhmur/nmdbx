using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace libmdbx;

/// <summary>
/// Conversions of keys and values, same as <c>as_string()</c>, <c>as_uint64()</c> etc. of <c>mdbx::slice</c>
/// of the C++ API.
/// </summary>
public static class SliceExtensions
{
    /// <summary>Decodes the bytes as a UTF-8 string.</summary>
    public static string AsString(this ReadOnlySpan<byte> bytes) => Encoding.UTF8.GetString(bytes);

    /// <summary>Reads the bytes as an integer in the native byte order, like the keys of <see cref="KeyMode.Ordinal"/>.</summary>
    /// <exception cref="BadValueSizeException">The length of the bytes differs from the size of the integer.</exception>
    public static ulong AsUInt64(this ReadOnlySpan<byte> bytes) => Read<ulong>(bytes);

    /// <inheritdoc cref="AsUInt64"/>
    public static uint AsUInt32(this ReadOnlySpan<byte> bytes) => Read<uint>(bytes);

    /// <inheritdoc cref="AsUInt64"/>
    public static ushort AsUInt16(this ReadOnlySpan<byte> bytes) => Read<ushort>(bytes);

    /// <inheritdoc cref="AsUInt64"/>
    public static long AsInt64(this ReadOnlySpan<byte> bytes) => Read<long>(bytes);

    /// <inheritdoc cref="AsUInt64"/>
    public static int AsInt32(this ReadOnlySpan<byte> bytes) => Read<int>(bytes);

    /// <inheritdoc cref="AsUInt64"/>
    public static short AsInt16(this ReadOnlySpan<byte> bytes) => Read<short>(bytes);

    private static T Read<T>(ReadOnlySpan<byte> bytes)
        where T : unmanaged
    {
        if (bytes.Length != Unsafe.SizeOf<T>())
        {
            throw new BadValueSizeException(MDBX_error.MDBX_BAD_VALSIZE,
                $"The value has {bytes.Length} bytes, while a {typeof(T).Name} one was expected.");
        }

        return MemoryMarshal.Read<T>(bytes);
    }
}
