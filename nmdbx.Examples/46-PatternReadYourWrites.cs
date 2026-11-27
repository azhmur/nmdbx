using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Reading its own uncommitted changes within a transaction, which other readers see only after the commit.
/// Port of examples/c++/46-pattern-read-your-writes.c++ from libmdbx.
/// </summary>
internal static class PatternReadYourWrites
{
    public static void Run()
    {
        using var env = Open(NewPath("46-pattern-read-your-writes"));

        // A writing transaction immediately reads its own change.
        using (var txn = env.StartWrite())
        {
            var table = txn.OpenDbi();
            txn.Insert(table, "key", "v1"u8);
            Console.WriteLine($"within txn sees: {Text(txn.Get(table, "key"))}");
            txn.Commit();
        }

        // After the commit the change is visible to a new reader too.
        using (var rtxn = env.StartRead())
        {
            Console.WriteLine($"after commit via fresh txn sees: {Text(rtxn.Get(rtxn.OpenDbi(), "key"))}");
        }

        Console.WriteLine("ok: read-your-writes pattern works");
    }
}
