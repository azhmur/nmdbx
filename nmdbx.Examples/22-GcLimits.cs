using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Setting and reading the limits of the garbage collector, under a load of long values.
/// Port of examples/c++/22-gc-limits.c++ from libmdbx.
/// </summary>
internal static class GcLimits
{
    public static void Run()
    {
        // The upper bound is set explicitly, since the default one may be insufficient on 32-bit platforms.
        using var env = Open(NewPath("22-gc-limits"),
            configure: env => env.SetGeometry(sizeLower: MiB, sizeNow: MiB, sizeUpper: 64 * MiB));

        // Limits the growth of the page reserve of a reclaim operation.
        env.SetOption(MDBX_option.MDBX_opt_rp_augment_limit, 128 * 1024);
        // The time limit of searching free pages in a transaction, in 1/65536 fractions of a second.
        env.SetOption(MDBX_option.MDBX_opt_gc_time_limit, 2500);

        // A load of long values makes the garbage collector work harder.
        using (var txn = env.StartWrite())
        {
            var table = txn.OpenDbi();

            for (var i = 0; i < 2000; ++i)
            {
                txn.Insert(table, $"k{i}", Bytes(new string('v', 4096 + i % 7 * 512)));
            }

            txn.Commit();
        }

        using (var txn = env.StartWrite())
        {
            var table = txn.OpenDbi();

            for (var i = 0; i < 2000; i += 2)
            {
                txn.Delete(table, $"k{i}");
            }

            txn.Commit();
        }

        Console.WriteLine($"rp_augment_limit = {env.GetOption(MDBX_option.MDBX_opt_rp_augment_limit)}");
        Console.WriteLine($"gc_time_limit = {env.GetOption(MDBX_option.MDBX_opt_gc_time_limit)}");
        Console.WriteLine("ok: GC limits set and read");
    }
}
