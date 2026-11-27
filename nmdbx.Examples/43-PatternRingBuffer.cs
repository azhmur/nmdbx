using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The pattern of a ring buffer of the last N values over a fixed set of keys.
/// Port of examples/c++/43-pattern-ring-buffer.c++ from libmdbx.
/// </summary>
internal static class PatternRingBuffer
{
    private const int Slots = 5;

    public static void Run()
    {
        using var env = Open(NewPath("43-pattern-ring-buffer"));

        // Writes 12 elements into the buffer of 5 slots.
        using (var txn = env.StartWrite())
        {
            var ring = txn.OpenDbi("ring", MDBX_db_flags.MDBX_CREATE | MDBX_db_flags.MDBX_INTEGERKEY);

            for (var i = 0; i < 12; ++i)
            {
                txn.Upsert(ring, (ulong)(i % Slots), Bytes($"s{i}"));
            }

            txn.Commit();
        }

        // Traverses the buffer in the order of slots.
        using var rtxn = env.StartRead();
        using var cursor = rtxn.OpenCursor(rtxn.OpenDbi("ring", MDBX_db_flags.MDBX_INTEGERKEY));
        var contents = new StringBuilder();

        for (var found = cursor.MoveFirst(out _, out var value); found; found = cursor.MoveNext(out _, out value))
        {
            contents.Append(Text(value)).Append(' ');
        }

        Console.WriteLine($"buffer contents: {contents}");
        Console.WriteLine("ok: ring-buffer pattern works");
    }
}
