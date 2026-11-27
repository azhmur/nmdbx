using libmdbx;
using libmdbx.Examples;

// Hide debug messages of the native library.
Native.mdbx_setup_debug(MDBX_log_level.MDBX_LOG_WARN, MDBX_debug_flags.MDBX_DBG_DONTCHANGE, Native.MDBX_LOGGER_DONTCHANGE);

// The arguments after the name of an example are used to start child processes.
var rest = args.Skip(1).ToArray();

var examples = new (string Name, Action Run)[]
{
    ("01-hello", Hello.Run),
    ("02-data-model", DataModel.Run),
    ("03-crud", Crud.Run),
    ("04-transactions", Transactions.Run),
    ("05-cursors", Cursors.Run),
    ("06-dupsort-delete", DupsortDelete.Run),
    ("07-dupsort", Dupsort.Run),
    ("08-inverted-index", InvertedIndex.Run),
    ("09-secondary-index", SecondaryIndex.Run),
    ("10-composite-key", CompositeKey.Run),
    ("11-geometry-options", GeometryOptions.Run),
    ("12-env-stat", EnvStat.Run),
    ("13-sync-modes", SyncModes.Run),
    ("14-multithreading", Multithreading.Run),
    ("15-fork-resurrect", ForkResurrect.Run),
    ("16-parking", Parking.Run),
    ("17-error-handling", ErrorHandling.Run),
    ("18-tree-height", TreeHeight.Run),
    ("19-readers-lag", ReadersLag.Run),
    ("20-commit-latency", CommitLatency.Run),
    ("21-gc-observe", GcObserve.Run),
    ("22-gc-limits", GcLimits.Run),
    ("23-map-full", MapFull.Run),
    ("24-defrag", Defragmentation.Run),
    ("25-nested-txn", NestedTxn.Run),
    ("26-two-processes", () => TwoProcesses.Run(rest)),
    ("27-recovery", () => Recovery.Run(rest)),
    ("28-waf-batching", WafBatching.Run),
    ("29-scenario-configs", ScenarioConfigs.Run),
    ("30-append-prefault", AppendPrefault.Run),
    ("31-get-cached", GetCached.Run),
    ("32-bulk-ops", BulkOps.Run),
    ("33-profiler", Profiler.Run),
    ("34-rules-counter", RulesCounter.Run),
    ("35-platform-notes", PlatformNotes.Run),
    ("36-hsr", Hsr.Run),
    ("37-diagnostics", Diagnostics.Run),
    ("39-pattern-sequence-id", PatternSequenceId.Run),
    ("40-pattern-secondary-index", PatternSecondaryIndex.Run),
    ("41-pattern-composite-key", PatternCompositeKey.Run),
    ("42-pattern-queue", PatternQueue.Run),
    ("43-pattern-ring-buffer", PatternRingBuffer.Run),
    ("44-pattern-full-scan", PatternFullScan.Run),
    ("45-pattern-replication", PatternReplication.Run),
    ("46-pattern-read-your-writes", PatternReadYourWrites.Run),
    ("47-cpp-api", CSharpApi.Run),
};

var selected = args is ["all"] ? examples : examples.Where(e => e.Name == args.FirstOrDefault()).ToArray();

if (selected.Length == 0)
{
    Console.Error.WriteLine("Usage: dotnet run --project nmdbx.Examples -- <example>|all");
    Console.Error.WriteLine("Examples: " + string.Join(", ", examples.Select(e => e.Name)));
    return 1;
}

var failed = new List<string>();

foreach (var (name, run) in selected)
{
    if (selected.Length > 1)
    {
        Console.WriteLine($"== {name}");
    }

    try
    {
        run();
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("error: " + ex.Message);
        failed.Add(name);
    }
}

if (selected.Length > 1)
{
    Console.WriteLine(failed.Count == 0 ? $"All {selected.Length} examples passed." : "Failed: " + string.Join(", ", failed));
}

return failed.Count == 0 ? 0 : 1;
