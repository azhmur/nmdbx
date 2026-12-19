using System.Collections.Concurrent;
using nmdbx.CtLogs.Entities;

namespace nmdbx.CtLogs;

/// <summary>Fetches the entries of logs of both APIs, and the issuer certificates of tiled logs.</summary>
public sealed class EntrySource(CtClient client, int batchSize)
{
    // The chain certificates of tiled logs, which entries refer to by fingerprint, fetched once.
    private readonly ConcurrentDictionary<Fingerprint, Task<byte[]>> issuers = new();

    /// <summary>
    /// The end of the range to fetch from <paramref name="start"/>: a batch of <c>get-entries</c>, or the rest of the
    /// data tile, which can't go past the tree.
    /// </summary>
    public ulong RangeEnd(LogKind kind, ulong start, ulong treeSize)
        => Math.Min(treeSize, kind == LogKind.Tiled
            ? ((start / CtClient.TileWidth) + 1) * CtClient.TileWidth
            : start + (ulong)batchSize);

    /// <summary>
    /// The entries from <paramref name="start"/> to <paramref name="end"/>, excluded, in order. Fewer, possibly none,
    /// if the log doesn't serve the rest yet: some serve their latest entries or tiles a little after their tree head
    /// or checkpoint includes them.
    /// </summary>
    public async Task<FetchedEntries> FetchAsync(string url, LogKind kind, ulong start, ulong end, ulong treeSize,
        CancellationToken cancellationToken)
    {
        var fetched = new FetchedEntries((int)(end - start));
        try
        {
            await this.FetchAsync(fetched, url, kind, start, end, treeSize, cancellationToken);
            return fetched;
        }
        catch
        {
            fetched.Dispose();
            throw;
        }
    }

    private async Task FetchAsync(FetchedEntries fetched, string url, LogKind kind, ulong start, ulong end,
        ulong treeSize, CancellationToken cancellationToken)
    {
        var entries = fetched.Entries;
        if (kind == LogKind.Rfc6962)
        {
            // A log returns fewer entries than asked when it caps its batches.
            while (start + (ulong)entries.Count < end)
            {
                var from = start + (ulong)entries.Count;
                EntryBatch batch;
                try
                {
                    batch = await client.GetEntriesAsync(url, from, end - 1, cancellationToken);
                }
                catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.BadRequest)
                {
                    // Some logs answer 400 rather than nothing, from a replica behind the one of the tree head.
                    break;
                }

                // Held until the entries are done with: they're slices of it.
                fetched.Hold(batch);
                if (batch.Entries.Count == 0)
                {
                    break;
                }

                foreach (var entry in batch.Entries.Take((int)(end - from)))
                {
                    entries.Add(CtFormat.ParseRfc6962(entry.LeafInput, entry.ExtraData));
                }
            }

            return;
        }

        for (var tile = start / CtClient.TileWidth; tile * CtClient.TileWidth < end; tile++)
        {
            var first = tile * CtClient.TileWidth;
            var width = (int)Math.Min(CtClient.TileWidth, treeSize - first);

            // A partial tile is deleted once the full one is published. And some logs publish their full tiles a little
            // after their checkpoint includes them: then none is served yet.
            var data = await client.GetTileAsync(url, tile, width, cancellationToken)
                ?? (width < CtClient.TileWidth ? await client.GetTileAsync(url, tile, CtClient.TileWidth, cancellationToken) : null);
            if (data is null)
            {
                break;
            }

            fetched.Hold(data);
            var leafBuffer = PooledBuffer.Rent(CtFormat.TileLeavesSize(data.Memory.Length));
            fetched.Hold(leafBuffer);
            var leaves = CtFormat.ParseTile(data.Memory, leafBuffer.Array);
            if (leaves.Count < width)
            {
                throw new InvalidDataException($"{url}: the tile {tile} has {leaves.Count} entries, not {width}.");
            }

            for (var i = Math.Max(start, first) - first; i < Math.Min(end, first + (ulong)leaves.Count) - first; i++)
            {
                entries.Add(leaves[(int)i]);
            }
        }
    }

    /// <summary>A chain certificate of a tiled log, fetched once for all logs.</summary>
    public async Task<byte[]> GetIssuerAsync(string url, Fingerprint fingerprint, CancellationToken cancellationToken)
    {
        var task = this.issuers.GetOrAdd(fingerprint, _ => client.GetIssuerAsync(url, fingerprint, CancellationToken.None));
        try
        {
            return await task.WaitAsync(cancellationToken);
        }
        catch when (task.IsFaulted)
        {
            // Not cached: another log, or a later try, can fetch it.
            this.issuers.TryRemove(new KeyValuePair<Fingerprint, Task<byte[]>>(fingerprint, task));
            throw;
        }
    }

    /// <summary>Forgets the issuers which are stored, to bound the memory.</summary>
    public void Forget(Fingerprint fingerprint) => this.issuers.TryRemove(fingerprint, out _);
}

/// <summary>
/// Fetched entries, whose parts are slices of pooled buffers: of the decoded batches, or of the tiles and their leaves.
/// Dispose it once done with the entries, to return the buffers; or keep the entries, and leave it and the buffers to
/// the GC.
/// </summary>
public sealed class FetchedEntries(int capacity) : IDisposable
{
    private readonly List<IDisposable> buffers = [];

    public List<EntryParts> Entries { get; } = new(capacity);

    internal void Hold(IDisposable buffer) => this.buffers.Add(buffer);

    public void Dispose()
    {
        foreach (var buffer in this.buffers)
        {
            buffer.Dispose();
        }

        this.buffers.Clear();
    }
}
