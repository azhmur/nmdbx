using System.Buffers.Binary;
using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The pattern of a task queue: the key is an increasing number, the consumer takes the first record with a
/// cursor and deletes it. Port of examples/c++/42-pattern-queue.c++ from libmdbx.
/// </summary>
internal static class PatternQueue
{
    private const MDBX_db_flags Flags = MDBX_db_flags.MDBX_INTEGERKEY;

    public static void Run()
    {
        using var env = Open(NewPath("42-pattern-queue"));

        // The producer.
        using (var txn = env.StartWrite())
        {
            var queue = txn.OpenDbi("queue", MDBX_db_flags.MDBX_CREATE | Flags);
            ulong sequence = 0;

            foreach (var task in (string[])["a", "b", "c"])
            {
                txn.Insert(queue, ++sequence, Bytes(task));
            }

            txn.Commit();
        }

        // The consumer.
        var dequeued = new StringBuilder();

        using (var txn = env.StartWrite())
        {
            using var cursor = txn.OpenCursor(txn.OpenDbi("queue", Flags));

            while (cursor.MoveFirst(out var key, out var task))
            {
                dequeued.Append($"{BinaryPrimitives.ReadUInt64LittleEndian(key)}:{Text(task)} ");
                cursor.Delete();
            }

            txn.Commit();
        }

        Console.WriteLine($"dequeued: {dequeued}");

        using var rtxn = env.StartRead();
        Check(rtxn.GetStats(rtxn.OpenDbi("queue", Flags)).ms_entries == 0, "queue not empty after drain");

        Console.WriteLine("queue empty after drain");
        Console.WriteLine("ok: queue pattern works");
    }
}
