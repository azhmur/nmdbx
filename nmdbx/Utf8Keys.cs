using System.Buffers;
using System.Text;
using System.Text.Unicode;

namespace nmdbx;

/// <summary>Encodes keys given as text to UTF-8, the encoding of the <c>ReadOnlySpan&lt;char&gt;</c> overloads.</summary>
internal static class Utf8Keys
{
    /// <summary>The size of the stack buffer to encode into, which fits the keys of most maps.</summary>
    public const int StackSize = 256;

    /// <summary>Encodes the key into the buffer, or into a new array if it doesn't fit.</summary>
    /// <remarks>
    /// <see cref="Utf8.FromUtf16"/> writes the same bytes as <see cref="Encoding.UTF8"/>, and reports a buffer which
    /// is too small without allocating, unlike <see cref="Encoding.TryGetBytes(ReadOnlySpan{char}, Span{byte}, out int)"/>.
    /// </remarks>
    public static ReadOnlySpan<byte> Encode(scoped ReadOnlySpan<char> key, Span<byte> buffer)
        => Utf8.FromUtf16(key, buffer, out _, out var written) == OperationStatus.Done ? buffer[..written] : ToArray(key);

    /// <summary>Encodes the key into a new array.</summary>
    public static byte[] ToArray(scoped ReadOnlySpan<char> key)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(key)];
        Encoding.UTF8.GetBytes(key, bytes);
        return bytes;
    }
}
