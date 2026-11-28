using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Page statistics after cycles of insertions and deletions, and the file size with FIFO and LIFO reclaiming
/// of free pages. Port of examples/c++/21-gc-observe.c++ from libmdbx.
/// </summary>
internal static class GcObserve
{
    public static void Run()
    {
        var path = NewPath("21-gc-observe");

        // FIFO (the default): free pages are reused in the order of release.
        using (var env = EnvOpen(path))
        {
            Churn(env);

            var pages = env.GetInfo().mi_pgop_stat;
            Console.WriteLine($"pgop after churn: newly={pages.newly} cow={pages.cow}");
        }

        var fifoSize = RunChurn(path, new OperateParameters());

        // LIFO: the most recently released pages are used first.
        Env.Remove(path);
        var lifoSize = RunChurn(path, new OperateParameters().SetReclaiming(new ReclaimingOptions().SetLifo(true)));

        Console.WriteLine($"fifo size = {fifoSize}, lifo size = {lifoSize}");
        Console.WriteLine("ok: GC pages observed; LIFO reclaim toggled");
    }

    private static ulong RunChurn(string path, OperateParameters parameters)
    {
        using var env = new Env(path, new CreateParameters(), parameters);
        Churn(env);
        return env.GetInfo().mi_dxb_fsize;
    }

    private static void Churn(Env env)
    {
        for (var round = 0; round < 10; ++round)
        {
            using (var txn = env.StartWrite())
            {
                var table = txn.OpenMap();

                for (var i = 0; i < 500; ++i)
                {
                    txn.Upsert(table, $"k{round * 1000 + i}", "payload"u8);
                }

                txn.Commit();
            }

            using (var txn = env.StartWrite())
            {
                var table = txn.OpenMap();

                for (var i = 0; i < 500; ++i)
                {
                    txn.Erase(table, $"k{round * 1000 + i}");
                }

                txn.Commit();
            }
        }
    }
}
