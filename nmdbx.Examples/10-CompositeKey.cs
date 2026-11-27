using System.Buffers.Binary;
using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Packing two unsigned fields into a big-endian composite key, so the lexicographic order of keys matches
/// the numeric one, and a range query by the first field. Port of examples/c++/10-composite-key.c++ from libmdbx.
/// </summary>
internal static class CompositeKey
{
    public static void Run()
    {
        using var env = Open(NewPath("10-composite-key"));

        using (var txn = env.StartWrite())
        {
            var main = txn.OpenDbi();

            (uint X, uint Y)[] pairs = [(0, 1), (0, 2), (1, 0), (1, 1), (7, 3), (7, 42), (7, 7), (9, 0)];

            foreach (var (x, y) in pairs)
            {
                txn.Insert(main, Pack(x, y), "v"u8);
            }

            txn.Commit();
        }

        using var rtxn = env.StartRead();
        var table = rtxn.OpenDbi();
        using var cursor = rtxn.OpenCursor(table);

        // Full traversal: the keys are sorted by the value of the composite key.
        var all = new StringBuilder();

        for (var found = cursor.MoveFirst(out var key, out _); found; found = cursor.MoveNext(out key, out _))
        {
            all.Append(KeyToString(key)).Append(' ');
        }

        Console.WriteLine($"entries: {all}");

        // The range x=7: from (7,0), while the first field is 7.
        var range = new StringBuilder();

        for (var found = cursor.ToKeyGreaterOrEqual(Pack(7, 0), out var key, out _);
             found && FirstField(key) == 7;
             found = cursor.MoveNext(out key, out _))
        {
            range.Append(KeyToString(key)).Append(' ');
        }

        Console.WriteLine($"range x=7: {range}");
        Console.WriteLine("ok: composite key packed and range-scanned");
    }

    private static byte[] Pack(uint x, uint y)
    {
        var key = new byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64BigEndian(key, (ulong)x << 32 | y);
        return key;
    }

    private static uint FirstField(ReadOnlySpan<byte> key) => BinaryPrimitives.ReadUInt32BigEndian(key);

    private static string KeyToString(ReadOnlySpan<byte> key)
        => $"({FirstField(key)},{BinaryPrimitives.ReadUInt32BigEndian(key[4..])})";
}
