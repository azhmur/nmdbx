using System.Buffers;
using LZ4.Managed;

namespace nmdbx.CtLogs;

/// <summary>
/// The LZ4 options <see cref="Bench"/> compares on entries: the fast and the high compression algorithms, and a
/// dictionary built as nmdbx.Orm builds the ones of the compressed entities.
/// </summary>
public static class EntryCodec
{
    /// <summary>Compresses the data into a new LZ4 block: with the dictionary, or with the algorithm of the level.</summary>
    /// <param name="level">1 for the fast algorithm, 2 to 12 for the high compression ones, without a dictionary.</param>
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
