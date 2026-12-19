using DotMake.CommandLine;
using nmdbx.Orm;
using Spectre.Console;

namespace nmdbx.CtLogs.Commands;

[CliCommand(Name = "run", Description = "Follows the logs, and stores their new entries as they're logged.",
    Parent = typeof(CtLogsCommand))]
public sealed class RunCommand : NetworkCommand, ICliRunAsyncWithContextAndReturn
{
    [CliOption(Description = "The database file.", HelpName = "path")]
    public string Db { get; set; } = "ctlogs.mdbx";

    [CliOption(Description = "Follows only the logs whose description or URL contains the text; repeatable.",
        HelpName = "filter", Required = false)]
    public string[] Log { get; set; } = [];

    [CliOption(Description = "The latest entries to download of a log followed for the first time.", HelpName = "entries")]
    public ulong Backlog { get; set; } = 1024;

    [CliOption(Description = "Downloads new logs from their first entry: billions of entries, terabytes.")]
    public bool FromStart { get; set; }

    [CliOption(Description = "The batches or tiles of a log fetched at once.", HelpName = "n",
        ValidationPattern = Positive, ValidationMessage = "must be a positive integer")]
    public int Window { get; set; } = 4;

    [CliOption(Description = "How often to check a log which is up to date, in seconds.", HelpName = "seconds",
        ValidationPattern = Positive, ValidationMessage = "must be a positive integer")]
    public int Poll { get; set; } = 30;

    [CliOption(Description = "The entries a log buffers before it commits them in a transaction.", HelpName = "entries",
        ValidationPattern = Positive, ValidationMessage = "must be a positive integer")]
    public int CommitEntries { get; set; } = 4096;

    [CliOption(Description = "How long a log buffers entries at most before it commits them, in seconds.",
        HelpName = "seconds", ValidationPattern = Positive, ValidationMessage = "must be a positive integer")]
    public int CommitInterval { get; set; } = 10;

    [CliOption(Description = "Leaves syncing the commits to the disk to the operating system: faster, and a crash of the "
        + "system, not of the process, can lose the latest commits.")]
    public bool NoSync { get; set; }

    [CliOption(Name = "for", Description = "Stops after the time, as Ctrl+C does, e.g. for a scheduled run, in seconds.",
        HelpName = "seconds", Required = false, ValidationPattern = Positive, ValidationMessage = "must be a positive integer")]
    public int? Duration { get; set; }

    [CliOption(Description = "Writes the progress as lines, rather than a live table; the default when the output is redirected.")]
    public bool Plain { get; set; }

    /// <summary>
    /// Whether the User-Agent has a contact, as the Skylight servers of Sunlight logs tell: an email address, a URL or a
    /// GitHub link, which isn't a placeholder of example.com.
    /// </summary>
    private static bool HasContact(string userAgent)
        => !userAgent.Contains("example.com", StringComparison.OrdinalIgnoreCase)
            && (userAgent.Contains('@') || userAgent.Contains("https://", StringComparison.OrdinalIgnoreCase)
                || userAgent.Contains("github.com/", StringComparison.OrdinalIgnoreCase));

    public async Task<int> RunAsync(CliContext context)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
        if (this.Duration is { } seconds)
        {
            stop.CancelAfter(TimeSpan.FromSeconds(seconds));
        }

        // A live table, whose messages go below it: other writes to the console would break it.
        var live = !this.Plain && !Console.IsOutputRedirected && AnsiConsole.Profile.Capabilities.Interactive;
        var messages = new RecentLines(8);
        TextWriter output = live ? messages : Console.Out;
        var (http, client, source) = this.Connect(output);
        using var _ = http;
        using var store = Store.OpenForWriting(this.Db, sync: !this.NoSync);
        var codec = new EntryCodec(1);
        using (var txn = store.Env.StartRead())
        {
            // The latest dictionary: the entries are compressed with it.
            if (txn.Table<CompressionDictionary>().All().LastOrDefault() is { } dictionary)
            {
                codec.Dictionary = new ActiveDictionary(dictionary.Id, new LZ4.Managed.LZ4Dictionary(dictionary.Content));
            }
        }

        var options = new DownloadOptions(this.Log, this.Backlog, this.FromStart, this.Window,
            TimeSpan.FromSeconds(this.Poll), TimeSpan.FromHours(6), this.CommitEntries, TimeSpan.FromSeconds(this.CommitInterval));

        Console.WriteLine($"Downloading into {Path.GetFullPath(this.Db)}. Press Ctrl+C to stop.");
        if (!HasContact(this.UserAgent))
        {
            Console.WriteLine("The User-Agent has no contact, so some logs throttle its requests, e.g. the ones of Sunlight "
                + "share 75 requests/s among all such clients. Add an email address or a URL, e.g. "
                + "--user-agent \"ctlogs (you@your-domain.org)\".");
        }
        using var registration = stop.Token.Register(() => output.WriteLine("Stopping: committing what's downloaded..."));

        // Each log commits what it buffered when it stops. A failure of the database, e.g. a full disk, stops them all.
        var downloader = new Downloader(store, client, source, codec, options, output);
        var running = downloader.RunAsync(stop.Token, report: !live);
        if (live)
        {
            await LiveView.ShowAsync(downloader, messages, running);
        }

        try
        {
            await running;
        }
        catch (MdbxException ex)
        {
            Console.Error.WriteLine($"The database failed: {ex}");
            return 2;
        }

        Console.WriteLine("Stopped.");
        return 0;
    }
}
