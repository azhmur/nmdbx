using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Typical configurations of an environment for different scenarios.
/// Port of examples/c++/29-scenario-configs.c++ from libmdbx.
/// </summary>
internal static class ScenarioConfigs
{
    // Write-heavy: lazy flushing to disk, enough named maps.
    private static OperateParameters WriteHeavy() => new OperateParameters().LazyWeakTail().SetMaxMaps(64);

    // Read-heavy: full durability and many reader slots.
    private static OperateParameters ReadHeavy()
        => new OperateParameters().RobustSynchronous().SetMaxReaders(1024).SetMaxMaps(64);

    // A mobile device: gentle treatment of the flash memory.
    private static OperateParameters Mobile() => new OperateParameters().LazyWeakTail().SetMaxMaps(64);

    // Analytics: batch writes.
    private static OperateParameters Analytics() => new OperateParameters().LazyWeakTail().SetMaxMaps(64);

    // Reading by many processes.
    private static OperateParameters MultiProcessRead() => new OperateParameters().SetMaxReaders(4096).SetMaxMaps(64);

    // Low latency: the metadata may lag behind the data.
    private static OperateParameters LowLatency() => new OperateParameters().HalfSynchronousWeakLast().SetMaxMaps(64);

    public static void Run()
    {
        using var env = EnvOpen(NewPath("29-scenario-configs"), WriteHeavy());

        // Additional runtime options are set on the open environment.
        env.SetExtraOption(ExtraRuntimeOption.PrefaultWriteEnable, 1);
        env.SetExtraOption(ExtraRuntimeOption.MergeThresholdDot16, 65536 / 3);

        using (var txn = env.StartWrite())
        {
            var table = txn.OpenMap();

            for (var i = 0; i < 1000; ++i)
            {
                txn.Insert(table, $"k{i}", "v"u8);
            }

            txn.Commit();
        }

        Console.WriteLine("write-heavy config applied; inserted 1000 keys");
        Console.WriteLine("ok: scenario config template applied");
    }
}
