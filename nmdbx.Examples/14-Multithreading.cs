using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// A writer and parallel readers; all the clones of a read-only transaction see the same snapshot, regardless
/// of commits of the writer. Port of examples/c++/14-multithreading.c++ from libmdbx.
/// </summary>
internal static class Multithreading
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("14-multithreading"));

        // The initial 10 records.
        using (var txn = env.StartWrite())
        {
            var table = txn.OpenMap();

            for (var i = 0; i < 10; ++i)
            {
                txn.Insert(table, $"{i}", "x"u8);
            }

            txn.Commit();
        }

        // The base snapshot for the clones.
        using var snapshot = env.StartRead();
        snapshot.OpenMap();

        var snapshotCounts = new ulong[2];
        var freshCounts = new ulong[2];
        var cloneLock = new Lock();

        // The writer adds 20 more records in parallel with reading.
        using var writer = new Worker(_ =>
        {
            for (var batch = 0; batch < 2; ++batch)
            {
                using var txn = env.StartWrite();
                var table = txn.OpenMap();

                for (var i = 0; i < 10; ++i)
                {
                    txn.Insert(table, $"{10 + batch * 10 + i}", "w"u8);
                }

                txn.Commit();
                Thread.Yield();
            }
        });

        // Each reader works with its own clone of the base snapshot.
        var readers = Enumerable.Range(0, 2).Select(r => new Worker(_ =>
        {
            Txn clone;

            // A transaction must not be used by several threads at once.
            lock (cloneLock)
            {
                clone = snapshot.Clone();
            }

            using (clone)
            {
                snapshotCounts[r] = clone.GetMapStat(clone.OpenMap()).ms_entries;
            }

            writer.Join();

            // After the writer finishes, a new transaction sees all the data.
            using var fresh = env.StartRead();
            freshCounts[r] = fresh.GetMapStat(fresh.OpenMap()).ms_entries;
        })).ToArray();

        foreach (var reader in readers)
        {
            reader.Join();
        }

        writer.Join();

        Console.WriteLine($"snapshot(reader0) = {snapshotCounts[0]}");
        Console.WriteLine($"snapshot(reader1) = {snapshotCounts[1]}");
        Console.WriteLine($"fresh(reader0) = {freshCounts[0]}");
        Console.WriteLine($"fresh(reader1) = {freshCounts[1]}");

        Check(snapshotCounts is [10, 10] && freshCounts is [30, 30], "unexpected counts");

        Console.WriteLine("ok: readers see stable snapshot while writer commits");
    }
}
