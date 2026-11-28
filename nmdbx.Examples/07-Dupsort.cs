using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Multi-values of the same length (DUPSORT | DUPFIXED), the exact search of a key/value pair (GET_BOTH)
/// and the range search over values (GET_BOTH_RANGE). Port of examples/c++/07-dupsort.c++ from libmdbx.
/// </summary>
internal static class Dupsort
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("07-dupsort"));
        var key = "sensor"u8;

        using (var txn = env.StartWrite())
        {
            // All the values of a key must have the same length, here 4 bytes of uint.
            var multi = txn.CreateMap("multi", KeyMode.Usual, ValueMode.MultiSamelength);

            foreach (var value in (uint[])[5, 1, 9, 3, 7])
            {
                txn.Upsert(multi, key, Wrap(value));
            }

            txn.Commit();
        }

        using var rtxn = env.StartRead();
        var rmulti = rtxn.OpenMap("multi", KeyMode.Usual, ValueMode.MultiSamelength);
        using var cursor = rtxn.OpenCursor(rmulti);

        // Reading all the values of a key, which are stored sorted.
        var all = new StringBuilder();

        for (var found = cursor.ToKeyExact(key, out _, out var item);
             found;
             found = cursor.ToCurrentNextMulti(out _, out item))
        {
            all.Append(item.AsUInt32()).Append(' ');
        }

        Console.WriteLine($"values(sensor): {all}");

        // The exact search of a "key + value" pair.
        var exact = cursor.FindMultivalue(key, Wrap(9), out _, out var value9)
            ? value9.AsUInt32().ToString()
            : "<none>";

        Console.WriteLine($"get_both(9) -> {exact}");

        // The first value not less than the given one.
        var range = cursor.LowerBoundMultivalue(key, Wrap(6), out _, out var value6)
            ? value6.AsUInt32().ToString()
            : "<none>";

        Console.WriteLine($"get_both_range(>=6) -> {range}");

        Console.WriteLine("ok: DUPSORT|DUPFIXED, GET_BOTH/GET_BOTH_RANGE");
    }

    /// <summary>The bytes of the value in the native byte order, same as <c>mdbx::slice::wrap()</c>.</summary>
    private static byte[] Wrap(uint value) => BitConverter.GetBytes(value);
}
