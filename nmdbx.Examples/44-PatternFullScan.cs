using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The pattern of a full scan of a table with filtering.
/// Port of examples/c++/44-pattern-full-scan.c++ from libmdbx.
/// </summary>
internal static class PatternFullScan
{
    public static void Run()
    {
        using var env = Open(NewPath("44-pattern-full-scan"));

        using (var txn = env.StartWrite())
        {
            var table = txn.OpenDbi();

            for (var i = 0; i < 1000; ++i)
            {
                txn.Insert(table, $"k{i}", "v"u8);
            }

            txn.Commit();
        }

        using var rtxn = env.StartRead();
        using var cursor = rtxn.OpenCursor(rtxn.OpenDbi());

        // A full scan with a filter of keys of even length.
        int scanned = 0, matched = 0;

        for (var found = cursor.MoveFirst(out var key, out _); found; found = cursor.MoveNext(out key, out _))
        {
            ++scanned;

            if (key.Length % 2 == 0)
            {
                ++matched;
            }
        }

        Console.WriteLine($"scanned {scanned} entries");
        Check(scanned == 1000 && matched > 0, "unexpected scan count");
        Console.WriteLine("ok: full-scan pattern works");
    }
}
