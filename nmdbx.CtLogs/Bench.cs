using System.Diagnostics;
using LZ4.Managed;
using nmdbx.CtLogs.Entities;

namespace nmdbx.CtLogs;

/// <summary>Compares the compression options on recent entries of logs.</summary>
public static class Bench
{
    public static async Task RunAsync(CtClient client, EntrySource source, string filter, int count, CancellationToken cancellationToken)
    {
        var logs = (await client.GetLogListAsync(cancellationToken))
            .Where(log => Matches(log, filter)).Take(4).ToList();
        if (logs.Count == 0)
        {
            Console.WriteLine($"No log matches \"{filter}\".");
            return;
        }

        foreach (var log in logs)
        {
            var treeSize = await client.GetTreeSizeAsync(log.Url, log.Kind, cancellationToken);
            var start = treeSize > (ulong)count ? treeSize - (ulong)count : 0;
            var entries = new List<EntryParts>();
            for (var next = start; next < treeSize;)
            {
                var end = source.RangeEnd(log.Kind, next, treeSize);
                // Not disposed: the entries are kept, with the buffers they're slices of.
                var fetched = (await source.FetchAsync(log.Url, log.Kind, next, end, treeSize, cancellationToken)).Entries;
                if (fetched.Count == 0)
                {
                    break;
                }

                entries.AddRange(fetched);
                next += (ulong)fetched.Count;
            }

            // The chain certificates, by fingerprint: in the entries, or fetched from a tiled log.
            var chain = new Dictionary<Fingerprint, byte[]>();
            foreach (var entry in entries)
            {
                for (var i = 0; i < entry.Chain.Length; i++)
                {
                    if (!chain.ContainsKey(entry.Chain[i]))
                    {
                        chain[entry.Chain[i]] = entry.ChainCertificates.Length > 0
                            ? entry.ChainCertificates[i].ToArray()
                            : await source.GetIssuerAsync(log.Url, entry.Chain[i], cancellationToken);
                    }
                }
            }

            var payloads = entries.Select(entry => (byte[])[.. entry.Leaf.Span, .. entry.Tail.Span]).ToList();
            var raw = entries.Sum(entry => (long)entry.Leaf.Length + entry.Tail.Length + entry.Chain.Sum(fp => chain[fp].Length));
            var deduplicated = payloads.Sum(payload => (long)payload.Length) + entries.Sum(entry => 32L * entry.Chain.Length);

            // Measured on the latest quarter; the dictionaries are made from the entries before it.
            var training = payloads.Take(payloads.Count - payloads.Count / 4).ToList();
            var test = payloads.Skip(training.Count).ToList();
            var testBytes = test.Sum(payload => (long)payload.Length);

            Console.WriteLine($"{log.Description} ({log.Kind}, {log.Url})");
            Console.WriteLine($"  {entries.Count} entries, {entries.Count(e => e.Format == EntryFormat.Precert)} precertificates, "
                + $"{chain.Count} distinct chain certificates");
            Console.WriteLine($"  as served:              {raw / (double)entries.Count,8:F0} B/entry");
            Console.WriteLine($"  chain deduplicated:     {deduplicated / (double)entries.Count,8:F0} B/entry "
                + $"(+{chain.Values.Sum(c => c.Length) / 1024.0:F0} KB of chain certificates once)");
            Console.WriteLine($"  payloads (last {test.Count}): {testBytes / (double)test.Count,8:F0} B/entry");
            Measure("LZ4 fast", test, payload => EntryCodec.Compress(payload, null, 1));
            Measure("LZ4 HC 9", test, payload => EntryCodec.Compress(payload, null, 9));
            Measure("LZ4 HC 12", test, payload => EntryCodec.Compress(payload, null, 12));
            var concatenated = new LZ4Dictionary(EntryCodec.Concatenate(training));
            Measure("+ concatenated dict.", test, payload => EntryCodec.Compress(payload, concatenated, 1));

            // The latest samples before the test entries, more and more of them.
            foreach (var samples in SampleCounts(training.Count))
            {
                var trained = LZ4Dictionary.Train(training.TakeLast(samples).Select(payload => (ReadOnlyMemory<byte>)payload));
                Measure($"+ FastCover, {samples}", test, payload => EntryCodec.Compress(payload, trained, 1));
            }
            Console.WriteLine();
        }
    }

    public static bool Matches(LogInfo log, string filter)
        => log.Description.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || log.Url.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || log.LogId == filter;

    // 256, 1,024, 4,096 and so on, then all of them.
    private static IEnumerable<int> SampleCounts(int available)
    {
        for (var count = 256; count < available; count *= 4)
        {
            yield return count;
        }

        yield return available;
    }

    private static void Measure(string name, List<byte[]> payloads, Func<byte[], byte[]> compress)
    {
        foreach (var payload in payloads.Take(20))
        {
            compress(payload);
        }

        var watch = Stopwatch.StartNew();
        var compressed = payloads.Sum(payload => (long)compress(payload).Length);
        var seconds = watch.Elapsed.TotalSeconds;
        var input = payloads.Sum(payload => (long)payload.Length);
        Console.WriteLine($"  {name + ":",-23} {compressed / (double)payloads.Count,8:F0} B/entry, "
            + $"ratio {input / (double)compressed:F2}, {input / seconds / 1e6:F0} MB/s");
    }
}
