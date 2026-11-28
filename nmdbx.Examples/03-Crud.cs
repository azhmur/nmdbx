using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// CRUD: insertion without overwriting, upsert, update and deletion; MDBX_KEYEXIST and MDBX_NOTFOUND
/// as expected codes. Port of examples/c++/03-crud.c++ from libmdbx.
/// </summary>
internal static class Crud
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("03-crud"));
        using var txn = env.StartWrite();
        var table = txn.OpenMap();

        // Inserting a unique key.
        txn.Insert(table, "key", "value1"u8);

        // Inserting the same key again fails with MDBX_KEYEXIST.
        Expect<KeyExistsException>(() => txn.Insert(table, "key", "value2"u8));
        Console.WriteLine("insert duplicate -> MDBX_KEYEXIST as expected");

        // TryInsert does not throw.
        var done = txn.TryInsert(table, "key", "value2"u8);
        Console.WriteLine($"try_insert duplicate -> done={(done ? 1 : 0)}");

        // Insert or overwrite.
        txn.Upsert(table, "key", "value2"u8);
        Console.WriteLine($"after upsert: {txn.Get(table, "key").AsString()}");

        // Update only an existing key.
        txn.Update(table, "key", "value3"u8);
        Console.WriteLine($"update existing: {txn.Get(table, "key").AsString()}");

        Expect<NotFoundException>(() => txn.Update(table, "absent", "x"u8));
        Console.WriteLine("update absent -> MDBX_NOTFOUND as expected");

        // Deletion by key.
        var removed = txn.Erase(table, "key");
        Console.WriteLine($"erase(key) -> removed={(removed ? "true" : "false")}");

        Expect<NotFoundException>(() => _ = txn.Get(table, "key").Length);
        Console.WriteLine("get(after erase) -> MDBX_NOTFOUND as expected");

        txn.Commit();

        Console.WriteLine("ok: NOOVERWRITE/UPSERT/CURRENT; KEYEXIST/NOTFOUND handled explicitly");
    }
}
