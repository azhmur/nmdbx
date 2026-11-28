using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Opening the same database with different durability modes, an explicit flush to disk, and the thresholds
/// of automatic flushes. Port of examples/c++/13-sync-modes.c++ from libmdbx.
/// </summary>
internal static class SyncModes
{
    public static void Run()
    {
        var path = NewPath("13-sync-modes");

        // Full durability: the data is flushed before a commit returns.
        using (var env = EnvOpen(path, new OperateParameters().RobustSynchronous()))
        {
            using (var txn = env.StartWrite())
            {
                var table = txn.OpenMap();
                txn.Insert(table, "key", "v1"u8);
                txn.Commit();
            }

            // An explicit flush to disk.
            env.SyncToDisk(true);
            Console.WriteLine("durable: ok");
        }

        // NOMETASYNC: the metadata is not flushed on every commit.
        using (var env = EnvOpen(path, new OperateParameters().HalfSynchronousWeakLast()))
        {
            using var txn = env.StartRead();
            var table = txn.OpenMap();
            Console.WriteLine($"nometasync: {txn.Get(table, "key").AsString()}");
            txn.Abort();
        }

        // SAFE_NOSYNC: the last commits may be lost on a system failure, but the database stays consistent.
        using (var env = EnvOpen(path, new OperateParameters().LazyWeakTail()))
        {
            env.SetSyncThreshold(64 * 1024);
            env.SetSyncPeriod(TimeSpan.FromSeconds(1.0));

            using var txn = env.StartRead();
            var table = txn.OpenMap();
            Console.WriteLine($"safe_nosync: {txn.Get(table, "key").AsString()}");
            txn.Abort();
        }

        Console.WriteLine("ok: sync modes switched between opens; sync_to_disk works");
    }
}
