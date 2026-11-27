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
        using var env = Open(NewPath("32-bulk-ops"));

        using (var txn = env.StartWrite())
        {
            var table = txn.OpenDbi();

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
            using var cursor = txn.OpenCursor(txn.OpenDbi());

            // Reading in batches of up to 100 pairs, i.e. 200 keys and values.
            var batch = new MDBX_val[200];
            var op = MDBX_cursor_op.MDBX_FIRST;
            var isLast = false;

            while (!isLast)
            {
                pairs += cursor.GetBatch(batch, op, out isLast);
                op = MDBX_cursor_op.MDBX_NEXT;
                ++chunks;
            }

            Console.WriteLine($"batch reads: {pairs} pairs in {chunks} chunks");

            // An approximate number of records.
            cursor.MoveFirst(out _, out _);
            Console.WriteLine($"estimate: ~{cursor.Estimate(MDBX_cursor_op.MDBX_LAST)} keys");

            // Deleting everything from the current position to the end.
            cursor.ToKeyExact("k500", out _, out _);
            removed = cursor.EraseBunch(MDBX_bunch_action.MDBX_DELETE_AFTER_INCLUDING);
            Console.WriteLine($"bunch delete removed {removed} items");

            txn.Commit();
        }

        Check(pairs == 1000 && removed >= 500, "unexpected bulk results");

        Console.WriteLine("ok: get_batch, bunch_delete, estimate work");
    }
}
