using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Diagnostics: the information about a transaction, the list of readers and the latency of a commit.
/// Port of examples/c++/37-diagnostics.c++ from libmdbx.
/// </summary>
internal static class Diagnostics
{
    public static void Run()
    {
        var path = NewPath("37-diagnostics");
        using var env = EnvOpen(path);

        using (var txn = env.StartWrite())
        {
            var table = txn.OpenMap();

            for (var i = 0; i < 100; ++i)
            {
                txn.Insert(table, $"k{i}", "v"u8);
            }

            var info = txn.GetInfo(scanReadersTable: true);
            Console.WriteLine($"txn_info: id={info.txn_id} lag={info.txn_reader_lag} used={info.txn_space_used}" +
                              $" dirty={info.txn_space_dirty}");
            txn.Commit();
        }

        foreach (var reader in env.EnumerateReaders())
        {
            Console.WriteLine($"reader slot={reader.Slot} pid={reader.ProcessId} tid={reader.ThreadId}" +
                              $" txnid={reader.TransactionId} lag={reader.Lag}");
        }

        using (var txn = env.StartWrite())
        {
            txn.Insert(txn.OpenMap(), "last", "v"u8);
            var latency = txn.CommitGetLatency();

            // Measured in 1/65536 fractions of a second.
            Console.WriteLine($"commit latency: whole={latency.whole * 1_000_000UL / 65536} us");
        }

        // The integrity can be checked by the command line tool.
        Console.WriteLine($"hint: run 'mdbx_chk -w -vvv {path}' to verify integrity");
        Console.WriteLine("ok: diagnostics dumpers work");
    }
}
