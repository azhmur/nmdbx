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
        using var env = EnvOpen(NewPath("43-pattern-ring-buffer"));

        // Writes 12 elements into the buffer of 5 slots.
        using (var txn = env.StartWrite())
        {
            var ring = txn.CreateMap("ring", KeyMode.Ordinal, ValueMode.Single);

            for (var i = 0; i < 12; ++i)
            {
                txn.Upsert(ring, (ulong)(i % Slots), Bytes($"s{i}"));
            }

            txn.Commit();
        }

        // Traverses the buffer in the order of slots.
        using var rtxn = env.StartRead();
        using var cursor = rtxn.OpenCursor(rtxn.OpenMap("ring", KeyMode.Ordinal, ValueMode.Single));
        var contents = new StringBuilder();

        for (var found = cursor.ToFirst(out _, out var value); found; found = cursor.ToNext(out _, out value))
        {
            contents.Append(value.AsString()).Append(' ');
        }

        Console.WriteLine($"buffer contents: {contents}");
        Console.WriteLine("ok: ring-buffer pattern works");
    }
}
