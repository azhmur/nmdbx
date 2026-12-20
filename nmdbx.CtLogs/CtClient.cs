using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using nmdbx.CtLogs.Entities;

namespace nmdbx.CtLogs;

/// <summary>A log of the log list, which this tool can download.</summary>
public sealed record LogInfo(string LogId, string Description, string Operator, string Url, LogKind Kind, string State);

/// <summary>Talks to logs: the RFC 6962 API, the static CT API, and the log list of Chrome.</summary>
/// <param name="perSite">The requests at most at the same time to a site: the logs of an operator often share limits.</param>
public sealed class CtClient(HttpClient http, TextWriter log, int perSite = 2)
{
    // The requests at once, per site; the pauses and gaps after throttling, per host, as logs limit their hosts apart.
    private readonly ConcurrentDictionary<string, SemaphoreSlim> sites = new();
    private readonly ConcurrentDictionary<string, HostThrottle> hosts = new();
    private long throttledResponses;

    /// <summary>The responses which throttled a request so far: 429 Too Many Requests, or 503 Service Unavailable.</summary>
    public long ThrottledResponses => Interlocked.Read(ref this.throttledResponses);

    /// <summary>
    /// Whether to write the retries and pauses of throttled requests to the log; not when they're displayed otherwise,
    /// e.g. by host in the live view.
    /// </summary>
    public bool ReportThrottling { get; set; } = true;

    public const string LogListUrl = "https://www.gstatic.com/ct/log_list/v3/log_list.json";

    /// <summary>The entries of a data tile of the static CT API.</summary>
    public const int TileWidth = 256;

    private const int MaxAttempts = 8;

    public static HttpClient CreateHttpClient(string userAgent)
    {
        var handler = new SocketsHttpHandler
        {
            // Tiles and JSON are often served compressed.
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            MaxConnectionsPerServer = 8,
        };

        var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        return http;
    }

    /// <summary>The logs of the log list which have entries to download: not pending, rejected or retired.</summary>
    public async Task<List<LogInfo>> GetLogListAsync(CancellationToken cancellationToken)
    {
        var list = await this.GetJsonAsync(new Uri(LogListUrl), CtJson.Default.LogListJson, cancellationToken);

        var logs = new List<LogInfo>();
        foreach (var op in list.Operators)
        {
            foreach (var entry in op.Logs ?? [])
            {
                if (Downloadable(entry.State) is { } state)
                {
                    logs.Add(new LogInfo(entry.LogId, entry.Description, op.Name, WithSlash(entry.Url), LogKind.Rfc6962, state));
                }
            }

            foreach (var entry in op.TiledLogs ?? [])
            {
                if (Downloadable(entry.State) is { } state)
                {
                    logs.Add(new LogInfo(entry.LogId, entry.Description, op.Name, WithSlash(entry.MonitoringUrl),
                        LogKind.Tiled, state));
                }
            }
        }

        return logs;
    }

    /// <summary>
    /// How often the host of the URL throttled a request with a 429 or a 503 so far, and how long ago it last did;
    /// null if it never did.
    /// </summary>
    public (long Responses, TimeSpan Since)? Throttling(string url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri) && this.hosts.TryGetValue(uri.Host, out var host)
            && host.Since is { } since
                ? (host.Responses, since)
                : null;

    /// <summary>The size of the tree: of the signed tree head, or the checkpoint of a tiled log.</summary>
    public async Task<ulong> GetTreeSizeAsync(string url, LogKind kind, CancellationToken cancellationToken)
    {
        if (kind == LogKind.Rfc6962)
        {
            var sth = await this.GetJsonAsync(new Uri(url + "ct/v1/get-sth"), CtJson.Default.SthJson, cancellationToken);
            return sth.TreeSize;
        }

        // The checkpoint note: the origin, the tree size, the root hash, then the signatures.
        var checkpoint = Encoding.UTF8.GetString(await this.GetBytesAsync(new Uri(url + "checkpoint"), cancellationToken)
            ?? throw new HttpRequestException("The checkpoint is missing."));
        var lines = checkpoint.Split('\n');
        return lines.Length > 1 && ulong.TryParse(lines[1], out var size)
            ? size
            : throw new FormatException("The checkpoint has no tree size.");
    }

    /// <summary>
    /// The entries from <paramref name="start"/> to <paramref name="end"/>, both included, of an RFC 6962 log, which
    /// can return fewer than asked; in a pooled buffer to dispose once done with them.
    /// </summary>
    public async Task<EntryBatch> GetEntriesAsync(string url, ulong start, ulong end, CancellationToken cancellationToken)
    {
        var uri = new Uri($"{url}ct/v1/get-entries?start={start}&end={end}");
        return await this.SendAsync(uri, async (content, token) =>
            {
                using var json = await PooledBuffer.ReadAsync(content, token);
                return EntryBatch.Parse(json.Memory.Span);
            }, cancellationToken)
            ?? throw new HttpRequestException($"{uri} is not found.", null, HttpStatusCode.NotFound);
    }

    /// <summary>
    /// A data tile of a tiled log: full, or partial with <paramref name="width"/> entries, in a pooled buffer to dispose
    /// once done with it. Null if it's not found.
    /// </summary>
    public Task<PooledBuffer?> GetTileAsync(string url, ulong tile, int width, CancellationToken cancellationToken)
    {
        var path = $"{url}tile/data/{TilePath(tile)}" + (width < TileWidth ? $".p/{width}" : "");
        return this.SendAsync(new Uri(path), PooledBuffer.ReadAsync, cancellationToken);
    }

    /// <summary>A chain certificate of a tiled log, by its fingerprint.</summary>
    public async Task<byte[]> GetIssuerAsync(string url, Fingerprint fingerprint, CancellationToken cancellationToken)
    {
        var certificate = await this.GetBytesAsync(new Uri($"{url}issuer/{fingerprint}"), cancellationToken)
            ?? throw new HttpRequestException($"The issuer {fingerprint} is missing.");
        return Fingerprint.Of(certificate) == fingerprint
            ? certificate
            : throw new FormatException($"The issuer {fingerprint} has another fingerprint.");
    }

    /// <summary>The path of a tile index: groups of 3 digits, all but the last with an "x", e.g. x001/x234/067.</summary>
    public static string TilePath(ulong index)
    {
        var groups = new List<string>();
        do
        {
            groups.Insert(0, (index % 1000).ToString("000"));
            index /= 1000;
        }
        while (index > 0);

        for (var i = 0; i < groups.Count - 1; i++)
        {
            groups[i] = "x" + groups[i];
        }

        return string.Join('/', groups);
    }

    /// <summary>The site of a host: its last two labels, e.g. geomys.org for tuscolo2027h1.skylight.geomys.org.</summary>
    private static string Site(Uri uri)
    {
        var labels = uri.Host.Split('.');
        return labels.Length <= 2 ? uri.Host : string.Join('.', labels[^2..]);
    }

    private static string? Downloadable(Dictionary<string, JsonElement>? state)
        => state?.Keys.FirstOrDefault() is { } name && name is "usable" or "qualified" or "readonly" ? name : null;

    private static string WithSlash(string url) => url.EndsWith('/') ? url : url + "/";

    /// <summary>A JSON document, read as it arrives, rather than buffered whole.</summary>
    private async Task<T> GetJsonAsync<T>(Uri uri, JsonTypeInfo<T> type, CancellationToken cancellationToken)
        where T : class
        => await this.SendAsync(uri, async (content, token) =>
            {
                await using var stream = await content.ReadAsStreamAsync(token);
                return await JsonSerializer.DeserializeAsync(stream, type, token)
                    ?? throw new FormatException($"{uri} is empty.");
            }, cancellationToken)
            ?? throw new HttpRequestException($"{uri} is not found.", null, HttpStatusCode.NotFound);

    private Task<byte[]?> GetBytesAsync(Uri uri, CancellationToken cancellationToken)
        => this.SendAsync(uri, (content, token) => content.ReadAsByteArrayAsync(token), cancellationToken);

    /// <summary>
    /// Sends a GET and reads the content with <paramref name="read"/>, and retries both on network errors, timeouts, 429
    /// and 5xx, with exponential backoff or as the log asks in Retry-After. Returns null for 404.
    /// </summary>
    private async Task<T?> SendAsync<T>(Uri uri, Func<HttpContent, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken)
        where T : class
    {
        for (var attempt = 1; ; attempt++)
        {
            TimeSpan? retryAfter = null;
            var (failure, throttled) = ("", false);
            var site = this.sites.GetOrAdd(Site(uri), _ => new SemaphoreSlim(perSite));
            var host = this.hosts.GetOrAdd(uri.Host, _ => new HostThrottle());
            // Not while the host is paused, waiting without a slot of the site, which its other hosts may use meanwhile.
            if (host.Wait() is var wait && wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken);
            }

            // The timeout of the client covers the headers only: this one covers the content too.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(http.Timeout);
            HttpResponseMessage? response = null;
            await site.WaitAsync(cancellationToken);
            try
            {
                // The headers only: the content is read as it arrives, into the buffers of the reader.
                response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is null)
            {
                failure = ex.Message;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                failure = "timeout";
            }
            finally
            {
                site.Release();
            }

            using (response)
            {
                if (response is { IsSuccessStatusCode: true })
                {
                    try
                    {
                        return await read(response.Content, timeout.Token);
                    }
                    catch (HttpRequestException ex) when (ex.StatusCode is null)
                    {
                        failure = ex.Message;
                    }
                    catch (IOException ex)
                    {
                        // The connection dropped while the content arrived.
                        failure = ex.Message;
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        failure = "timeout";
                    }
                }
                else if (response is not null)
                {
                    var status = (int)response.StatusCode;
                    if (response.StatusCode == HttpStatusCode.NotFound)
                    {
                        return null;
                    }

                    if (status != 429 && status < 500)
                    {
                        throw new HttpRequestException($"{uri}: {status} {response.ReasonPhrase}", null, response.StatusCode);
                    }

                    failure = $"{status} {response.ReasonPhrase}";
                    retryAfter = response.Headers.RetryAfter?.Delta
                        ?? (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow);

                    // Too many requests, or an overloaded host: all of its requests pause, and then space out.
                    if (status is 429 or 503)
                    {
                        throttled = true;
                        Interlocked.Increment(ref this.throttledResponses);
                        if (host.Throttled(retryAfter) is { } pause && attempt >= 4 && this.ReportThrottling)
                        {
                            log.WriteLine($"  {uri.Host}: {failure}, pausing its requests for {pause.TotalSeconds:F0}s");
                        }
                    }
                }
            }

            if (attempt == MaxAttempts)
            {
                throw new HttpRequestException($"{uri}: {failure}, after {attempt} attempts.");
            }

            var delay = retryAfter is { } asked && asked > TimeSpan.Zero
                ? TimeSpan.FromSeconds(Math.Min(asked.TotalSeconds, 300))
                : TimeSpan.FromSeconds(Math.Min(Math.Pow(2, attempt), 60) * (0.5 + Random.Shared.NextDouble()));
            if (attempt >= 4 && (!throttled || this.ReportThrottling))
            {
                log.WriteLine($"  {uri.Host}: {failure}, retrying in {delay.TotalSeconds:F0}s");
            }

            await Task.Delay(delay, cancellationToken);
        }
    }
}

/// <summary>
/// The pause of a host which throttled a request with a 429 or a 503: its other requests don't start until its
/// Retry-After, or a second, rather than collect a 429 each.
/// </summary>
internal sealed class HostThrottle
{
    private static readonly TimeSpan DefaultPause = TimeSpan.FromSeconds(1);

    private readonly Lock gate = new();
    private DateTimeOffset pausedUntil;
    private long responses;
    private long lastResponse;

    /// <summary>The responses which throttled a request of the host so far.</summary>
    public long Responses => Interlocked.Read(ref this.responses);

    /// <summary>How long ago the host last throttled a request; null if it never did.</summary>
    public TimeSpan? Since
    {
        get
        {
            var last = Interlocked.Read(ref this.lastResponse);
            return last == 0 ? null : Stopwatch.GetElapsedTime(last);
        }
    }

    /// <summary>How long a request must wait for the pause to end.</summary>
    public TimeSpan Wait()
    {
        lock (this.gate)
        {
            var wait = this.pausedUntil - DateTimeOffset.UtcNow;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }
    }

    /// <summary>Pauses the host after it throttled a request.</summary>
    /// <returns>The pause, if the host wasn't paused already, else null.</returns>
    public TimeSpan? Throttled(TimeSpan? retryAfter)
    {
        Interlocked.Increment(ref this.responses);
        Interlocked.Exchange(ref this.lastResponse, Stopwatch.GetTimestamp());
        lock (this.gate)
        {
            // The other requests already sent when the host throttled are throttled too: one pause for all of them.
            var now = DateTimeOffset.UtcNow;
            if (this.pausedUntil > now)
            {
                return null;
            }

            var pause = retryAfter is { } asked && asked > TimeSpan.Zero
                ? TimeSpan.FromSeconds(Math.Min(asked.TotalSeconds, 300))
                : DefaultPause;
            this.pausedUntil = now + pause;
            return pause;
        }
    }
}

public sealed class LogListJson
{
    [JsonPropertyName("operators")] public List<OperatorJson> Operators { get; set; } = [];
}

public sealed class OperatorJson
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";

    [JsonPropertyName("logs")] public List<LogJson>? Logs { get; set; }

    [JsonPropertyName("tiled_logs")] public List<TiledLogJson>? TiledLogs { get; set; }
}

public sealed class LogJson
{
    [JsonPropertyName("description")] public string Description { get; set; } = "";

    [JsonPropertyName("log_id")] public string LogId { get; set; } = "";

    [JsonPropertyName("url")] public string Url { get; set; } = "";

    [JsonPropertyName("state")] public Dictionary<string, JsonElement>? State { get; set; }
}

public sealed class TiledLogJson
{
    [JsonPropertyName("description")] public string Description { get; set; } = "";

    [JsonPropertyName("log_id")] public string LogId { get; set; } = "";

    [JsonPropertyName("monitoring_url")] public string MonitoringUrl { get; set; } = "";

    [JsonPropertyName("state")] public Dictionary<string, JsonElement>? State { get; set; }
}

public sealed class SthJson
{
    [JsonPropertyName("tree_size")] public ulong TreeSize { get; set; }
}

[JsonSerializable(typeof(LogListJson))]
[JsonSerializable(typeof(SthJson))]
internal sealed partial class CtJson : JsonSerializerContext;
