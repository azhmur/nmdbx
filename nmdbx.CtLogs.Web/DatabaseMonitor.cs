using System.Text;
using nmdbx.CtLogs.Entities;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Web;

internal sealed record Reading(string Database, DateTimeOffset SampledAt, Snapshot? Stats, string? Error);
internal sealed record Snapshot(int Format, ulong Transaction, ulong Entries, ulong Certificates, ulong Metadata,
    ulong Chains, ulong FileBytes, Dictionary<string, ulong> Storage, LogStats[] Logs);
internal sealed record LogStats(uint Number, string Name, string Operator, string Api, string State, ulong Entries,
    ulong? Behind, ulong NextIndex, ulong TreeSize, ulong RawBytes, ulong StoredBytes, long UpdatedAt);

/// <summary>Shares a read-only mapping until the writer outgrows it.</summary>
public sealed class ReadDatabase(string path) : IDisposable
{
    private readonly ReaderWriterLockSlim gate = new();
    private Env? env;
    private long mappedLength;

    public string Name { get; } = Path.GetFileName(path);

    /// <summary>Finish all transactions and cursors inside the callback, before releasing the read lock.</summary>
    public T Read<T>(Func<Env, T> read)
    {
        Env? current;
        this.gate.EnterReadLock();
        try
        {
            current = this.env;
            // Windows maps a read-only file at its current length, even with a much larger geometry limit.
            if (current is not null && (!OperatingSystem.IsWindows() || new FileInfo(path).Length <= this.mappedLength))
            {
                try
                {
                    return read(current);
                }
                catch (DbUnableExtendException)
                {
                    // The writer can grow the file between the length check and StartRead. Retry once below.
                }
            }
        }
        finally
        {
            this.gate.ExitReadLock();
        }

        // Drain other readers before unmapping. A concurrent request may have replaced this mapping already.
        this.gate.EnterWriteLock();
        try
        {
            if (ReferenceEquals(current, this.env))
            {
                this.env?.Dispose();
                this.env = null;
            }

            if (this.env is null)
            {
                var file = new FileInfo(path);
                if (!file.Exists)
                {
                    throw new FileNotFoundException("Waiting for the database file. Check --db or start ctlogs run.");
                }

                this.mappedLength = file.Length;
                this.env = new Env(path, new OperateParameters { MaxMaps = 16, MaxReaders = 1024 }.ReadOnly().NoStickyThreads());
            }

            return read(this.env);
        }
        finally
        {
            this.gate.ExitWriteLock();
        }
    }

    public void Dispose()
    {
        this.gate.EnterWriteLock();
        try
        {
            this.env?.Dispose();
        }
        finally
        {
            this.gate.ExitWriteLock();
            this.gate.Dispose();
        }
    }
}

/// <summary>No request or timer holds a database snapshot open between samples.</summary>
public sealed class DatabaseMonitor(ReadDatabase database, ILogger<DatabaseMonitor> logger) : BackgroundService
{
    private volatile Reading latest = new(database.Name, DateTimeOffset.UtcNow, null, "Connecting to the database…");

    internal Reading Latest => this.latest;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        do
        {
            try
            {
                var stats = database.Read(env => Read(env, this.latest.Stats));
                this.latest = new Reading(database.Name, DateTimeOffset.UtcNow, stats, null);
            }
            catch (Exception ex)
            {
                var message = ex switch
                {
                    FileNotFoundException or InvalidDataException => ex.Message,
                    MdbxException db => $"Cannot read the database ({db.Error}). Retrying in 2 seconds.",
                    _ => "Cannot read the database. Check the server log for details.",
                };
                if (message != this.latest.Error)
                {
                    logger.LogWarning(ex, "Cannot sample {Database}", database.Name);
                }

                this.latest = new Reading(database.Name, DateTimeOffset.UtcNow, null, message);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal static Snapshot Read(Env env, Snapshot? previous)
    {
        using var txn = env.StartRead();
        if (previous?.Transaction == txn.Id)
        {
            return previous;
        }

        if (!txn.Table<StoreFormat>().TryGet(1u, out var format) || format.Version != Store.FormatVersion)
        {
            throw new InvalidDataException($"Expected ctlogs format {Store.FormatVersion}. " +
                $"Found {format?.Version.ToString() ?? "no format record"}. Check the --db path.");
        }

        var logs = txn.Table<CtLog>().All().Select(log => new LogStats(log.Number, log.Description,
            log.Operator, log.Kind == LogKind.Tiled ? "Tiled" : "RFC 6962", log.State, log.Downloaded,
            log.Started ? log.TreeSize - Math.Min(log.TreeSize, log.NextIndex) : null,
            log.NextIndex, log.TreeSize, log.RawBytes, log.StoredBytes, log.UpdatedAt)).ToArray();

        var pageSize = env.GetStat(txn).ms_psize;
        ulong Bytes(MDBX_stat stat) => (stat.ms_branch_pages + stat.ms_leaf_pages + stat.ms_overflow_pages) * pageSize;
        var storage = new Dictionary<string, ulong> { ["Other"] = Bytes(txn.GetMapStat(txn.OpenMap())) };
        var counts = new Dictionary<string, ulong>();
        txn.EnumerateTables((_, _, in name, _, in stat, _) =>
        {
            var table = Encoding.UTF8.GetString(name.AsSpan());
            counts[table] = stat.ms_entries;
            var category = table switch
            {
                "logged_certificates" or "certificates" => "Certificates",
                "entries" => "Entries",
                "certificate_metadata" => "Metadata",
                LoggedCertificateIds.MapName => "Indexes",
                _ when table.Contains('.') && table != "nmdbx.dictionaries" => "Indexes",
                _ => "Other",
            };
            storage[category] = storage.GetValueOrDefault(category) + Bytes(stat);
            return 0;
        }, 0);

        return new Snapshot(format.Version, txn.Id, counts.GetValueOrDefault("entries"),
            counts.GetValueOrDefault("logged_certificates"), counts.GetValueOrDefault("certificate_metadata"),
            counts.GetValueOrDefault("certificates"), env.GetInfo(txn).mi_geo.current, storage, logs);
    }
}
