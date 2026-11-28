using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Transactions: commit and abort; a read-only observer in a separate thread sees a stable snapshot (MVCC).
/// A writing and a reading transaction of one thread can't overlap, so the observer needs its own thread.
/// Port of examples/c++/04-transactions.c++ from libmdbx.
/// </summary>
internal static class Transactions
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("04-transactions"));

        // A base record committed by the first transaction.
        using (var txn = env.StartWrite())
        {
            txn.Insert(txn.OpenMap(), "key", "v1"u8);
            txn.Commit();
        }

        // A read-only observer in a separate thread: a fixed snapshot of the database.
        using var observer = new Worker(self => Observe(env, self));
        observer.WaitFor(1);

        // A writing transaction overwrites the key, but rolls the change back.
        using (var wtxn = env.StartWrite())
        {
            wtxn.Upsert(wtxn.OpenMap(), "key", "v2"u8);

            // The observer checks the snapshot during the uncommitted write.
            observer.Signal(2);
            observer.WaitFor(3);

            wtxn.Abort();
        }

        // The observer checks the snapshot after the abort.
        observer.Signal(4);
        observer.WaitFor(5);

        // A new writing transaction commits v3.
        using (var wtxn = env.StartWrite())
        {
            wtxn.Upsert(wtxn.OpenMap(), "key", "v3"u8);
            wtxn.Commit();
        }

        // The observer checks the snapshot after the commit of v3.
        observer.Signal(6);
        observer.Join();

        Console.WriteLine("ok: abort rolled back; MVCC snapshot stable");
    }

    private static void Observe(Env env, Worker worker)
    {
        using (var rtxn = env.StartRead())
        {
            var table = rtxn.OpenMap();
            Console.WriteLine($"observer sees: {rtxn.Get(table, "key").AsString()}");
            worker.Signal(1);
            worker.WaitFor(2);

            Console.WriteLine($"during uncommitted write, observer still sees: {rtxn.Get(table, "key").AsString()}");
            worker.Signal(3);
            worker.WaitFor(4);

            Console.WriteLine($"after abort, observer still sees: {rtxn.Get(table, "key").AsString()}");
            worker.Signal(5);
            worker.WaitFor(6);

            Console.WriteLine($"after committed v3, old observer still sees: {rtxn.Get(table, "key").AsString()}");
        }

        // A new reader after the commit sees the actual state.
        using var fresh = env.StartRead();
        Console.WriteLine($"fresh reader sees: {fresh.Get(fresh.OpenMap(), "key").AsString()}");
    }
}
