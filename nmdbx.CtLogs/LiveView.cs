using System.Diagnostics;
using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace nmdbx.CtLogs;

/// <summary>Displays the progress of a run as a live table, until the run ends.</summary>
public static class LiveView
{
    private const int Rows = 20;

    public static async Task ShowAsync(Downloader downloader, RecentLines messages, Task running)
    {
        var watch = Stopwatch.StartNew();
        var (lastEntries, lastTime, rate) = (0L, TimeSpan.Zero, 0.0);
        await AnsiConsole.Live(new Text("Starting...")).StartAsync(async context =>
        {
            while (true)
            {
                var done = running.IsCompleted;
                var snapshot = downloader.Snapshot();
                if (watch.Elapsed - lastTime >= TimeSpan.FromSeconds(2) || done)
                {
                    rate = (snapshot.Entries - lastEntries) / (watch.Elapsed - lastTime).TotalSeconds;
                    (lastEntries, lastTime) = (snapshot.Entries, watch.Elapsed);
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
        var ratio = snapshot.StoredBytes == 0 ? 0 : snapshot.RawBytes / (double)snapshot.StoredBytes;
        var totals = new Markup(
            $"[grey]{elapsed.ToString(@"hh\:mm\:ss")}[/]  [bold]{snapshot.Entries:N0}[/] entries, [bold]{rate:N0}[/]/s, {snapshot.Commits:N0} commits  "
            + $"{snapshot.RawBytes / 1e6:N0} -> [bold]{snapshot.StoredBytes / 1e6:N0}[/] MB (x{ratio:F1})  {snapshot.Certificates:N0} chain certificates  "
            + (snapshot.Throttled == 0 ? "" : $"[yellow]{snapshot.Throttled:N0} throttled[/]"));

        // The logs behind first, then the busiest.
        var logs = snapshot.Logs.OrderByDescending(log => log.Behind).ThenByDescending(log => log.Entries).ToList();
        var most = Math.Max(1, logs.Count == 0 ? 1 : logs.Max(log => log.Entries));
        var table = new Table().Border(TableBorder.Rounded).Expand()
            .AddColumn("Log").AddColumn(new TableColumn("Behind").RightAligned())
            .AddColumn(new TableColumn("Stored").RightAligned()).AddColumn("");
        foreach (var log in logs.Take(Rows))
        {
            var behind = log.Behind switch
            {
                0 => "[green]up to date[/]",
                < 10_000 => $"[yellow]{log.Behind:N0}[/]",
                _ => $"[red]{log.Behind:N0}[/]",
            };
            table.AddRow(Markup.Escape(log.Name), behind, $"{log.Entries:N0}",
                $"[blue]{new string('█', (int)(20 * log.Entries / most))}[/]");
        }

        if (logs.Count > Rows)
        {
            table.Caption($"and {logs.Count - Rows} more logs, {logs.Skip(Rows).Count(log => log.Behind == 0)} up to date");
        }

        var lines = messages.Count == 0 ? "[grey]No messages.[/]" : string.Join('\n', messages.Select(Markup.Escape));
        return new Rows(totals, table, new Panel(new Markup(lines)).Header("Messages").Expand());
    }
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
