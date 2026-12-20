using DotMake.CommandLine;
using nmdbx.CtLogs.Entities;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Commands;

[CliCommand(Name = "status", Description = "Shows the logs which are stored, how far, and the size of the database.",
    Parent = typeof(CtLogsCommand))]
public sealed class StatusCommand
{
    [CliOption(Description = "The database file.", HelpName = "path")]
    public string Db { get; set; } = "ctlogs.mdbx";

    public void Run()
    {
        var database = this.Db;

        using var store = Store.OpenForReading(database);
        using var txn = store.Env.StartRead();
        var logs = txn.Table<CtLog>();
        var entries = txn.Table<CtEntry>();
        var certificates = txn.Table<ChainCertificate>();
        var logged = txn.Table<LoggedCertificate>();
        var metadata = txn.Table<CertificateMetadata>();
        using var loggedIds = new LoggedCertificateIds(txn);

        Console.WriteLine($"{"#",3} {"Log",-34} {"API",-8} {"State",-9} {"Next",15} {"Entries",12} {"Behind",11} {"Served MB",10} {"Stored MB",10} {"Ratio",6}  Updated");
        ulong raw = 0, stored = 0;
        foreach (var log in logs.All())
        {
            raw += log.RawBytes;
            stored += log.StoredBytes;
            var updated = log.UpdatedAt == 0 ? "never" : DateTimeOffset.FromUnixTimeMilliseconds(log.UpdatedAt).ToLocalTime().ToString("g");
            Console.WriteLine($"{log.Number,3} {Cut(log.Description, 34),-34} {log.Kind,-8} {log.State,-9} {log.NextIndex,15:N0} {log.Downloaded,12:N0} "
                + $"{(log.Started ? log.TreeSize - Math.Min(log.TreeSize, log.NextIndex) : 0),11:N0} {log.RawBytes / 1e6,10:N1} "
                + $"{log.StoredBytes / 1e6,10:N1} {(log.StoredBytes == 0 ? 0 : log.RawBytes / (double)log.StoredBytes),6:F1}  {updated}");
        }

        var pageSize = (double)store.Env.GetStat(txn).ms_psize;
        double MapBytes(MapHandle map)
        {
            var stat = txn.GetMapStat(map);
            return (stat.ms_branch_pages + stat.ms_leaf_pages + stat.ms_overflow_pages) * pageSize;
        }

        var entryBytes = entries.Exists ? MapBytes(entries.Map) : 0;
        var certificateBytes = certificates.Exists ? MapBytes(certificates.Map) : 0;
        var loggedBytes = (logged.Exists ? MapBytes(logged.Map) : 0) + (loggedIds.Exists ? MapBytes(loggedIds.Map) : 0);
        var metadataBytes = metadata.Exists ? MapBytes(metadata.Map) : 0;
        var count = entries.Count;
        Console.WriteLine();
        Console.WriteLine($"Entries: {count:N0}, {raw / 1e6:N1} MB as served, {stored / 1e6:N1} MB of compressed data "
            + $"(x{(stored == 0 ? 0 : raw / (double)stored):F1}).");
        Console.WriteLine($"Pages: {entryBytes / 1e6:N1} MB of entries ({(count == 0 ? 0 : entryBytes / count):F0} B/entry), "
            + $"{loggedBytes / 1e6:N1} MB of {logged.Count:N0} logged certificates "
            + $"({(logged.Count == 0 ? 0 : count / (double)logged.Count):F2} entries each), "
            + $"{metadataBytes / 1e6:N1} MB of metadata of {metadata.Count:N0} of them, "
            + $"{certificateBytes / 1e6:N1} MB of {certificates.Count:N0} chain certificates.");
        Console.WriteLine($"File: {store.Env.GetInfo(txn).mi_geo.current / 1e6:N1} MB, of which {Store.PageBytes(store.Env, txn) / 1e6:N1} MB "
            + "of pages of all the tables and indexes.");
    }

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";
}
