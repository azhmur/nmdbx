using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Hello, libmdbx: the full cycle open (create), put, get, delete, close; opening only an existing database
/// by passing the zero file mode. Port of examples/c++/01-hello.c++ from libmdbx.
/// </summary>
internal static class Hello
{
    public static void Run()
    {
        var path = NewPath("01-hello");

        // The database is created if it does not exist.
        using (var env = new Env())
        {
            env.Open(path);

            using (var txn = env.StartWrite())
            {
                var table = txn.OpenDbi();
                txn.Insert(table, "key", "hello, libmdbx"u8);
                txn.Commit();
            }

            using (var rtxn = env.StartRead())
            {
                Console.WriteLine($"got: {Text(rtxn.Get(rtxn.OpenDbi(), "key"))}");
            }
        }

        // The zero mode opens an existing database only.
        using (var existing = new Env())
        {
            existing.Open(path, mode: UnixFileMode.None);
            Console.WriteLine("reopen(mode=0) on existing db: ok");

            using var wtxn = existing.StartWrite();
            wtxn.Delete(wtxn.OpenDbi(), "key");
            wtxn.Commit();
        }

        // Opening a missing database must fail with an error.
        using (var missing = new Env())
        {
            try
            {
                missing.Open(path + ".absent", mode: UnixFileMode.None);
                Check(false, "unexpectedly opened a non-existent database");
            }
            catch (MdbxException ex)
            {
                Console.WriteLine($"reopen(mode=0) on missing db: refused ({ex.Message})");
            }
        }

        Console.WriteLine("ok: value = \"hello, libmdbx\"; deleted");
    }
}
