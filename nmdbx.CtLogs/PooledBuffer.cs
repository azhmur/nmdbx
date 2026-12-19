using System.Buffers;

namespace nmdbx.CtLogs;

/// <summary>
/// Bytes in an array rented from <see cref="ArrayPool{T}.Shared"/>, which goes back to it on dispose: nothing may use
/// <see cref="Memory"/>, or a slice of it, after that.
/// </summary>
public sealed class PooledBuffer : IDisposable
{
    private const int MinCapacity = 64 * 1024;
    private const int MaxInitialCapacity = 16 * 1024 * 1024;

    private byte[]? array;
    private readonly int length;

    private PooledBuffer(byte[] array, int length)
    {
        this.array = array;
        this.length = length;
    }

    public ReadOnlyMemory<byte> Memory
        => this.array?.AsMemory(0, this.length) ?? throw new ObjectDisposedException(nameof(PooledBuffer));

    /// <summary>The whole rented array, to write to: <see cref="Rent"/>'s buffers are of its length.</summary>
    internal byte[] Array => this.array ?? throw new ObjectDisposedException(nameof(PooledBuffer));

    /// <summary>A buffer of at least <paramref name="capacity"/> bytes, to write to through <see cref="Array"/>.</summary>
    internal static PooledBuffer Rent(int capacity)
    {
        var rented = ArrayPool<byte>.Shared.Rent(capacity);
        return new PooledBuffer(rented, rented.Length);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref this.array, null) is { } rented)
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Reads the whole content as it arrives, into a pooled array which doubles when it's full.</summary>
    public static async Task<PooledBuffer> ReadAsync(HttpContent content, CancellationToken cancellationToken)
    {
        // The length is the compressed one, if any, when the content is decompressed on the way: a start.
        var capacity = (int)Math.Clamp(content.Headers.ContentLength ?? 0, MinCapacity, MaxInitialCapacity);
        var rented = ArrayPool<byte>.Shared.Rent(capacity);
        var length = 0;
        try
        {
            await using var stream = await content.ReadAsStreamAsync(cancellationToken);
            while (true)
            {
                if (length == rented.Length)
                {
                    var larger = ArrayPool<byte>.Shared.Rent(rented.Length * 2);
                    rented.AsSpan(0, length).CopyTo(larger);
                    ArrayPool<byte>.Shared.Return(rented);
                    rented = larger;
                }

                var read = await stream.ReadAsync(rented.AsMemory(length), cancellationToken);
                if (read == 0)
                {
                    return new PooledBuffer(rented, length);
                }

                length += read;
            }
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(rented);
            throw;
        }
    }
}
