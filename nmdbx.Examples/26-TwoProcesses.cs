using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The access of two processes to one database: the parent writes, the child reads, and then the slots of dead
/// readers are checked. Port of examples/c++/26-two-processes.c++ from libmdbx, which uses fork(), while here
/// the child is started as a new process, so the example works on Windows too.
/// </summary>
internal static class TwoProcesses
{
    private const string Name = "26-two-processes";

    public static void Run(string[] args)
    {
        if (args is ["child"])
        {
            Read();
            return;
        }

        var path = NewPath(Name);

        using (var env = EnvOpen(path))
        {
            using var txn = env.StartWrite();
            txn.Insert(txn.OpenMap(), "k", "v1"u8);
            txn.Commit();
            Console.WriteLine("parent wrote: k=v1");
        }

        Check(RunChild(Name, "child") == 0, "child failed");

        // Checks the table of readers for dead slots after the child has exited.
        using (var env = EnvOpen(path))
        {
            Console.WriteLine($"check_readers cleared slots: {env.CheckReaders()}");
        }

        Console.WriteLine("ok: two processes share the database");
    }

    private static void Read()
    {
        using var env = EnvOpen(PathOf(Name));
        using var txn = env.StartRead();
        Console.WriteLine($"child reads: {txn.Get(txn.OpenMap(), "k").AsString()}");
    }
}
