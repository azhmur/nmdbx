using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Typical configurations of an environment for different scenarios.
/// Port of examples/c++/29-scenario-configs.c++ from libmdbx.
/// </summary>
internal static class ScenarioConfigs
{
    /// <param name="Flags">The flags of opening.</param>
    /// <param name="MaxReaders">The number of reader slots, zero for the default one.</param>
    private sealed record Config(MDBX_env_flags Flags, uint MaxReaders = 0);

    // Lazy flushing to disk.
    private static readonly Config WriteHeavy = new(Lazy);

    // Full durability and many reader slots.
    private static readonly Config ReadHeavy = new(Env.DefaultOpenFlags, 1024);

    // A mobile device: gentle treatment of the flash memory.
    private static readonly Config Mobile = new(Lazy);

    // Analytics: batch writes.
    private static readonly Config Analytics = new(Lazy);

    // Reading by many processes.
    private static readonly Config MultiProcessRead = new(Env.DefaultOpenFlags, 4096);

    // Low latency: the metadata may lag behind the data.
    private static readonly Config LowLatency = new(HalfSynchronous);

    public static void Run()
    {
        using var env = Open(NewPath("29-scenario-configs"), WriteHeavy);

        // Additional runtime options are set on the open environment.
        env.SetOption(MDBX_option.MDBX_opt_prefault_write_enable, 1);
        env.SetOption(MDBX_option.MDBX_opt_merge_threshold, 65536 / 3);

        using (var txn = env.StartWrite())
        {
            var table = txn.OpenDbi();

            for (var i = 0; i < 1000; ++i)
            {
                txn.Insert(table, $"k{i}", "v"u8);
            }

            txn.Commit();
        }

        Console.WriteLine("write-heavy config applied; inserted 1000 keys");
        Console.WriteLine("ok: scenario config template applied");
    }

    private static Env Open(string path, Config config) => Example.Open(path, config.Flags, env =>
    {
        if (config.MaxReaders != 0)
        {
            env.SetOption(MDBX_option.MDBX_opt_max_readers, config.MaxReaders);
        }
    });
}
