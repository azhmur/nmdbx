using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Reproducing MDBX_MAP_FULL with a small geometry, and resolving it by increasing the upper bound.
/// Port of examples/c++/23-map-full.c++ from libmdbx.
/// </summary>
internal static class MapFull
{
    private const nint Initial = 512 * KiB;
    private const nint Bigger = 8 * MiB;

    public static void Run()
    {
        var path = NewPath("23-map-full");
        var env = OpenWithUpperBound(path, Initial);

        try
        {
            var inserted = 0;
            var value = Bytes(new string('x', 1024));

            try
            {
                using var txn = env.StartWrite();
                var table = txn.OpenDbi();

                while (true)
                {
                    txn.Insert(table, $"k{inserted}", value);
                    ++inserted;
                }
            }
            catch (MdbxException ex) when (ex.Error == MDBX_error.MDBX_MAP_FULL)
            {
                Console.WriteLine($"MDBX_MAP_FULL after {inserted} inserts");
            }

            try
            {
                env.SetGeometry(sizeUpper: Bigger);
            }
            catch (MdbxException ex) when (ex.Error == MDBX_error.MDBX_UNABLE_EXTEND_MAPSIZE)
            {
                // The database can't be remapped in place, e.g. on 32-bit Windows, so it is reopened.
                env.Dispose();
                env = OpenWithUpperBound(path, Bigger);
            }

            value = Bytes(new string('y', 1024));

            using (var txn = env.StartWrite())
            {
                var table = txn.OpenDbi();

                for (var i = 0; i < 2000; ++i)
                {
                    txn.Insert(table, $"k{inserted + i}", value);
                }

                txn.Commit();
            }

            Console.WriteLine($"grew geometry, continued: total {inserted + 2000} inserts");
            Console.WriteLine("ok: MAP_FULL reproduced and resolved");
        }
        finally
        {
            env.Dispose();
        }
    }

    private static Env OpenWithUpperBound(string path, nint upper)
        => Open(path, configure: env => env.SetGeometry(sizeLower: Initial, sizeNow: Initial, sizeUpper: upper));
}
