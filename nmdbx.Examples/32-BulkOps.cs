using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Bulk operations: reading in batches, estimating the number of records and deleting a range at once.
/// Port of examples/c++/32-bulk-ops.c++ from libmdbx.
/// </summary>
internal static class BulkOps
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("32-bulk-ops"));

        using (var txn = env.StartWrite())
        {
            var table = txn.OpenMap();

            for (var i = 0; i < 1000; ++i)
            {
                txn.Insert(table, $"k{i}", "value"u8);
            }

            txn.Commit();
        }

        int pairs = 0, chunks = 0;
        ulong removed;

        using (var txn = env.StartWrite())
        {
            using var cursor = txn.OpenCursor(txn.OpenMap());

            // Reading in batches of up to 100 pairs, i.e. 200 keys and values.
            var batch = new MDBX_val[200];
            var op = MoveOperation.First;
            var isLast = false;

            while (!isLast)
            {
                pairs += cursor.GetBatch(batch, op, out isLast);
                op = MoveOperation.Next;
                ++chunks;
            }

            Console.WriteLine($"batch reads: {pairs} pairs in {chunks} chunks");

            // An approximate number of records.
            cursor.ToFirst(out _, out _);
            Console.WriteLine($"estimate: ~{cursor.Estimate(MoveOperation.Last)} keys");

            // Deleting everything from the current position to the end.
            cursor.ToKeyExact("k500", out _, out _);
            removed = cursor.EraseBunch(BunchDelete.DeleteAfterIncluding);
            Console.WriteLine($"bunch delete removed {removed} items");

            txn.Commit();
        }

        Check(pairs == 1000 && removed >= 500, "unexpected bulk results");

        Console.WriteLine("ok: get_batch, bunch_delete, estimate work");
    }
}
