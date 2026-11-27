using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The C# API: disposable environments, transactions and cursors, typed operations and error codes of
/// exceptions. Port of examples/c++/47-cpp-api.c++ from libmdbx.
/// </summary>
internal static class CSharpApi
{
    public static void Run()
    {
        using var env = Open(NewPath("47-cpp-api"));

        // Disposing rolls an uncommitted transaction back, also on an exception.
        using (var txn = env.StartWrite())
        {
            var ordinalTable = txn.OpenDbi("ordinal", MDBX_db_flags.MDBX_CREATE | MDBX_db_flags.MDBX_INTEGERKEY);
            var multiTable = txn.OpenDbi("multi", MDBX_db_flags.MDBX_CREATE | MDBX_db_flags.MDBX_DUPSORT);

            txn.Insert(ordinalTable, 42UL, "answer"u8);
            txn.Upsert(multiTable, "tag", "x"u8);
            txn.Upsert(multiTable, "tag", "y"u8);

            // The error code of an exception tells what happened.
            Expect(MDBX_error.MDBX_KEYEXIST, () => txn.Insert(ordinalTable, 42UL, "again"u8));
            Console.WriteLine("duplicate -> MDBX_KEYEXIST as expected");

            txn.Commit();
        }

        using var rtxn = env.StartRead();
        var ordinal = rtxn.OpenDbi("ordinal", MDBX_db_flags.MDBX_INTEGERKEY);
        var multi = rtxn.OpenDbi("multi", MDBX_db_flags.MDBX_DUPSORT);
        Console.WriteLine($"ordinal[42] = {Text(rtxn.Get(ordinal, 42UL))}");

        using var cursor = rtxn.OpenCursor(multi);
        var values = new StringBuilder();

        for (var found = cursor.ToKeyExact("tag", out _, out var value);
             found;
             found = cursor.ToCurrentNextMulti(out _, out value))
        {
            values.Append(Text(value)).Append(' ');
        }

        Console.WriteLine($"multi[tag]: {values}");

        Expect(MDBX_error.MDBX_NOTFOUND, () => _ = rtxn.Get(ordinal, 999UL).Length);
        Console.WriteLine("missing -> MDBX_NOTFOUND as expected");

        Console.WriteLine("ok: C# API typed operations work");
    }
}
