using System.Buffers;
using System.Buffers.Text;
using System.Text.Json;

namespace nmdbx.CtLogs;

/// <summary>An entry of <c>get-entries</c>, whose base64 fields are decoded.</summary>
public readonly record struct RawEntry(ReadOnlyMemory<byte> LeafInput, ReadOnlyMemory<byte> ExtraData);

/// <summary>
/// The entries of a <c>get-entries</c> response, decoded into one pooled buffer rather than an array each: dispose it
/// once done with them, or with slices of them.
/// </summary>
public sealed class EntryBatch : IDisposable
{
    private readonly PooledBuffer buffer;

    private EntryBatch(PooledBuffer buffer, List<RawEntry> entries)
    {
        this.buffer = buffer;
        this.Entries = entries;
    }

    public IReadOnlyList<RawEntry> Entries { get; }

    public void Dispose() => this.buffer.Dispose();

    /// <summary>Reads <c>{"entries": [{"leaf_input": "…", "extra_data": "…"}, …]}</c>; other members are skipped.</summary>
    /// <exception cref="JsonException">The JSON is malformed, or not of that shape.</exception>
    /// <exception cref="FormatException">A field isn't base64.</exception>
    public static EntryBatch Parse(ReadOnlySpan<byte> json)
    {
        // Decoded, the base64 strings take 3/4 of their length at most, and they're a part of the JSON.
        var buffer = PooledBuffer.Rent((json.Length / 4 * 3) + 3);
        try
        {
            var output = buffer.Array;
            var written = 0;
            var entries = new List<RawEntry>();
            var reader = new Utf8JsonReader(json);
            if (Next(ref reader) != JsonTokenType.StartObject)
            {
                throw new JsonException("The response of get-entries isn't an object.");
            }

            while (Next(ref reader) == JsonTokenType.PropertyName)
            {
                var isEntries = reader.ValueTextEquals("entries"u8);
                Next(ref reader);
                if (!isEntries || reader.TokenType == JsonTokenType.Null)
                {
                    reader.Skip();
                    continue;
                }

                if (reader.TokenType != JsonTokenType.StartArray)
                {
                    throw new JsonException("The entries of get-entries aren't an array.");
                }

                while (Next(ref reader) == JsonTokenType.StartObject)
                {
                    ReadOnlyMemory<byte> leafInput = default, extraData = default;
                    while (Next(ref reader) == JsonTokenType.PropertyName)
                    {
                        if (reader.ValueTextEquals("leaf_input"u8))
                        {
                            Next(ref reader);
                            leafInput = Decode(ref reader, output, ref written);
                        }
                        else if (reader.ValueTextEquals("extra_data"u8))
                        {
                            Next(ref reader);
                            extraData = Decode(ref reader, output, ref written);
                        }
                        else
                        {
                            Next(ref reader);
                            reader.Skip();
                        }
                    }

                    entries.Add(new RawEntry(leafInput, extraData));
                }

                if (reader.TokenType != JsonTokenType.EndArray)
                {
                    throw new JsonException("An entry of get-entries isn't an object.");
                }
            }

            return new EntryBatch(buffer, entries);
        }
        catch
        {
            buffer.Dispose();
            throw;
        }
    }

    private static JsonTokenType Next(ref Utf8JsonReader reader)
        => reader.Read() ? reader.TokenType : throw new JsonException("The response of get-entries ends early.");

    /// <summary>Decodes a base64 string to the end of <paramref name="output"/>; null is empty.</summary>
    private static ReadOnlyMemory<byte> Decode(ref Utf8JsonReader reader, byte[] output, ref int written)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("A base64 field of get-entries isn't a string.");
        }

        byte[]? unescaped = null;
        try
        {
            // Some servers escape the slash: unescaped, the string is no longer.
            var base64 = reader.ValueSpan;
            if (reader.ValueIsEscaped)
            {
                unescaped = ArrayPool<byte>.Shared.Rent(reader.ValueSpan.Length);
                base64 = unescaped.AsSpan(0, reader.CopyString(unescaped));
            }

            if (Base64.DecodeFromUtf8(base64, output.AsSpan(written), out _, out var length) != OperationStatus.Done)
            {
                throw new FormatException("A field of get-entries isn't base64.");
            }

            var decoded = output.AsMemory(written, length);
            written += length;
            return decoded;
        }
        finally
        {
            if (unescaped is not null)
            {
                ArrayPool<byte>.Shared.Return(unescaped);
            }
        }
    }
}
