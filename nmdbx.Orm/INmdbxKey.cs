namespace nmdbx.Orm;

/// <summary>
/// A value which encodes itself into the bytes of a map key, so it can be a primary key or an indexed value of its own
/// type. The maps order their keys by these bytes, so the encoding decides the order of <c>All</c> and of the ranges.
/// </summary>
/// <remarks>Implement <see cref="INmdbxKey{TSelf}"/>, which the source generator recognizes.</remarks>
public interface INmdbxKey
{
    /// <summary>Encodes the value into the buffer, which has <see cref="EntityKeys.BufferSize"/> bytes.</summary>
    /// <returns>The number of bytes written, which are the key: 1 to <see cref="EntityKeys.BufferSize"/>.</returns>
    int EncodeKey(Span<byte> buffer);
}

/// <summary>A value of the type which encodes itself into map keys, and decodes from them.</summary>
/// <typeparam name="TSelf">The type itself.</typeparam>
/// <example>
/// <code>
/// public readonly record struct Fingerprint(ulong High, ulong Low) : INmdbxKey&lt;Fingerprint&gt;
/// {
///     public int EncodeKey(Span&lt;byte&gt; buffer)
///     {
///         BinaryPrimitives.WriteUInt64BigEndian(buffer, this.High);
///         BinaryPrimitives.WriteUInt64BigEndian(buffer[8..], this.Low);
///         return 16;
///     }
///
///     public static Fingerprint DecodeKey(ReadOnlySpan&lt;byte&gt; key)
///         => new(BinaryPrimitives.ReadUInt64BigEndian(key), BinaryPrimitives.ReadUInt64BigEndian(key[8..]));
/// }
/// </code>
/// </example>
public interface INmdbxKey<TSelf> : INmdbxKey
    where TSelf : INmdbxKey<TSelf>
{
    /// <summary>Decodes a key which <see cref="INmdbxKey.EncodeKey"/> encoded.</summary>
    static abstract TSelf DecodeKey(ReadOnlySpan<byte> key);
}
