using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The profiling counters of the garbage collector, which are filled only by builds of libmdbx with
/// MDBX_ENABLE_PROFGC. Port of examples/c++/33-profiler.c++ from libmdbx.
/// </summary>
internal static class Profiler
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("33-profiler"));

        // A load of insertions and deletions gives work to the garbage collector.
        for (var round = 0; round < 5; ++round)
        {
            using (var txn = env.StartWrite())
            {
                var table = txn.OpenMap();

                for (var i = 0; i < 500; ++i)
                {
                    txn.Insert(table, $"k{round * 1000 + i}", "payload"u8);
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

        using var last = env.StartWrite();
        last.Insert(last.OpenMap(), "last", "v"u8);
        var latency = last.CommitGetLatency();

        var gc = latency.gc_prof;
        Console.WriteLine($"gc_prof: wloops={gc.wloops} coalescences={gc.coalescences} flushes={gc.flushes}" +
                          $" kicks={gc.kicks} max_reader_lag={gc.max_reader_lag}" +
                          $" max_retained_pages={gc.max_retained_pages}");
        Console.WriteLine("ok: PROFGC counters read");
    }
}
