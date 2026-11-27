using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Nested transactions: an abort rolls their changes back, including created tables, and a commit joins them
/// into the parent. Port of examples/c++/25-nested-txn.c++ from libmdbx.
/// </summary>
internal static class NestedTxn
{
    public static void Run()
    {
        // MDBX_WRITEMAP is incompatible with nested transactions.
        using var env = Open(NewPath("25-nested-txn"), Env.DefaultOpenFlags & ~MDBX_env_flags.MDBX_WRITEMAP);
        using var txn = env.StartWrite();
        var table = txn.OpenDbi();
        txn.Insert(table, "k1", "v1"u8);

        // A nested transaction with a rollback.
        using (var nested = env.StartWrite(txn))
        {
            nested.Insert(nested.OpenDbi(), "k2", "v2"u8);
        }

        Console.WriteLine($"parent sees k1 after nested abort: {Text(txn.Get(table, "k1"))}");

        Check(!txn.TryGet(table, "k2", out _), "k2 survived nested abort");
        Console.WriteLine("k2 rolled back by nested abort: absent");

        // A table created by a rolled back transaction disappears.
        using (var nested = env.StartWrite(txn))
        {
            var temporary = nested.OpenDbi("tmp-table", MDBX_db_flags.MDBX_CREATE);
            nested.Insert(temporary, "x", "y"u8);
        }

        Expect(MDBX_error.MDBX_NOTFOUND, () => txn.OpenDbi("tmp-table"));
        Console.WriteLine("tmp table dropped with nested abort: absent");

        // The changes of a committed nested transaction go into the parent.
        using (var nested = env.StartWrite(txn))
        {
            nested.Insert(nested.OpenDbi(), "k3", "v3"u8);
            nested.Commit();
        }

        Console.WriteLine($"k3 joined by nested commit: {Text(txn.Get(table, "k3"))}");
        txn.Commit();

        Console.WriteLine("ok: nested transactions join/abort; table fate honored");
    }
}
