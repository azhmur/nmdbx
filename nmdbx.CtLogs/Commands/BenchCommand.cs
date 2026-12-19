using DotMake.CommandLine;

namespace nmdbx.CtLogs.Commands;

[CliCommand(Name = "bench", Description = "Compares the compression options on the latest entries of logs.",
    Parent = typeof(CtLogsCommand))]
public sealed class BenchCommand : NetworkCommand, ICliRunAsyncWithContext
{
    [CliArgument(Description = "Text of the descriptions or URLs of the logs to sample, at most 4.")]
    public string Log { get; set; } = "Willow2026h2";

    [CliOption(Description = "The latest entries of each log to compress.", HelpName = "entries",
        ValidationPattern = Positive, ValidationMessage = "must be a positive integer")]
    public int Count { get; set; } = 2048;

    public async Task RunAsync(CliContext context)
    {
        var (http, client, source) = this.Connect();
        using var _ = http;
        await Bench.RunAsync(client, source, this.Log, this.Count, context.CancellationToken);
    }
}
