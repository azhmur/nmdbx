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
        using var env = Open(NewPath("03-crud"));
        using var txn = env.StartWrite();
        var table = txn.OpenDbi();

        // Inserting a unique key.
        txn.Insert(table, "key", "value1"u8);

        // Inserting the same key again fails with MDBX_KEYEXIST.
        Expect(MDBX_error.MDBX_KEYEXIST, () => txn.Insert(table, "key", "value2"u8));
        Console.WriteLine("insert duplicate -> MDBX_KEYEXIST as expected");

        // TryInsert does not throw.
        var done = txn.TryInsert(table, "key", "value2"u8);
        Console.WriteLine($"try_insert duplicate -> done={(done ? 1 : 0)}");

        // Insert or overwrite.
        txn.Upsert(table, "key", "value2"u8);
        Console.WriteLine($"after upsert: {Text(txn.Get(table, "key"))}");

        // Update only an existing key.
        txn.Update(table, "key", "value3"u8);
        Console.WriteLine($"update existing: {Text(txn.Get(table, "key"))}");

        Expect(MDBX_error.MDBX_NOTFOUND, () => txn.Update(table, "absent", "x"u8));
        Console.WriteLine("update absent -> MDBX_NOTFOUND as expected");

        // Deletion by key.
        var removed = txn.TryDelete(table, "key");
        Console.WriteLine($"erase(key) -> removed={(removed ? "true" : "false")}");

        Expect(MDBX_error.MDBX_NOTFOUND, () => _ = txn.Get(table, "key").Length);
        Console.WriteLine("get(after erase) -> MDBX_NOTFOUND as expected");

        txn.Commit();

        Console.WriteLine("ok: NOOVERWRITE/UPSERT/CURRENT; KEYEXIST/NOTFOUND handled explicitly");
    }
}
