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
        // Nested transactions are enabled by an environment option, which disables MDBX_WRITEMAP.
        using var env = EnvOpen(NewPath("25-nested-txn"), new OperateParameters().NestedTransactions());
        using var txn = env.StartWrite();
        var table = txn.OpenMap();
        txn.Insert(table, "k1", "v1"u8);

        // A nested transaction with a rollback.
        using (var nested = txn.StartNested())
        {
            var ntable = nested.OpenMap();
            nested.Insert(ntable, "k2", "v2"u8);

            // The rollback of the nested transaction.
            nested.Abort();
        }

        Console.WriteLine($"parent sees k1 after nested abort: {txn.Get(table, "k1").AsString()}");

        Expect<NotFoundException>(() => _ = txn.Get(table, "k2").Length);
        Console.WriteLine("k2 rolled back by nested abort: absent");

        // A table created by a rolled back transaction disappears.
        using (var nested = txn.StartNested())
        {
            var tmp = nested.CreateMap("tmp-table", KeyMode.Usual, ValueMode.Single);
            nested.Insert(tmp, "x", "y"u8);
            nested.Abort();
        }

        Expect<NotFoundException>(() => txn.OpenMap("tmp-table"));
        Console.WriteLine("tmp table dropped with nested abort: absent");

        // The changes of a committed nested transaction go into the parent.
        using (var nested = txn.StartNested())
        {
            var ntable = nested.OpenMap();
            nested.Insert(ntable, "k3", "v3"u8);
            nested.Commit();
        }

        Console.WriteLine($"k3 joined by nested commit: {txn.Get(table, "k3").AsString()}");
        txn.Commit();

        Console.WriteLine("ok: nested transactions join/abort; table fate honored");
    }
}
