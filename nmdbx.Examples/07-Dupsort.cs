using System.Buffers.Binary;
using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Multi-values of the same length (DUPSORT | DUPFIXED), the exact search of a key/value pair (GET_BOTH)
/// and the range search over values (GET_BOTH_RANGE). Port of examples/c++/07-dupsort.c++ from libmdbx.
/// </summary>
internal static class Dupsort
{
    private const MDBX_db_flags Flags = MDBX_db_flags.MDBX_DUPSORT | MDBX_db_flags.MDBX_DUPFIXED;

    public static void Run()
    {
        using var env = Open(NewPath("07-dupsort"));
        var key = "sensor"u8;

        using (var txn = env.StartWrite())
        {
            // All the values of a key must have the same length, here 4 bytes of uint.
            var table = txn.OpenDbi("multi", MDBX_db_flags.MDBX_CREATE | Flags);

            foreach (var value in (uint[])[5, 1, 9, 3, 7])
            {
                txn.Upsert(table, key, Pack(value));
            }

            txn.Commit();
        }

        using var rtxn = env.StartRead();
        var multi = rtxn.OpenDbi("multi", Flags);
        using var cursor = rtxn.OpenCursor(multi);

        // Reading all the values of a key, which are stored sorted.
        var all = new StringBuilder();

        for (var found = cursor.ToKeyExact(key, out _, out var item);
             found;
             found = cursor.ToCurrentNextMulti(out _, out item))
        {
            all.Append(Unpack(item)).Append(' ');
        }

        Console.WriteLine($"values(sensor): {all}");

        // The exact search of a "key + value" pair.
        var exact = cursor.FindMultivalue(key, Pack(9), out _, out var value9)
            ? Unpack(value9).ToString()
            : "<none>";

        Console.WriteLine($"get_both(9) -> {exact}");

        // The first value not less than the given one.
        var range = cursor.LowerBoundMultivalue(key, Pack(6), out _, out var value6)
            ? Unpack(value6).ToString()
            : "<none>";

        Console.WriteLine($"get_both_range(>=6) -> {range}");

        Console.WriteLine("ok: DUPSORT|DUPFIXED, GET_BOTH/GET_BOTH_RANGE");
    }

    private static byte[] Pack(uint value)
    {
        var bytes = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static uint Unpack(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt32LittleEndian(bytes);
}
