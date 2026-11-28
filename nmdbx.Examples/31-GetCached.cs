using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Cached lookups and their statuses. The statuses BEHIND, UNABLE and RACE arise only in multithreaded and
/// ABA scenarios. Port of examples/c++/31-get-cached.c++ from libmdbx.
/// </summary>
internal static class GetCached
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("31-get-cached"));

        using (var txn = env.StartWrite())
        {
            txn.Insert(txn.OpenMap(), "key", "v1"u8);
            txn.Commit();
        }

        // A cache entry survives transactions.
        MDBX_cache_entry entry = default;

        // The first call reads the database and fills the cache, the second one hits it.
        using (var rtxn = env.StartRead())
        {
            var table = rtxn.OpenMap();
            Print("read1", rtxn, table, ref entry);
            Print("read2", rtxn, table, ref entry);
        }

        // After a commit of a new value, the cache is refreshed.
        using (var txn = env.StartWrite())
        {
            txn.Upsert(txn.OpenMap(), "key", "v2"u8);
            txn.Commit();
        }

        using (var rtxn = env.StartRead())
        {
            Print("after commit v2", rtxn, rtxn.OpenMap(), ref entry);
        }

        // Uncommitted changes of a write transaction.
        using (var wtxn = env.StartWrite())
        {
            var table = wtxn.OpenMap();
            wtxn.Upsert(table, "key", "v3"u8);
            Print("dirty write", wtxn, table, ref entry);
        }

        Console.WriteLine("ok: get-cached statuses observed");
    }

    private static void Print(string label, Txn txn, MapHandle table, ref MDBX_cache_entry entry)
    {
        Check(txn.TryGetCached(table, "key", ref entry, out var value, out var status), "key not found");

        var name = status.ToString().Replace("MDBX_CACHE_", "");
        Console.WriteLine($"{label}: {name} value={value.AsString()}");
    }
}
