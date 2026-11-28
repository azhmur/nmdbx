using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Setting the geometry when creating the environment, setting and reading runtime options.
/// Port of examples/c++/11-geometry-options.c++ from libmdbx.
/// </summary>
internal static class GeometryOptions
{
    public static void Run()
    {
        // The geometry: size limits of the database, the growth step and the shrink threshold.
        var geo = new Geometry
        {
            SizeLower = 8 * Geometry.MB,
            SizeNow = 16 * Geometry.MB,
            SizeUpper = 64 * Geometry.MB,
            GrowthStep = 8 * Geometry.MB,
            ShrinkThreshold = 2 * Geometry.MB,
        };

        using var env = new Env(NewPath("11-geometry-options"), new CreateParameters().SetGeometry(geo),
            new OperateParameters());

        // The writethrough threshold is not supported on Windows, where writes are always write-through.
        if (!OperatingSystem.IsWindows())
        {
            env.SetExtraOption(ExtraRuntimeOption.WritethroughThreshold, 1 << 20);
        }

        env.SetExtraOption(ExtraRuntimeOption.MergeThresholdDot16, 65536 / 3);
        env.SetSyncThreshold(256 * 1024);
        env.SetExtraOption(ExtraRuntimeOption.PrefaultWriteEnable, 1);

        var mergeThreshold = env.GetExtraOption(ExtraRuntimeOption.MergeThresholdDot16);

        Console.WriteLine($"writethrough_threshold={env.GetExtraOption(ExtraRuntimeOption.WritethroughThreshold)}");
        Console.WriteLine($"merge_threshold_dot16={mergeThreshold} ({mergeThreshold * 100 / 65536}% of page)");
        Console.WriteLine($"sync_bytes={env.GetExtraOption(ExtraRuntimeOption.SyncBytes)}");
        Console.WriteLine($"prefault_write_enable={env.GetExtraOption(ExtraRuntimeOption.PrefaultWriteEnable)}");

        // The geometry read back after opening.
        var geometry = env.GetInfo().mi_geo;
        Console.WriteLine($"geometry: lower={geometry.lower / 1000} KiB now={geometry.current / 1000} KiB" +
                          $" upper={geometry.upper / 1000} KiB");

        Console.WriteLine("ok: geometry and runtime options set/read");
    }
}
