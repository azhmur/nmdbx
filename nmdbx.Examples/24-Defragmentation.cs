using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Defragmentation after overwriting and deleting records, which shrinks the file.
/// Port of examples/c++/24-defrag.c++ from libmdbx.
/// </summary>
internal static class Defragmentation
{
    public static void Run()
    {
        // The upper bound is certainly sufficient, but doesn't depend on the default size.
        using var env = Open(NewPath("24-defrag"),
            configure: env => env.SetGeometry(sizeLower: MiB, sizeNow: MiB, sizeUpper: 64 * MiB));

        // Fills the database with large values.
        using (var txn = env.StartWrite())
        {
            var table = txn.OpenDbi();
            var value = Bytes(new string('a', 4096));

            for (var i = 0; i < 2000; ++i)
            {
                txn.Insert(table, $"k{i}", value);
            }

            txn.Commit();
        }

        // Overwrites a half with small values and deletes the other one.
        using (var txn = env.StartWrite())
        {
            var table = txn.OpenDbi();

            for (var i = 0; i < 1000; ++i)
            {
                txn.Upsert(table, $"k{i}", "small"u8);
            }

            for (var i = 1000; i < 2000; ++i)
            {
                txn.Delete(table, $"k{i}");
            }

            txn.Commit();
        }

        var sizeBefore = env.GetInfo().mi_dxb_fsize;
        Console.WriteLine($"size before = {sizeBefore}");

        // The times are in 1/65536 fractions of a second.
        var result = env.Defrag(timeAtLeastDot16: 65536, timeLimitDot16: 655360);
        Console.WriteLine($"defrag: pages_shrinked={result.pages_shrinked} moved={result.pages_moved}");

        var sizeAfter = env.GetInfo().mi_dxb_fsize;
        Console.WriteLine($"size after  = {sizeAfter}");

        Check(sizeAfter <= sizeBefore, "file did not shrink");

        Console.WriteLine("ok: defrag shrunk the database file");
    }
}
