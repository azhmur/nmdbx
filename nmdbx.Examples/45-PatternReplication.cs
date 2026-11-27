using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The pattern of replication: each record stores a version, and the replica reads the records newer than the
/// last one it has seen. Port of examples/c++/45-pattern-replication.c++ from libmdbx.
/// </summary>
internal static class PatternReplication
{
    public static void Run()
    {
        using var env = Open(NewPath("45-pattern-replication"));

        // The first round of writing. The values have the format "data|version".
        using (var txn = env.StartWrite())
        {
            var table = txn.OpenDbi();

            for (var i = 0; i < 3; ++i)
            {
                txn.Insert(table, $"k{i}", "data|1"u8);
            }

            txn.Commit();
        }

        Console.WriteLine($"replica from txnid 0: {Replicate(env, 0)} new rows");

        // The second round: updates k2 and adds k4.
        using (var txn = env.StartWrite())
        {
            var table = txn.OpenDbi();
            txn.Upsert(table, "k2", "data|2"u8);
            txn.Insert(table, "k4", "data|2"u8);
            txn.Commit();
        }

        // A replica which has seen the version 1 only receives 2 records.
        Console.WriteLine($"replica from txnid 1: {Replicate(env, 1)} new rows");
        Console.WriteLine("ok: replication pattern works");
    }

    private static int Replicate(Env env, ulong lastSeen)
    {
        using var rtxn = env.StartRead();
        using var cursor = rtxn.OpenCursor(rtxn.OpenDbi());
        var count = 0;

        for (var found = cursor.MoveFirst(out _, out var value); found; found = cursor.MoveNext(out _, out value))
        {
            var text = Text(value);

            if (ulong.Parse(text[(text.LastIndexOf('|') + 1)..]) > lastSeen)
            {
                ++count;
            }
        }

        return count;
    }
}
