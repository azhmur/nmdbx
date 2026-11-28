using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Environment statistics and information: pages by type, the B-tree height, the number of entries, the size
/// and transaction IDs. Port of examples/c++/12-env-stat.c++ from libmdbx.
/// </summary>
internal static class EnvStat
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("12-env-stat"));

        using (var txn = env.StartWrite())
        {
            var table = txn.OpenMap();

            for (var i = 0; i < 100; ++i)
            {
                txn.Insert(table, $"{i}", Bytes($"value-{i}"));
            }

            txn.Commit();
        }

        var stat = env.GetStat();
        Console.WriteLine($"stat: ps={stat.ms_psize} depth={stat.ms_depth} leaf={stat.ms_leaf_pages}" +
                          $" branch={stat.ms_branch_pages} overflow={stat.ms_overflow_pages} entries={stat.ms_entries}");

        var info = env.GetInfo();
        Console.WriteLine($"info: recent_txnid={info.mi_recent_txnid}" +
                          $" latter_reader_txnid={info.mi_latter_reader_txnid} geo.current={info.mi_geo.current}");

        Console.WriteLine("ok: env_stat/env_info read");
    }
}
