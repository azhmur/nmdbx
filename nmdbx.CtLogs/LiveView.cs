using System.Diagnostics;
using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace nmdbx.CtLogs;

/// <summary>Displays the progress of a run as a live table, until the run ends.</summary>
public static class LiveView
{
    private const int Rows = 20;

    /// <summary>How recently the host of a log throttled a request, for the log to be listed as throttled.</summary>
    private static readonly TimeSpan ThrottledLately = TimeSpan.FromMinutes(2);

    public static async Task ShowAsync(Downloader downloader, RecentLines messages, Task running)
    {
        var watch = Stopwatch.StartNew();
        var (lastEntries, lastTime, rate) = (downloader.Snapshot().NewEntries, TimeSpan.Zero, 0.0);
        await AnsiConsole.Live(new Text("Starting...")).StartAsync(async context =>
        {
            while (true)
            {
                var done = running.IsCompleted;
                var snapshot = downloader.Snapshot();
                if (watch.Elapsed - lastTime >= TimeSpan.FromSeconds(2) || done)
                {
                    rate = (snapshot.NewEntries - lastEntries) / (watch.Elapsed - lastTime).TotalSeconds;
                    (lastEntries, lastTime) = (snapshot.NewEntries, watch.Elapsed);
                }

                context.UpdateTarget(Render(snapshot, rate, watch.Elapsed, messages.Lines));
                if (done)
                {
                    return;
                }

                await Task.WhenAny(running, Task.Delay(500));
            }
        });
    }

    private static IRenderable Render(Downloader.DownloadSnapshot snapshot, double rate, TimeSpan elapsed, IReadOnlyList<string> messages)
    {
        var ratio = snapshot.PageBytes == 0 ? 0 : snapshot.RawBytes / (double)snapshot.PageBytes;
        var totals = new Markup(
            $"[grey]{elapsed.ToString(@"hh\:mm\:ss")}[/]  [bold]{snapshot.Entries:N0}[/] entries stored, "
            + $"+{snapshot.NewEntries:N0} in this run, [bold]{rate:N0}[/]/s, {snapshot.Commits:N0} commits  "
            + $"{snapshot.RawBytes / 1e6:N0} MB served -> [bold]{snapshot.PageBytes / 1e6:N0}[/] MB of pages (x{ratio:F1})  "
            + $"{snapshot.Certificates:N0} chain certificates  "
            + (snapshot.Throttled == 0 ? "" : $"[yellow]{snapshot.Throttled:N0} throttled[/]"));

        // The logs behind first, then the busiest; the ones whose host throttles in a table of their own.
        var logs = snapshot.Logs.OrderByDescending(log => log.Behind).ThenByDescending(log => log.Entries).ToList();
        var throttled = logs.Where(IsThrottled).ToList();
        var others = logs.Where(log => !IsThrottled(log)).ToList();
        var most = Math.Max(1, logs.Count == 0 ? 1 : logs.Max(log => log.Entries));
        var table = new Table().Border(TableBorder.Rounded)
            .AddColumn("Log").AddColumn(new TableColumn("Behind").RightAligned())
            .AddColumn(new TableColumn("Stored").RightAligned()).AddColumn("");
        foreach (var log in others.Take(Rows))
        {
            table.AddRow(Markup.Escape(log.Name), Behind(log), $"{log.Entries:N0}",
                $"[blue]{new string('█', (int)(20 * log.Entries / most))}[/]");
        }

        if (others.Count > Rows)
        {
            table.Caption($"and {others.Count - Rows} more logs, {others.Skip(Rows).Count(log => log.Behind == 0)} up to date");
        }

        IRenderable tables = table;
        if (throttled.Count > 0)
        {
            var side = new Table().Border(TableBorder.Rounded).Title("[yellow]Throttled[/]")
                .AddColumn("Log").AddColumn(new TableColumn("Behind").RightAligned())
                .AddColumn(new TableColumn("Host 429/503").RightAligned()).AddColumn(new TableColumn("Last").RightAligned());
            foreach (var log in throttled.Take(Rows))
            {
                var (responses, since) = log.Throttling!.Value;
                side.AddRow(Markup.Escape(log.Name), Behind(log), $"{responses:N0}", $"{since.TotalSeconds:N0}s ago");
            }

            if (throttled.Count > Rows)
            {
                side.Caption($"and {throttled.Count - Rows} more logs");
            }

            tables = new Columns(table, side).Collapse();
        }

        var lines = messages.Count == 0 ? "[grey]No messages.[/]" : string.Join('\n', messages.Select(Markup.Escape));
        return new Rows(totals, tables, new Panel(new Markup(lines)).Header("Messages").Expand());
    }

    /// <summary>Whether the host of the log throttled a request lately.</summary>
    private static bool IsThrottled(Downloader.LogStatus log) => log.Throttling?.Since < ThrottledLately;

    private static string Behind(Downloader.LogStatus log) => log.Behind switch
    {
        null => "[grey]?[/]",
        0 => "[green]up to date[/]",
        < 10_000 => $"[yellow]{log.Behind:N0}[/]",
        _ => $"[red]{log.Behind:N0}[/]",
    };
}

/// <summary>A writer which keeps the latest lines, for the live view to display.</summary>
public sealed class RecentLines(int capacity) : TextWriter
{
    private readonly Queue<string> lines = new();

    public override Encoding Encoding => Encoding.UTF8;

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (this.lines)
            {
                return [.. this.lines];
            }
        }
    }

    public override void WriteLine(string? value)
    {
        lock (this.lines)
        {
            this.lines.Enqueue(value?.TrimEnd() ?? "");
            while (this.lines.Count > capacity)
            {
                this.lines.Dequeue();
            }
        }
    }
}
