using DotMake.CommandLine;

namespace nmdbx.CtLogs.Commands;

/// <summary>The root command, whose subcommands are the classes which name it as their parent.</summary>
[CliCommand(
    Name = "ctlogs",
    Description = "Downloads Certificate Transparency logs into an nmdbx database, continuously.",
    ShortFormAutoGenerate = CliNameAutoGenerate.None)]
public sealed class CtLogsCommand
{
    public void Run(CliContext context) => context.ShowHelp();
}

/// <summary>The options of the commands which talk to the logs.</summary>
public abstract class NetworkCommand
{
    // Counts are positive integers.
    protected const string Positive = "^[1-9][0-9]*$";

    [CliOption(Description = "The User-Agent of the requests. Log operators ask monitors to include a contact.", HelpName = "text")]
    public string UserAgent { get; set; } = "claude (claude@anthropic.com)";

    [CliOption(Description = "The requests at once to a site, e.g. all the logs of geomys.org.", HelpName = "requests",
        ValidationPattern = Positive, ValidationMessage = "must be a positive integer")]
    public int PerSite { get; set; } = 2;

    [CliOption(Description = "The entries of a get-entries request of RFC 6962 logs.", HelpName = "entries",
        ValidationPattern = Positive, ValidationMessage = "must be a positive integer")]
    public int Batch { get; set; } = 256;

    /// <summary>A client for the logs, with these options, and the entry source over it.</summary>
    /// <param name="log">Where the client reports retries, the console by default.</param>
    protected (HttpClient Http, CtClient Client, EntrySource Source) Connect(TextWriter? log = null)
    {
        var http = CtClient.CreateHttpClient(this.UserAgent);
        var client = new CtClient(http, log ?? Console.Out, this.PerSite);
        return (http, client, new EntrySource(client, this.Batch));
    }
}
