using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using LZ4.Managed;
using nmdbx.Orm;

namespace nmdbx.CtLogs;

/// <summary>What and how to download.</summary>
/// <param name="Filters">Substrings of the descriptions or URLs of the logs to follow; all logs if empty.</param>
/// <param name="Backlog">How many of the latest entries to download, when a log is followed for the first time.</param>
/// <param name="FromStart">Whether to download new logs from their first entry, rather than the backlog.</param>
/// <param name="Window">How many batches or tiles of a log to fetch at the same time.</param>
/// <param name="CommitEntries">The entries a log buffers at most before it commits them.</param>
/// <param name="CommitInterval">How long a log buffers entries at most before it commits them.</param>
public sealed record DownloadOptions(
    IReadOnlyList<string> Filters,
    ulong Backlog,
    bool FromStart,
    int Window,
    TimeSpan Poll,
    TimeSpan LogListRefresh,
    int CommitEntries,
    TimeSpan CommitInterval);

/// <summary>
/// Follows the logs of the log list: downloads their new entries as they grow, and commits them in transactions of
/// each log, of the entries it buffered since its last commit.
/// </summary>
public sealed class Downloader(Store store, CtClient client, EntrySource source, EntryCodec codec, DownloadOptions options,
    TextWriter output)
{
    // The samples the first dictionary is built from: every 8th of the first entries, so they come from several logs.
    private const int DictionarySamples = 256;
    private const int SampleEvery = 8;

    private readonly List<byte[]> samples = [];
    private readonly ConcurrentDictionary<uint, LogStatus> logs = new();
    private Exception? fatal;
    private CancellationTokenSource? stop;
    private int dictionaryRequested;
    private long sampleCounter;
    private long entries;
    private long commits;
    private long rawBytes;
    private long storedBytes;

    /// <summary>The progress so far, e.g. to display it.</summary>
    public DownloadSnapshot Snapshot() => new(Interlocked.Read(ref this.entries), Interlocked.Read(ref this.commits),
        Interlocked.Read(ref this.rawBytes), Interlocked.Read(ref this.storedBytes), store.CertificateCount,
        client.ThrottledResponses, this.logs.Values.Select(log => log with { }).ToList());

    /// <summary>Follows the logs until cancelled, then commits what they buffered.</summary>
    /// <param name="report">Whether to write the progress to the output every 15 seconds.</param>
    /// <exception cref="MdbxException">The database failed, e.g. it's full, which stops all the logs.</exception>
    public async Task RunAsync(CancellationToken cancellationToken, bool report = true)
    {
        using var stop = this.stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = stop.Token;
        var running = new Dictionary<string, Task>();
        if (report)
        {
            _ = Task.Run(() => this.ReportAsync(token), CancellationToken.None);
        }

        while (!token.IsCancellationRequested)
        {
            try
            {
                var logs = (await client.GetLogListAsync(token))
                    .Where(log => options.Filters.Count == 0 || options.Filters.Any(filter => Bench.Matches(log, filter)))
                    .ToList();
                var registered = await store.WriteAsync(txn => Register(txn, logs), token);

                var started = 0;
                foreach (var log in registered)
                {
                    if (!running.TryGetValue(log.LogId, out var task) || task.IsCompleted)
                    {
                        running[log.LogId] = Task.Run(() => this.FollowAsync(log, token), CancellationToken.None);
                        started++;
                    }
                }

                output.WriteLine($"{Now} Log list: {registered.Count} logs, {started} newly followed.");
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                output.WriteLine($"{Now} The log list failed: {ex.Message}");
            }

            try
            {
                await Task.Delay(options.LogListRefresh, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        await Task.WhenAll(running.Values);
        if (this.fatal is not null)
        {
            throw this.fatal;
        }
    }

    private static string Now => DateTime.Now.ToString("HH:mm:ss");

    /// <summary>Adds the logs which are new, and updates the others, keeping how far they are downloaded.</summary>
    private static List<CtLog> Register(Txn txn, List<LogInfo> logs)
    {
        var table = txn.Table<CtLog>();
        var result = new List<CtLog>(logs.Count);
        foreach (var info in logs)
        {
            if (!table.ByLogId.TryGet(info.LogId, out var log))
            {
                log = new CtLog { LogId = info.LogId };
            }

            (log.Description, log.Operator, log.Url, log.Kind, log.State) =
                (info.Description, info.Operator, info.Url, info.Kind, info.State);
            table.Upsert(log);
            result.Add(log);
        }

        return result;
    }

    /// <summary>
    /// Downloads the entries of the log as it grows, until cancelled, or the end of a frozen log, and commits the
    /// buffered entries when there are enough, when they waited long enough, and when it stops.
    /// </summary>
    private async Task FollowAsync(CtLog log, CancellationToken cancellationToken)
    {
        var state = new LogState(log);
        var failures = 0;
        var stalled = 0;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    var treeSize = await client.GetTreeSizeAsync(log.Url, log.Kind, cancellationToken);
                    if (!log.Started)
                    {
                        var first = options.FromStart ? 0 : treeSize - Math.Min(treeSize, options.Backlog);
                        await store.WriteAsync(txn => Start(txn, log.Number, first, treeSize), cancellationToken);
                        (log.Started, state.Next, state.Committed) = (true, first, first);
                        output.WriteLine($"{Now} {log.Description}: from entry {first:N0} of {treeSize:N0}.");
                    }

                    var wait = options.Poll;
                    if (state.Next < treeSize)
                    {
                        var before = state.Next;
                        await this.DownloadAsync(state, treeSize, cancellationToken);
                        failures = 0;

                        // Some logs serve their latest entries a little after their tree head includes them.
                        if (state.Next == before)
                        {
                            if (stalled++ % 60 == 10)
                            {
                                output.WriteLine($"{Now} {log.Description}: the log doesn't serve entries from {before:N0} yet.");
                            }

                            wait = TimeSpan.FromSeconds(5);
                        }
                        else
                        {
                            (stalled, wait) = (0, TimeSpan.Zero);
                        }
                    }
                    else
                    {
                        (failures, stalled) = (0, 0);
                    }

                    var status = this.logs.GetOrAdd(log.Number, _ => new LogStatus(log.Description));
                    status.Behind = treeSize - Math.Min(treeSize, state.Next);
                    var caughtUp = state.Next >= treeSize;
                    var frozen = caughtUp && log.State == "readonly";
                    if (state.Entries.Count > 0 && (frozen || state.Buffered >= options.CommitInterval))
                    {
                        await this.CommitAsync(state, cancellationToken);
                    }

                    if (frozen)
                    {
                        return;
                    }

                    // Not past the time to commit what's buffered.
                    if (state.Entries.Count > 0)
                    {
                        var due = options.CommitInterval - state.Buffered;
                        wait = due < wait ? due : wait;
                    }

                    if (wait > TimeSpan.Zero)
                    {
                        await Task.Delay(wait, cancellationToken);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex) when (!IsFatal(ex))
                {
                    failures++;
                    var delay = TimeSpan.FromSeconds(Math.Min(30 * Math.Pow(2, failures - 1), 600));
                    output.WriteLine($"{Now} {log.Description}: {ex.Message} Retrying in {delay.TotalSeconds:F0}s.");
                    await Task.Delay(delay, cancellationToken);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            // The database can't be written: stop all the logs.
            Interlocked.CompareExchange(ref this.fatal, ex, null);
            this.stop?.Cancel();
        }
        finally
        {
            // Stopping: what's buffered is downloaded, so commit it, unless the database failed.
            if (state.Entries.Count > 0 && this.fatal is null)
            {
                try
                {
                    await this.CommitAsync(state, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    output.WriteLine($"{Now} {log.Description}: the last entries weren't committed: {ex.Message}");
                }
            }
        }
    }

    /// <summary>Errors of the database, rather than of a log: a full disk, or a damaged database.</summary>
    private static bool IsFatal(Exception ex)
        => ex is DbFullException or DbUnableExtendException or DbCorruptedException or FatalException
            or DbInvalidException or PermissionDeniedOrNotWriteableException;

    private static bool Start(Txn txn, uint number, ulong first, ulong treeSize)
    {
        var table = txn.Table<CtLog>();
        var log = table.Get(number);
        (log.Started, log.FirstIndex, log.NextIndex, log.TreeSize) = (true, first, first, treeSize);
        table.Update(log);
        return true;
    }

    /// <summary>
    /// Downloads entries from the next one of the log towards the tree size, a window of batches or tiles at a time,
    /// buffered in order, and commits the buffer whenever it has enough entries.
    /// </summary>
    private async Task DownloadAsync(LogState state, ulong treeSize, CancellationToken cancellationToken)
    {
        var log = state.Log;
        using var window = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var pending = new Queue<(ulong End, Task<PreparedBatch?> Batch)>();
        var cursor = state.Next;
        try
        {
            while (true)
            {
                while (pending.Count < options.Window && cursor < treeSize)
                {
                    var (start, end) = (cursor, source.RangeEnd(log.Kind, cursor, treeSize));
                    pending.Enqueue((end, Task.Run(() => this.PrepareAsync(log, start, end, treeSize, window.Token))));
                    cursor = end;
                }

                if (pending.Count == 0)
                {
                    return;
                }

                var (batchEnd, task) = pending.Dequeue();
                var batch = await task;
                if (batch is null)
                {
                    // None served yet: the rest of the window would leave a gap.
                    return;
                }

                state.Add(batch, treeSize);
                if (state.Entries.Count >= options.CommitEntries)
                {
                    await this.CommitAsync(state, cancellationToken);
                }

                if (state.Next < batchEnd)
                {
                    return;
                }
            }
        }
        finally
        {
            // The fetches of the window which aren't used: cancelled, and their failures observed.
            window.Cancel();
            foreach (var (_, task) in pending)
            {
                _ = task.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            }
        }
    }

    /// <summary>
    /// Commits the buffered entries of the log in a transaction of its own. If that fails, they're dropped, to be
    /// downloaded again from the last committed one.
    /// </summary>
    private async Task CommitAsync(LogState state, CancellationToken cancellationToken)
    {
        var count = state.Entries.Count;
        long shared;
        try
        {
            shared = await store.AppendAsync(state.Log.Number, state.Committed, state.TreeSize, state.Entries,
                state.LoggedCertificates, state.Certificates, state.RawBytes, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Still buffered: committed when the download stops.
            throw;
        }
        catch
        {
            state.Next = state.Committed;
            state.Clear();
            throw;
        }

        Interlocked.Add(ref this.entries, count);
        Interlocked.Add(ref this.rawBytes, state.RawBytes);
        Interlocked.Add(ref this.storedBytes, state.StoredBytes + shared);
        Interlocked.Increment(ref this.commits);
        if (this.logs.TryGetValue(state.Log.Number, out var status))
        {
            status.Entries += count;
        }

        state.Committed += (ulong)count;
        state.Clear();
    }

    /// <summary>
    /// Fetches the entries of a range and prepares them for storing: with their chains, and their certificates or
    /// precertificates compressed, unless they're stored already.
    /// </summary>
    private async Task<PreparedBatch?> PrepareAsync(CtLog log, ulong start, ulong end, ulong treeSize,
        CancellationToken cancellationToken)
    {
        var parts = await source.FetchAsync(log.Url, log.Kind, start, end, treeSize, cancellationToken);
        if (parts.Count == 0)
        {
            return null;
        }

        // The certificates or precertificates, which other logs may have logged, and stored already.
        var split = new (Fingerprint Fingerprint, Range SignedEntry, Range Extensions)?[parts.Count];
        for (var i = 0; i < parts.Count; i++)
        {
            split[i] = Split(parts[i]);
        }

        var checks = store.FindLoggedCertificates(split.Where(s => s is not null).Select(s => s!.Value.Fingerprint));
        var loggedCertificates = new Dictionary<Fingerprint, LoggedCertificate>();

        var certificates = new Dictionary<Fingerprint, byte[]>();
        var prepared = new CtEntry[parts.Count];
        long raw = 0;
        long stored = 0;
        for (var i = 0; i < parts.Count; i++)
        {
            var entry = parts[i];
            var chain = entry.Chain;
            for (var j = 0; j < chain.Length; j++)
            {
                var fingerprint = chain[j];

                // The certificates which may not be stored yet go with the entries, so a committed entry always
                // has its chain.
                int length;
                if (certificates.TryGetValue(fingerprint, out var der))
                {
                    length = der.Length;
                }
                else if (store.CertificateLength(fingerprint) is { } storedLength)
                {
                    length = storedLength;
                }
                else
                {
                    der = entry.ChainCertificates.Length > 0
                        ? entry.ChainCertificates[j].ToArray()
                        : await source.GetIssuerAsync(log.Url, fingerprint, cancellationToken);
                    certificates[fingerprint] = der;
                    length = der.Length;
                }

                raw += length;
            }

            raw += entry.Leaf.Length + entry.Tail.Length;
            if (split[i] is var (fingerprint1, signedRange, extensions))
            {
                var signedEntry = entry.Leaf.Span[signedRange];
                var check = entry.Format == EntryFormat.Precert ? Store.Check(signedEntry) : 0;
                if (!checks.TryGetValue(fingerprint1, out var known))
                {
                    loggedCertificates[fingerprint1] = this.CompressCertificate(fingerprint1, entry.Format, check, signedEntry, entry.Tail.Span);
                    checks[fingerprint1] = known = check;
                }

                // Unless the precertificate is stored with another signed entry: then in a payload of its own.
                if (known == check)
                {
                    prepared[i] = new CtEntry
                    {
                        Position = CtEntry.MakePosition(log.Number, start + (ulong)i),
                        Timestamp = entry.Timestamp,
                        Format = entry.Format,
                        Certificate = fingerprint1,
                        Extensions = entry.Leaf.Span[extensions].ToArray(),
                        Chain = chain,
                    };
                    stored += prepared[i].StoredLength;
                    continue;
                }
            }

            var payloadLength = entry.Leaf.Length + entry.Tail.Length;
            var payload = ArrayPool<byte>.Shared.Rent(payloadLength);
            try
            {
                entry.Leaf.Span.CopyTo(payload);
                entry.Tail.Span.CopyTo(payload.AsSpan(entry.Leaf.Length));
                this.Sample(payload.AsSpan(0, payloadLength));
                prepared[i] = new CtEntry
                {
                    Position = CtEntry.MakePosition(log.Number, start + (ulong)i),
                    Timestamp = entry.Timestamp,
                    Format = entry.Format,
                    LeafLength = entry.Leaf.Length,
                    RawLength = payloadLength,
                    Payload = codec.Compress(payload.AsSpan(0, payloadLength), out var dictionary),
                    Dictionary = dictionary,
                    Chain = chain,
                };
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(payload);
            }

            stored += prepared[i].StoredLength;
        }

        return new PreparedBatch(prepared, loggedCertificates, certificates, raw, stored);
    }

    /// <summary>
    /// The fingerprint of the certificate or the precertificate of an entry, and where the signed entry and the
    /// extensions of its leaf are; null for an entry which isn't stored with a logged certificate.
    /// </summary>
    private static (Fingerprint, Range, Range)? Split(EntryParts entry)
    {
        if (entry.Format == EntryFormat.Raw || (entry.Format == EntryFormat.Precert && entry.Tail.IsEmpty))
        {
            return null;
        }

        try
        {
            var (signedEntry, extensions) = CtFormat.SplitLeaf(entry.Leaf.Span, entry.Format);
            var fingerprint = entry.Format == EntryFormat.X509
                ? Fingerprint.Of(entry.Leaf.Span[signedEntry][3..])
                : Fingerprint.Of(entry.Tail.Span);
            return (fingerprint, signedEntry, extensions);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private LoggedCertificate CompressCertificate(Fingerprint fingerprint, EntryFormat format, ulong check,
        ReadOnlySpan<byte> signedEntry, ReadOnlySpan<byte> precertificate)
    {
        var length = signedEntry.Length + precertificate.Length;
        var payload = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            signedEntry.CopyTo(payload);
            precertificate.CopyTo(payload.AsSpan(signedEntry.Length));
            this.Sample(payload.AsSpan(0, length));
            return new LoggedCertificate
            {
                Sha256 = fingerprint,
                Format = format,
                Check = check,
                SignedEntryLength = signedEntry.Length,
                RawLength = length,
                Payload = codec.Compress(payload.AsSpan(0, length), out var dictionary),
                Dictionary = dictionary,
            };
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(payload);
        }
    }

    /// <summary>Collects samples until there are enough for the first dictionary, which it then stores and uses.</summary>
    private void Sample(ReadOnlySpan<byte> payload)
    {
        if (codec.Dictionary is not null || Volatile.Read(ref this.dictionaryRequested) != 0
            || Interlocked.Increment(ref this.sampleCounter) % SampleEvery != 0)
        {
            return;
        }

        lock (this.samples)
        {
            if (this.samples.Count >= DictionarySamples)
            {
                return;
            }

            this.samples.Add(payload.ToArray());
            if (this.samples.Count < DictionarySamples)
            {
                return;
            }
        }

        Interlocked.Exchange(ref this.dictionaryRequested, 1);
        var content = EntryCodec.BuildDictionary(this.samples);
        _ = Task.Run(async () =>
        {
            var id = await store.WriteAsync(txn =>
            {
                var dictionary = new CompressionDictionary { Content = content, CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
                txn.Table<CompressionDictionary>().Insert(dictionary);
                return dictionary.Id;
            }, CancellationToken.None);

            // Once it's committed: an entry is never stored with a dictionary which isn't.
            codec.Dictionary = new ActiveDictionary(id, new LZ4Dictionary(content));
            output.WriteLine($"{Now} Built LZ4 dictionary {id} from {DictionarySamples} entries ({content.Length / 1024} KB).");
        });
    }

    private async Task ReportAsync(CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        long lastEntries = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(15), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            var (count, raw, stored) = (Interlocked.Read(ref this.entries), Interlocked.Read(ref this.rawBytes),
                Interlocked.Read(ref this.storedBytes));
            var rate = (count - lastEntries) / watch.Elapsed.TotalSeconds;
            (lastEntries, watch) = (count, Stopwatch.StartNew());

            var behind = this.logs.Values.Where(value => value.Behind > 0).OrderByDescending(value => value.Behind).ToList();
            var most = behind.Count > 0 ? $", most behind: {behind[0].Name} by {behind[0].Behind:N0}" : "";
            output.WriteLine($"{Now} {count:N0} entries committed ({rate:N0}/s, {Interlocked.Read(ref this.commits):N0} commits), "
                + $"{raw / 1e6:N0} MB as served, {stored / 1e6:N0} MB stored (x{(stored == 0 ? 0 : raw / (double)stored):F1}), "
                + $"{store.CertificateCount:N0} chain certificates, {client.ThrottledResponses:N0} throttled requests; "
                + $"{behind.Count} logs behind{most}");
        }
    }

    /// <summary>A log being followed, as displayed: how many entries it's behind, and stored in this run.</summary>
    public sealed record LogStatus(string Name)
    {
        public ulong Behind { get; set; }

        public long Entries { get; set; }
    }

    /// <summary>The progress of a run: the entries committed, and the logs.</summary>
    public sealed record DownloadSnapshot(long Entries, long Commits, long RawBytes, long StoredBytes, int Certificates,
        long Throttled, IReadOnlyList<LogStatus> Logs);

    /// <summary>The entries of a range, prepared for storing.</summary>
    /// <param name="LoggedCertificates">The ones which weren't stored when the batch was prepared.</param>
    private sealed record PreparedBatch(CtEntry[] Entries, Dictionary<Fingerprint, LoggedCertificate> LoggedCertificates,
        Dictionary<Fingerprint, byte[]> Certificates, long RawBytes, long StoredBytes);

    /// <summary>A log being followed: how far it's downloaded and committed, and the entries buffered in between.</summary>
    private sealed class LogState(CtLog log)
    {
        private long bufferedSince;

        public CtLog Log { get; } = log;

        /// <summary>The next entry to download, past the buffered ones.</summary>
        public ulong Next { get; set; } = log.NextIndex;

        /// <summary>The next entry to commit: the first buffered one.</summary>
        public ulong Committed { get; set; } = log.NextIndex;

        public List<CtEntry> Entries { get; } = [];

        public Dictionary<Fingerprint, LoggedCertificate> LoggedCertificates { get; } = [];

        public Dictionary<Fingerprint, byte[]> Certificates { get; } = [];

        public long RawBytes { get; private set; }

        public long StoredBytes { get; private set; }

        public ulong TreeSize { get; private set; }

        /// <summary>How long the oldest buffered entries wait.</summary>
        public TimeSpan Buffered => this.Entries.Count == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(this.bufferedSince);

        public void Add(PreparedBatch batch, ulong treeSize)
        {
            if (this.Entries.Count == 0)
            {
                this.bufferedSince = Stopwatch.GetTimestamp();
            }

            this.Entries.AddRange(batch.Entries);
            foreach (var (fingerprint, der) in batch.Certificates)
            {
                this.Certificates.TryAdd(fingerprint, der);
            }

            foreach (var (fingerprint, certificate) in batch.LoggedCertificates)
            {
                this.LoggedCertificates.TryAdd(fingerprint, certificate);
            }

            (this.RawBytes, this.StoredBytes) = (this.RawBytes + batch.RawBytes, this.StoredBytes + batch.StoredBytes);
            this.TreeSize = Math.Max(this.TreeSize, treeSize);
            this.Next += (ulong)batch.Entries.Length;
        }

        public void Clear()
        {
            this.Entries.Clear();
            this.LoggedCertificates.Clear();
            this.Certificates.Clear();
            (this.RawBytes, this.StoredBytes) = (0, 0);
        }
    }
}
