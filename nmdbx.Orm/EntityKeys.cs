using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Unicode;

namespace nmdbx.Orm;

/// <summary>
/// Encodes primary keys to the keys of entity maps, so a map orders the keys like the values, see
/// <see cref="NmdbxPrimaryKeyAttribute"/>. Use it to access an entity map with the API of <see cref="Txn"/>.
/// </summary>
public static class EntityKeys
{
    /// <summary>The size of the buffer to pass to <c>Encode</c>, which fits all but long string keys.</summary>
    public const int BufferSize = 256;

    // The biases of Keys.FromInt32 and Keys.FromInt64, which map signed integers to unsigned ones of the same order.
    private const uint Bias32 = 0x80000000;
    private const ulong Bias64 = 0x8000000000000000;

    /// <summary>Encodes the key as an unsigned integer of the same order, see <see cref="Keys.FromInt32"/>.</summary>
    /// <remarks>Integer keys are stored in maps with <see cref="KeyMode.Ordinal"/> keys.</remarks>
    public static ReadOnlySpan<byte> Encode(int key, Span<byte> buffer) => Write(Keys.FromInt32(key), buffer);

    /// <inheritdoc cref="Encode(int, Span{byte})" path="/remarks"/>
    public static ReadOnlySpan<byte> Encode(uint key, Span<byte> buffer) => Write(key, buffer);

    /// <summary>Encodes the key as an unsigned integer of the same order, see <see cref="Keys.FromInt64"/>.</summary>
    /// <inheritdoc cref="Encode(int, Span{byte})" path="/remarks"/>
    public static ReadOnlySpan<byte> Encode(long key, Span<byte> buffer) => Write(Keys.FromInt64(key), buffer);

    /// <inheritdoc cref="Encode(int, Span{byte})" path="/remarks"/>
    public static ReadOnlySpan<byte> Encode(ulong key, Span<byte> buffer) => Write(key, buffer);

    /// <summary>Encodes the key as its 16 bytes in big-endian order, which is the order of its text form.</summary>
    public static ReadOnlySpan<byte> Encode(Guid key, Span<byte> buffer)
    {
        key.TryWriteBytes(buffer, bigEndian: true, out var written);
        return buffer[..written];
    }

    /// <summary>
    /// Encodes the key as UTF-8, into the buffer if it fits or into a new array otherwise.
    /// The order of UTF-8 bytes is the order of Unicode code points.
    /// </summary>
    /// <exception cref="ArgumentNullException">The key is null.</exception>
    public static ReadOnlySpan<byte> Encode(string key, Span<byte> buffer)
    {
        ArgumentNullException.ThrowIfNull(key);

        return TryTranscode(key, buffer, out var written) ? buffer[..written] : Encoding.UTF8.GetBytes(key);
    }

    /// <summary>
    /// Encodes a key of a type known at run time, like <c>Encode</c>, but a string too long for the buffer into an
    /// array rented from <see cref="ArrayPool{T}"/>, which the caller returns with <see cref="Return"/>.
    /// </summary>
    internal static ReadOnlySpan<byte> EncodePooled<TKey>(TKey key, Span<byte> buffer, out byte[]? rented)
    {
        if (typeof(TKey) == typeof(string) && key is string text)
        {
            return EncodePooled(text, buffer, out rented);
        }

        rented = null;
        return EncodeAny(key, buffer);
    }

    /// <summary>Same as <see cref="EncodePooled{TKey}"/>, for an index value, which isn't indexed when null.</summary>
    internal static bool TryEncodePooled(string? value, Span<byte> buffer, out ReadOnlySpan<byte> key, out byte[]? rented)
    {
        if (value is null)
        {
            key = default;
            rented = null;
            return false;
        }

        key = EncodePooled(value, buffer, out rented);
        return true;
    }

    private static ReadOnlySpan<byte> EncodePooled(string text, Span<byte> buffer, out byte[]? rented)
    {
        rented = null;
        if (TryTranscode(text, buffer, out var written))
        {
            return buffer[..written];
        }

        rented = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetByteCount(text));
        return rented.AsSpan(0, Encoding.UTF8.GetBytes(text, rented));
    }

    // The same bytes as Encoding.UTF8, and a buffer which is too small is reported without allocating, unlike
    // Encoding.TryGetBytes, which allocates then.
    private static bool TryTranscode(string text, Span<byte> buffer, out int written)
        => Utf8.FromUtf16(text, buffer, out _, out written) == OperationStatus.Done;

    internal static void Return(byte[]? rented)
    {
        if (rented is not null)
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Returns the key itself.</summary>
    /// <exception cref="ArgumentNullException">The key is null.</exception>
    public static ReadOnlySpan<byte> Encode(byte[] key, Span<byte> buffer)
    {
        ArgumentNullException.ThrowIfNull(key);

        return key;
    }

    // The encoders of indexed values, which aren't indexed when null. The generated code calls them.

    /// <summary>Encodes the value with <c>Encode</c>.</summary>
    /// <returns>true, as the value can't be null.</returns>
    public static bool TryEncode(int value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        key = Encode(value, buffer);
        return true;
    }

    /// <inheritdoc cref="TryEncode(int, Span{byte}, out ReadOnlySpan{byte})"/>
    public static bool TryEncode(uint value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        key = Encode(value, buffer);
        return true;
    }

    /// <inheritdoc cref="TryEncode(int, Span{byte}, out ReadOnlySpan{byte})"/>
    public static bool TryEncode(long value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        key = Encode(value, buffer);
        return true;
    }

    /// <inheritdoc cref="TryEncode(int, Span{byte}, out ReadOnlySpan{byte})"/>
    public static bool TryEncode(ulong value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        key = Encode(value, buffer);
        return true;
    }

    /// <inheritdoc cref="TryEncode(int, Span{byte}, out ReadOnlySpan{byte})"/>
    public static bool TryEncode(Guid value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        key = Encode(value, buffer);
        return true;
    }

    /// <summary>Encodes the value with <c>Encode</c>, unless it's null.</summary>
    /// <returns>false if the value is null.</returns>
    public static bool TryEncode(int? value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        key = value is { } some ? Encode(some, buffer) : default;
        return value.HasValue;
    }

    /// <inheritdoc cref="TryEncode(int?, Span{byte}, out ReadOnlySpan{byte})"/>
    public static bool TryEncode(uint? value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        key = value is { } some ? Encode(some, buffer) : default;
        return value.HasValue;
    }

    /// <inheritdoc cref="TryEncode(int?, Span{byte}, out ReadOnlySpan{byte})"/>
    public static bool TryEncode(long? value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        key = value is { } some ? Encode(some, buffer) : default;
        return value.HasValue;
    }

    /// <inheritdoc cref="TryEncode(int?, Span{byte}, out ReadOnlySpan{byte})"/>
    public static bool TryEncode(ulong? value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        key = value is { } some ? Encode(some, buffer) : default;
        return value.HasValue;
    }

    /// <inheritdoc cref="TryEncode(int?, Span{byte}, out ReadOnlySpan{byte})"/>
    public static bool TryEncode(Guid? value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        key = value is { } some ? Encode(some, buffer) : default;
        return value.HasValue;
    }

    /// <inheritdoc cref="TryEncode(int?, Span{byte}, out ReadOnlySpan{byte})"/>
    public static bool TryEncode(string? value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        key = value is not null ? Encode(value, buffer) : default;
        return value is not null;
    }

    /// <inheritdoc cref="TryEncode(int?, Span{byte}, out ReadOnlySpan{byte})"/>
    public static bool TryEncode(byte[]? value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        key = value;
        return value is not null;
    }

    /// <summary>Encodes a key of a type which encodes itself, see <see cref="INmdbxKey{TSelf}"/>.</summary>
    /// <exception cref="ArgumentNullException">The key is null.</exception>
    /// <exception cref="InvalidOperationException">The type wrote no bytes, or more than the buffer has.</exception>
    public static ReadOnlySpan<byte> Encode<TKey>(TKey key, Span<byte> buffer)
        where TKey : INmdbxKey<TKey>
    {
        // Only a reference type can be null; checked so, a value type isn't boxed by unoptimized code either.
        if (!typeof(TKey).IsValueType && key is null)
        {
            throw new ArgumentNullException(nameof(key));
        }

        return Written(key.EncodeKey(buffer), buffer, typeof(TKey));
    }

    /// <summary>Encodes the value with <see cref="Encode{TKey}(TKey, Span{byte})"/>, unless it's null.</summary>
    /// <returns>false if the value is null.</returns>
    public static bool TryEncode<TKey>(TKey? value, Span<byte> buffer, out ReadOnlySpan<byte> key)
        where TKey : INmdbxKey<TKey>
    {
        if (!typeof(TKey).IsValueType && value is null)
        {
            key = default;
            return false;
        }

        key = Written(value!.EncodeKey(buffer), buffer, typeof(TKey));
        return true;
    }

    /// <inheritdoc cref="TryEncode{TKey}(TKey, Span{byte}, out ReadOnlySpan{byte})"/>
    public static bool TryEncode<TKey>(TKey? value, Span<byte> buffer, out ReadOnlySpan<byte> key)
        where TKey : struct, INmdbxKey<TKey>
    {
        key = value is { } some ? Written(some.EncodeKey(buffer), buffer, typeof(TKey)) : default;
        return value.HasValue;
    }

    /// <summary>Decodes a key encoded by <see cref="Encode{TKey}(TKey, Span{byte})"/>.</summary>
    public static TKey DecodeKey<TKey>(ReadOnlySpan<byte> key)
        where TKey : INmdbxKey<TKey>
        => TKey.DecodeKey(key);

    /// <summary>Decodes a key encoded by <see cref="Encode(int, Span{byte})"/>.</summary>
    /// <exception cref="InvalidOperationException">The key doesn't have 4 bytes.</exception>
    public static int DecodeInt32(ReadOnlySpan<byte> key) => unchecked((int)(Read<uint>(key) - Bias32));

    /// <summary>Decodes a key encoded by <see cref="Encode(uint, Span{byte})"/>.</summary>
    /// <exception cref="InvalidOperationException">The key doesn't have 4 bytes.</exception>
    public static uint DecodeUInt32(ReadOnlySpan<byte> key) => Read<uint>(key);

    /// <summary>Decodes a key encoded by <see cref="Encode(long, Span{byte})"/>.</summary>
    /// <exception cref="InvalidOperationException">The key doesn't have 8 bytes.</exception>
    public static long DecodeInt64(ReadOnlySpan<byte> key) => unchecked((long)(Read<ulong>(key) - Bias64));

    /// <summary>Decodes a key encoded by <see cref="Encode(ulong, Span{byte})"/>.</summary>
    /// <exception cref="InvalidOperationException">The key doesn't have 8 bytes.</exception>
    public static ulong DecodeUInt64(ReadOnlySpan<byte> key) => Read<ulong>(key);

    /// <summary>Decodes a key encoded by <see cref="Encode(Guid, Span{byte})"/>.</summary>
    /// <exception cref="InvalidOperationException">The key doesn't have 16 bytes.</exception>
    public static Guid DecodeGuid(ReadOnlySpan<byte> key)
        => key.Length == 16 ? new Guid(key, bigEndian: true) : throw WrongLength(key, 16);

    /// <summary>Decodes a key encoded by <see cref="Encode(string, Span{byte})"/>.</summary>
    public static string DecodeString(ReadOnlySpan<byte> key) => Encoding.UTF8.GetString(key);

    /// <summary>Decodes a key encoded by <see cref="Encode(byte[], Span{byte})"/>, into a new array.</summary>
    public static byte[] DecodeBytes(ReadOnlySpan<byte> key) => key.ToArray();

    /// <summary>Encodes a key of a type known at run time, one of the types of the overloads above.</summary>
    internal static ReadOnlySpan<byte> EncodeAny<TKey>(TKey key, Span<byte> buffer)
    {
        // The type checks are constants for value types, so each instantiation keeps only its own branch.
        if (typeof(TKey) == typeof(int)) return Encode((int)(object)key!, buffer);
        if (typeof(TKey) == typeof(uint)) return Encode((uint)(object)key!, buffer);
        if (typeof(TKey) == typeof(long)) return Encode((long)(object)key!, buffer);
        if (typeof(TKey) == typeof(ulong)) return Encode((ulong)(object)key!, buffer);
        if (typeof(TKey) == typeof(Guid)) return Encode((Guid)(object)key!, buffer);
        if (typeof(TKey) == typeof(string)) return Encode((string)(object)key!, buffer);
        if (typeof(TKey) == typeof(byte[])) return Encode((byte[])(object)key!, buffer);

        // Boxes a value type, unless the JIT optimizes it away; the generated mappings encode these keys themselves.
        if (key is INmdbxKey custom) return Written(custom.EncodeKey(buffer), buffer, typeof(TKey));

        throw new NotSupportedException($"{typeof(TKey)} is not supported as a primary key.");
    }

    /// <summary>Encodes a value of a type known at run time, or returns false if it's null.</summary>
    /// <exception cref="NotSupportedException">The type is not supported.</exception>
    internal static bool TryEncodeValue<TValue>(TValue value, Span<byte> buffer, out ReadOnlySpan<byte> key)
    {
        // Boxing makes a nullable value null or its underlying value.
        switch ((object?)value)
        {
            case null: key = default; return false;
            case int some: key = Encode(some, buffer); return true;
            case uint some: key = Encode(some, buffer); return true;
            case long some: key = Encode(some, buffer); return true;
            case ulong some: key = Encode(some, buffer); return true;
            case Guid some: key = Encode(some, buffer); return true;
            case string some: key = Encode(some, buffer); return true;
            case byte[] some: key = some; return true;
            case INmdbxKey some: key = Written(some.EncodeKey(buffer), buffer, typeof(TValue)); return true;
            default: throw new NotSupportedException($"{typeof(TValue)} is not supported as an indexed value.");
        }
    }

    /// <summary>The largest auto-incremented key of the integer type.</summary>
    internal static ulong MaxSequenceKey(Type keyType)
        => keyType == typeof(int) ? int.MaxValue
            : keyType == typeof(uint) ? uint.MaxValue
            : keyType == typeof(long) ? long.MaxValue
            : ulong.MaxValue;

    /// <summary>
    /// The values of a map from index values to primary keys of the type, sorted the way the primary keys are.
    /// </summary>
    internal static ValueMode MultiValueMode(Type keyType)
        => keyType == typeof(int) || keyType == typeof(uint) || keyType == typeof(long) || keyType == typeof(ulong)
            ? ValueMode.MultiOrdinal
            : keyType == typeof(Guid) ? ValueMode.MultiSamelength : ValueMode.Multi;

    // Native byte order, as Ordinal keys are compared.
    private static ReadOnlySpan<byte> Write<T>(T value, Span<byte> buffer)
        where T : unmanaged
    {
        MemoryMarshal.Write(buffer, in value);
        return buffer[..Unsafe.SizeOf<T>()];
    }

    private static T Read<T>(ReadOnlySpan<byte> key)
        where T : unmanaged
        => key.Length == Unsafe.SizeOf<T>() ? MemoryMarshal.Read<T>(key) : throw WrongLength(key, Unsafe.SizeOf<T>());

    private static ReadOnlySpan<byte> Written(int written, Span<byte> buffer, Type type)
        => written > 0 && written <= buffer.Length
            ? buffer[..written]
            : throw new InvalidOperationException($"{type} encoded a key of {written} bytes, not 1 to {buffer.Length}.");

    private static InvalidOperationException WrongLength(ReadOnlySpan<byte> key, int expected)
        => new($"The key has {key.Length} bytes, while {expected} were expected.");
}
