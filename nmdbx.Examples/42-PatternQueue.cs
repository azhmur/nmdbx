using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The pattern of a task queue: the key is an increasing number, the consumer takes the first record with a
/// cursor and deletes it. Port of examples/c++/42-pattern-queue.c++ from libmdbx.
/// </summary>
internal static class PatternQueue
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("42-pattern-queue"));

        // The producer.
        using (var txn = env.StartWrite())
        {
            var queue = txn.CreateMap("queue", KeyMode.Ordinal, ValueMode.Single);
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
            var queue = txn.OpenMap("queue", KeyMode.Ordinal, ValueMode.Single);
            using var cursor = txn.OpenCursor(queue);

            while (cursor.ToFirst(out var key, out var task))
            {
                dequeued.Append($"{key.AsUInt64()}:{task.AsString()} ");
                cursor.Erase(false);
            }

            txn.Commit();
        }

        Console.WriteLine($"dequeued: {dequeued}");

        using var rtxn = env.StartRead();
        var rqueue = rtxn.OpenMap("queue", KeyMode.Ordinal, ValueMode.Single);
        Check(rtxn.GetMapStat(rqueue).ms_entries == 0, "queue not empty after drain");

        Console.WriteLine("queue empty after drain");
        Console.WriteLine("ok: queue pattern works");
    }
}
