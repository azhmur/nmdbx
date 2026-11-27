using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Data model: the main and named tables, integer keys, an empty key and an empty value.
/// Port of examples/c++/02-data-model.c++ from libmdbx.
/// </summary>
internal static class DataModel
{
    public static void Run()
    {
        using var env = Open(NewPath("02-data-model"));
        using var txn = env.StartWrite();

        // The main table: ordinary keys and values.
        var main = txn.OpenDbi();
        txn.Insert(main, "key", "value"u8);
        Console.WriteLine($"main[key] = {Text(txn.Get(main, "key"))}");

        // A named table: a separate key space inside the same database.
        var named = txn.OpenDbi("named", MDBX_db_flags.MDBX_CREATE);
        txn.Insert(named, "config", "42"u8);
        Console.WriteLine($"named[config] = {Text(txn.Get(named, "config"))}");

        // Integer keys: ulong keys in the native byte order.
        var ordinal = txn.OpenDbi("ordinal", MDBX_db_flags.MDBX_CREATE | MDBX_db_flags.MDBX_INTEGERKEY);
        txn.Insert(ordinal, 1UL, "one"u8);
        txn.Insert(ordinal, 1000UL, "thousand"u8);
        Console.WriteLine($"ordinal[1000] = {Text(txn.Get(ordinal, 1000UL))}");

        // An empty key (zero length) and an empty value.
        txn.Insert(main, "", "empty-key-value"u8);
        txn.Insert(named, "empty", default);
        Console.WriteLine($"empty value length = {txn.Get(named, "empty").Length}");

        txn.Commit();

        Console.WriteLine("ok: integer keys, named table, empty key/value");
    }
}
