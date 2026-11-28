using System.Diagnostics;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Bulk loading of sorted keys by appending with prefaulting, compared with regular insertion.
/// Port of examples/c++/30-append-prefault.c++ from libmdbx.
/// </summary>
internal static class AppendPrefault
{
    private const int Count = 200_000;

    public static void Run()
    {
        var append = Load(append: true);
        var insert = Load(append: false);

        Console.WriteLine($"append load: {append} us");
        Console.WriteLine($"regular insert load: {insert} us");
        Console.WriteLine("ok: APPEND bulk-load with prefault");
    }

    private static long Load(bool append)
    {
        using var env = EnvOpen(NewPath("30-append-prefault"));

        if (append)
        {
            env.SetExtraOption(ExtraRuntimeOption.PrefaultWriteEnable, 1);
        }

        var watch = Stopwatch.StartNew();

        using (var txn = env.StartWrite())
        {
            var table = txn.OpenMap();

            for (var i = 0; i < Count; ++i)
            {
                // Appending requires strictly increasing keys, hence the leading zeros.
                var key = $"k{i:D8}";

                if (append)
                {
                    txn.Append(table, key, "value"u8);
                }
                else
                {
                    txn.Insert(table, key, "value"u8);
                }
            }

            txn.Commit();
        }

        return (long)watch.Elapsed.TotalMicroseconds;
    }
}
