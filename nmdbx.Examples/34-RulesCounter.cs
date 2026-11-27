using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Counterexamples: a forgotten reader leads to MDBX_MAP_FULL, and using a transaction from another thread
/// fails. Port of examples/c++/34-rules-counter.c++ from libmdbx.
/// </summary>
internal static class RulesCounter
{
    public static void Run()
    {
        // A small geometry, to hit MDBX_MAP_FULL soon.
        const nint size = 256 * KiB;
        using var env = Open(NewPath("34-rules-counter"),
            configure: env => env.SetGeometry(sizeLower: size, sizeNow: size, sizeUpper: size));

        // A small fill, so the reader has something to hold.
        using (var txn = env.StartWrite())
        {
            txn.Insert(txn.OpenDbi(), "k0", "seed"u8);
            txn.Commit();
        }

        // A "forgotten" reader holds its snapshot.
        using (var holder = new Worker(self =>
               {
                   using var rtxn = env.StartRead();
                   _ = rtxn.Get(rtxn.OpenDbi(), "k0");
                   self.Signal(1);
                   self.WaitFor(2);
               }))
        {
            holder.WaitFor(1);

            // The writer fills the database until it overflows.
            try
            {
                using var txn = env.StartWrite();
                var table = txn.OpenDbi();
                var value = Bytes(new string('x', 1024));

                for (var written = 0; ; ++written)
                {
                    txn.Insert(table, $"w{written}", value);
                }
            }
            catch (MdbxException ex) when (ex.Error == MDBX_error.MDBX_MAP_FULL)
            {
                // The diagnosis: the readers and their lag.
                foreach (var reader in env.EnumerateReaders())
                {
                    Console.WriteLine($"MAP_FULL while reader holds snapshot; reader lag={reader.Lag}");
                }
            }

            // Releases the reader, so the writer can work again.
            holder.Signal(2);
            holder.Join();
        }

        using (var txn = env.StartWrite())
        {
            txn.Insert(txn.OpenDbi(), "after-release", "ok"u8);
            txn.Commit();
        }

        Console.WriteLine("after reader released, write succeeded");

        // Using a transaction from another thread.
        using (var rtxn = env.StartRead())
        {
            var table = rtxn.OpenDbi();

            using var foreign = new Worker(_ =>
            {
                var rejection = Expect(MDBX_error.MDBX_THREAD_MISMATCH,
                    () => rtxn.Get(table, "after-release"));

                Console.WriteLine($"thread misuse rejected: {rejection.Message}");
            });

            foreign.Join();
            Console.WriteLine("thread mismatch: MDBX_THREAD_MISMATCH as expected");
        }

        Console.WriteLine("ok: counterexamples reproduced and diagnosed");
    }
}
