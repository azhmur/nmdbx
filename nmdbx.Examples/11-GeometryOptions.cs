using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Setting the geometry when creating the environment, setting and reading runtime options.
/// Port of examples/c++/11-geometry-options.c++ from libmdbx.
/// </summary>
internal static class GeometryOptions
{
    private const nint MB = 1_000_000;

    public static void Run()
    {
        // The geometry: size limits of the database, the growth step and the shrink threshold.
        using var env = Open(NewPath("11-geometry-options"), configure: env => env.SetGeometry(
            sizeLower: 8 * MB, sizeNow: 16 * MB, sizeUpper: 64 * MB, growthStep: 8 * MB, shrinkThreshold: 2 * MB));

        // MDBX_opt_writethrough_threshold is not supported on Windows, where writes are always write-through.
        if (!OperatingSystem.IsWindows())
        {
            env.SetOption(MDBX_option.MDBX_opt_writethrough_threshold, 1 << 20);
        }

        env.SetOption(MDBX_option.MDBX_opt_merge_threshold, 65536 / 3);
        env.SetOption(MDBX_option.MDBX_opt_sync_bytes, 256 * 1024);
        env.SetOption(MDBX_option.MDBX_opt_prefault_write_enable, 1);

        var mergeThreshold = env.GetOption(MDBX_option.MDBX_opt_merge_threshold);

        Console.WriteLine($"writethrough_threshold={env.GetOption(MDBX_option.MDBX_opt_writethrough_threshold)}");
        Console.WriteLine($"merge_threshold_dot16={mergeThreshold} ({mergeThreshold * 100 / 65536}% of page)");
        Console.WriteLine($"sync_bytes={env.GetOption(MDBX_option.MDBX_opt_sync_bytes)}");
        Console.WriteLine($"prefault_write_enable={env.GetOption(MDBX_option.MDBX_opt_prefault_write_enable)}");

        // The geometry read back after opening.
        var geometry = env.GetInfo().mi_geo;
        Console.WriteLine($"geometry: lower={geometry.lower / 1000} KiB now={geometry.current / 1000} KiB" +
                          $" upper={geometry.upper / 1000} KiB");

        Console.WriteLine("ok: geometry and runtime options set/read");
    }
}
