using System.Buffers;
using LZ4.Managed;

namespace nmdbx.CtLogs;

/// <summary>A dictionary in use: its ID in the database, and its content digested for compression.</summary>
public sealed record ActiveDictionary(uint Id, LZ4Dictionary Dictionary);

/// <summary>
/// Compresses entries into LZ4 blocks: with the current dictionary if there is one, which favors small similar entries,
/// otherwise with the fast or the high compression algorithm of the level.
/// </summary>
/// <param name="level">1 for the fast algorithm, 2 to 12 for the high compression ones, without a dictionary.</param>
public sealed class EntryCodec(int level)
{
    private volatile ActiveDictionary? dictionary;

    /// <summary>The dictionary to compress with, or null for none.</summary>
    public ActiveDictionary? Dictionary
    {
        get => this.dictionary;
        set => this.dictionary = value;
    }

    public int Level => level;

    /// <summary>Compresses the data into a new LZ4 block.</summary>
    /// <param name="dictionaryId">The ID of the dictionary used, 0 for none.</param>
    public byte[] Compress(ReadOnlySpan<byte> data, out uint dictionaryId)
    {
        var current = this.dictionary;
        dictionaryId = current?.Id ?? 0;
        return Compress(data, current?.Dictionary, level);
    }

    public static byte[] Compress(ReadOnlySpan<byte> data, LZ4Dictionary? dictionary, int level)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(LZ4Codec.CompressBound(data.Length));
        try
        {
            var length = dictionary is not null ? LZ4Codec.Compress(data, buffer, dictionary, 1)
                : level >= 2 ? LZ4Codec.CompressHC(data, buffer, level, false)
                : LZ4Codec.Compress(data, buffer, 1);
            return buffer.AsSpan(0, length).ToArray();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Decompresses an LZ4 block of the known length, compressed with the dictionary content, if any.</summary>
    /// <exception cref="InvalidDataException">The block is malformed, or not of the length.</exception>
    public static byte[] Decompress(ReadOnlySpan<byte> block, int length, ReadOnlySpan<byte> dictionary)
    {
        var data = new byte[length];
        var written = dictionary.IsEmpty
            ? LZ4Codec.Decompress(block, data)
            : LZ4Codec.Decompress(block, data, dictionary);
        return written == length ? data : throw new InvalidDataException($"An LZ4 block decompressed to {written} bytes, not {length}.");
    }

    /// <summary>
    /// The content of a dictionary for entries like the samples: as LZ4 references at most the last 64 KB of a
    /// dictionary, it's the samples concatenated, most typical last, up to 64 KB. Each sample is cut to its first
    /// 2 KB, the certificate structure and the names common to most entries, rather than its keys and signatures.
    /// </summary>
    public static byte[] BuildDictionary(IReadOnlyList<byte[]> samples)
    {
        const int size = 64 * 1024;
        const int perSample = 2048;
        var content = new List<byte>(size);
        for (var i = samples.Count - 1; i >= 0 && content.Count < size; i--)
        {
            var sample = samples[i].AsSpan(0, Math.Min(perSample, samples[i].Length));
            content.InsertRange(0, sample.ToArray());
        }

        return content.Count > size ? content.GetRange(content.Count - size, size).ToArray() : content.ToArray();
    }
}
