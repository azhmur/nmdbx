using System.Buffers.Binary;
using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The pattern of a composite key (year, month) packed in the big-endian order, with a range query by year.
/// Port of examples/c++/41-pattern-composite-key.c++ from libmdbx.
/// </summary>
internal static class PatternCompositeKey
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("41-pattern-composite-key"));

        using (var txn = env.StartWrite())
        {
            var main = txn.OpenMap();

            (ushort Year, ushort Month)[] dates = [(2025, 11), (2026, 1), (2026, 7), (2026, 12), (2027, 2)];

            foreach (var (year, month) in dates)
            {
                txn.Insert(main, Pack(year, month), "event"u8);
            }

            txn.Commit();
        }

        using var rtxn = env.StartRead();
        var table = rtxn.OpenMap();
        using var cursor = rtxn.OpenCursor(table);
        var events = new StringBuilder();

        for (var found = cursor.ToKeyGreaterOrEqual(Pack(2026, 0), out var key, out _);
             found && Year(key) == 2026;
             found = cursor.ToNext(out key, out _))
        {
            events.Append($"({Year(key)},{BinaryPrimitives.ReadUInt16BigEndian(key[2..])}) ");
        }

        Console.WriteLine($"year=2026: {events}");
        Console.WriteLine("ok: composite-key pattern works");
    }

    private static byte[] Pack(ushort year, ushort month)
    {
        var key = new byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64BigEndian(key, (ulong)year << 48 | (ulong)month << 32);
        return key;
    }

    private static ushort Year(ReadOnlySpan<byte> key) => BinaryPrimitives.ReadUInt16BigEndian(key);
}
