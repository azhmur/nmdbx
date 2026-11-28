using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Hello, libmdbx: the full cycle open (create), put, get, delete, close; the constructor without
/// <see cref="CreateParameters"/> opens only an existing database. Port of examples/c++/01-hello.c++ from libmdbx.
/// </summary>
internal static class Hello
{
    public static void Run()
    {
        var path = NewPath("01-hello");

        // The constructor with CreateParameters creates the database if it does not exist.
        using (var env = new Env(path, new CreateParameters(), new OperateParameters()))
        {
            using (var txn = env.StartWrite())
            {
                var table = txn.OpenMap();
                txn.Insert(table, "key", "hello, libmdbx"u8);
                txn.Commit();
            }

            using (var rtxn = env.StartRead())
            {
                var table = rtxn.OpenMap();
                Console.WriteLine($"got: {rtxn.Get(table, "key").AsString()}");
            }

            env.Close();
        }

        // The constructor without CreateParameters opens an existing database only.
        using (var existing = new Env(path, new OperateParameters()))
        {
            Console.WriteLine("reopen(mode=0) on existing db: ok");

            using var wtxn = existing.StartWrite();
            var table = wtxn.OpenMap();
            wtxn.Erase(table, "key");
            wtxn.Commit();
        }

        // Opening a missing database must fail with an error.
        try
        {
            using var missing = new Env(path + ".absent", new OperateParameters());
            Check(false, "unexpectedly opened a non-existent database");
        }
        catch (MdbxException ex)
        {
            Console.WriteLine($"reopen(mode=0) on missing db: refused ({ex.Message})");
        }

        Console.WriteLine("ok: value = \"hello, libmdbx\"; deleted");
    }
}
