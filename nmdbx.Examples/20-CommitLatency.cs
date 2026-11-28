using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The latencies of the commit stages, averaged over a series of commits.
/// Port of examples/c++/20-commit-latency.c++ from libmdbx.
/// </summary>
internal static class CommitLatency
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("20-commit-latency"));

        const int commits = 100;
        ulong preparation = 0, gc = 0, audit = 0, write = 0, sync = 0, ending = 0, whole = 0;

        for (var i = 0; i < commits; ++i)
        {
            using var txn = env.StartWrite();
            txn.Insert(txn.OpenMap(), $"k{i}", "v"u8);
            var latency = txn.CommitGetLatency();

            preparation += latency.preparation;
            gc += latency.gc_wallclock;
            audit += latency.audit;
            write += latency.write;
            sync += latency.sync;
            ending += latency.ending;
            whole += latency.whole;
        }

        // The latencies are measured in 1/65536 fractions of a second.
        static ulong Microseconds(ulong sum) => sum * 1_000_000 / 65536 / commits;

        Console.WriteLine($"avg latency (us): preparation={Microseconds(preparation)} gc={Microseconds(gc)}" +
                          $" audit={Microseconds(audit)} write={Microseconds(write)} sync={Microseconds(sync)}" +
                          $" ending={Microseconds(ending)} whole={Microseconds(whole)}");
        Console.WriteLine("ok: commit latency stages collected");
    }
}
