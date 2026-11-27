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
        using (var env = Open(path))
        {
            using (var txn = env.StartWrite())
            {
                txn.Insert(txn.OpenDbi(), "key", "v1"u8);
                txn.Commit();
            }

            // An explicit flush to disk.
            env.Sync();
            Console.WriteLine("durable: ok");
        }

        // NOMETASYNC: the metadata is not flushed on every commit.
        using (var env = Open(path, HalfSynchronous))
        {
            using var txn = env.StartRead();
            Console.WriteLine($"nometasync: {Text(txn.Get(txn.OpenDbi(), "key"))}");
        }

        // SAFE_NOSYNC: the last commits may be lost on a system failure, but the database stays consistent.
        using (var env = Open(path, Lazy))
        {
            env.SetOption(MDBX_option.MDBX_opt_sync_bytes, 64 * 1024);
            // One second, in 1/65536 fractions.
            env.SetOption(MDBX_option.MDBX_opt_sync_period, 65536);

            using var txn = env.StartRead();
            Console.WriteLine($"safe_nosync: {Text(txn.Get(txn.OpenDbi(), "key"))}");
        }

        Console.WriteLine("ok: sync modes switched between opens; sync_to_disk works");
    }
}
