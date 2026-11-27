using System.Diagnostics;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Recovery after a crash of a writer in the middle of a transaction, and opening in the recovery mode.
/// Port of examples/c++/27-recovery.c++ from libmdbx, which uses fork(), while here the crashing writer is
/// started as a new process, so the example works on Windows too.
/// </summary>
internal static class Recovery
{
    private const string Name = "27-recovery";

    public static void Run(string[] args)
    {
        if (args is ["child"])
        {
            Crash();
            return;
        }

        var path = NewPath(Name);

        using (var env = Open(path))
        {
            using var txn = env.StartWrite();
            txn.Insert(txn.OpenDbi(), "key", "v1"u8);
            txn.Commit();
            Console.WriteLine("committed: key=v1");
        }

        // The child kills itself, so its exit code is not zero.
        Check(RunChild(Name, "child") != 0, "child did not crash");

        // After reopening, the uncommitted changes are rolled back.
        using (var env = Open(path))
        {
            using var txn = env.StartRead();
            var table = txn.OpenDbi();
            var value = Text(txn.Get(table, "key"));
            var present = txn.TryGet(table, "newkey", out _);

            Console.WriteLine($"crashed writer changes rolled back: key={value}, newkey {(present ? "present" : "absent")}");
            Check(value == "v1" && !present, "uncommitted changes survived");
        }

        // The recovery mode opens the database using a particular meta-page (0..2).
        using (var recovery = new Env())
        {
            recovery.OpenForRecovery(path, targetMeta: 0, writeable: true);
            Console.WriteLine("open_for_recovery: ok");
        }

        // The integrity can be checked by the command line tool.
        Console.WriteLine($"hint: run 'mdbx_chk -w {path}' to verify integrity");
        Console.WriteLine("ok: crash recovery and open_for_recovery");
    }

    private static void Crash()
    {
        var env = Open(PathOf(Name));
        var txn = env.StartWrite();
        var table = txn.OpenDbi();
        txn.Upsert(table, "key", "crash-value"u8);
        txn.Insert(table, "newkey", "x"u8);

        // Simulates a crash, without a commit or an abort.
        Process.GetCurrentProcess().Kill();
    }
}
