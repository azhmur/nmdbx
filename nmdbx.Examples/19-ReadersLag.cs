using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// A reader holds a snapshot while commits of a writer increase its lag, which is shown by the list of readers.
/// Port of examples/c++/19-readers-lag.c++ from libmdbx.
/// </summary>
internal static class ReadersLag
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("19-readers-lag"));

        // A few commits before the snapshot is taken.
        for (var i = 0; i < 3; ++i)
        {
            Commit(env, i);
        }

        // A long-lived reader in a separate thread, since one thread can't mix reading and writing.
        using var reader = new Worker(self =>
        {
            using var rtxn = env.StartRead();
            _ = rtxn.Get(rtxn.OpenMap(), "k2");
            self.Signal(1);
            self.WaitFor(2);
        });

        reader.WaitFor(1);

        // Commits after the snapshot increase the lag of the reader.
        for (var i = 3; i < 8; ++i)
        {
            Commit(env, i);
        }

        foreach (var info in env.EnumerateReaders())
        {
            Console.WriteLine($"reader slot: pid={info.ProcessId} tid={info.ThreadId}" +
                              $" txnid={info.TransactionId} lag={info.Lag}");
        }

        reader.Signal(2);
        reader.Join();

        Console.WriteLine("ok: reader lag observed");
    }

    private static void Commit(Env env, int i)
    {
        using var txn = env.StartWrite();
        txn.Insert(txn.OpenMap(), $"k{i}", "v"u8);
        txn.Commit();
    }
}
