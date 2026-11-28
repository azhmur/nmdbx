using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The number of written pages per operation (the write amplification) for different sizes of write batches.
/// Port of examples/c++/28-waf-batching.c++ from libmdbx.
/// </summary>
internal static class WafBatching
{
    public static void Run()
    {
        foreach (var batchSize in (int[])[1, 10, 100])
        {
            Measure(batchSize);
        }

        Console.WriteLine("ok: WAF measured per batch size");
    }

    private static void Measure(int batchSize)
    {
        using var env = EnvOpen(NewPath("28-waf-batching"));

        const int total = 1000;
        var initial = env.GetInfo().mi_pgop_stat;

        for (var offset = 0; offset < total; offset += batchSize)
        {
            using var txn = env.StartWrite();
            var table = txn.OpenMap();

            for (var i = offset; i < offset + batchSize && i < total; ++i)
            {
                txn.Insert(table, $"k{i}", "value"u8);
            }

            txn.Commit();
        }

        var final = env.GetInfo().mi_pgop_stat;
        var pages = final.newly - initial.newly + (final.cow - initial.cow);

        Console.WriteLine($"batch={batchSize}: pages={pages} ops={total} pages/op={(double)pages / total}");
    }
}
