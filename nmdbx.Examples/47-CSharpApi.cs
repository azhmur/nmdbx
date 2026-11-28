using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The C# API: disposable environments, transactions and cursors, typed operations and typed exceptions,
/// same as in the C++ API. Port of examples/c++/47-cpp-api.c++ from libmdbx.
/// </summary>
internal static class CSharpApi
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("47-cpp-api"));

        // Disposing rolls an uncommitted transaction back, also on an exception.
        using (var txn = env.StartWrite())
        {
            var ordinalTable = txn.CreateMap("ordinal", KeyMode.Ordinal, ValueMode.Single);
            var multiTable = txn.CreateMap("multi", KeyMode.Usual, ValueMode.Multi);

            txn.Insert(ordinalTable, 42UL, "answer"u8);
            txn.Upsert(multiTable, "tag", "x"u8);
            txn.Upsert(multiTable, "tag", "y"u8);

            // The class of an exception tells what happened, same as in the C++ API.
            Expect<KeyExistsException>(() => txn.Insert(ordinalTable, 42UL, "again"u8));
            Console.WriteLine("duplicate -> KeyExistsException as expected");

            txn.Commit();
        }

        using var rtxn = env.StartRead();
        var ordinal = rtxn.OpenMap("ordinal", KeyMode.Ordinal, ValueMode.Single);
        var multi = rtxn.OpenMap("multi", KeyMode.Usual, ValueMode.Multi);
        Console.WriteLine($"ordinal[42] = {rtxn.Get(ordinal, 42UL).AsString()}");

        using var cursor = rtxn.OpenCursor(multi);
        var values = new StringBuilder();

        for (var found = cursor.ToKeyExact("tag", out _, out var value);
             found;
             found = cursor.ToCurrentNextMulti(out _, out value))
        {
            values.Append(value.AsString()).Append(' ');
        }

        Console.WriteLine($"multi[tag]: {values}");

        Expect<NotFoundException>(() => _ = rtxn.Get(ordinal, 999UL).Length);
        Console.WriteLine("missing -> NotFoundException as expected");

        rtxn.Abort();
        Console.WriteLine("ok: C# API typed operations work");
    }
}
