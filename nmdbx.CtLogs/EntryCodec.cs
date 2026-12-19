using System.Buffers;
using LZ4.Managed;

namespace nmdbx.CtLogs;

/// <summary>
/// The LZ4 options <see cref="Bench"/> compares on entries: the fast and the high compression algorithms, and the
/// dictionaries of samples concatenated or trained with FastCover, as nmdbx.Orm trains the ones of the compressed entities.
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
    /// The dictionary nmdbx.Orm built before it trained them, to compare with: the samples concatenated, the last
    /// ones last, up to the 64 KB LZ4 references, each cut to its first 2 KB, the certificate structure and the names
    /// common to most entries, rather than its keys and signatures. So it holds the last 32 samples or so.
    /// </summary>
    public static byte[] Concatenate(IReadOnlyList<byte[]> samples)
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
