using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The height of the B-tree and types of pages; a value larger than a page occupies overflow pages.
/// Port of examples/c++/18-tree-height.c++ from libmdbx.
/// </summary>
internal static class TreeHeight
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("18-tree-height"));

        using (var txn = env.StartWrite())
        {
            var table = txn.OpenMap();

            for (var i = 0; i < 5000; ++i)
            {
                txn.Insert(table, $"k{i}", "v"u8);
            }

            // A value larger than a page goes to overflow pages.
            txn.Insert(table, "big", Bytes(new string('x', 64 * 1024)));
            txn.Commit();
        }

        var stat = env.GetStat();
        Console.WriteLine($"stat: depth={stat.ms_depth} leaf={stat.ms_leaf_pages} branch={stat.ms_branch_pages}" +
                          $" overflow={stat.ms_overflow_pages} entries={stat.ms_entries}");

        Check(stat.ms_overflow_pages != 0, "expected overflow pages for a large value");
        Check(stat.ms_entries >= 5001, "unexpected entry count");

        Console.WriteLine("ok: tree height and page types observed; overflow value detected");
    }
}
