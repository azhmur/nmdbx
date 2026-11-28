using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Reproducing MDBX_MAP_FULL with a small geometry, and resolving it by increasing the upper bound.
/// Port of examples/c++/23-map-full.c++ from libmdbx.
/// </summary>
internal static class MapFull
{
    public static void Run()
    {
        var path = NewPath("23-map-full");

        // A rigid geometry: the upper bound == the current size, only 512 KB.
        var geo = new Geometry { SizeLower = 512 * 1024, SizeNow = 512 * 1024, SizeUpper = 512 * 1024 };

        var env = new Env(path, new CreateParameters().SetGeometry(geo), new OperateParameters());

        try
        {
            var inserted = 0;
            var value = Bytes(new string('x', 1024));

            try
            {
                using var txn = env.StartWrite();
                var table = txn.OpenMap();

                while (true)
                {
                    txn.Insert(table, $"k{inserted}", value);
                    ++inserted;
                }
            }
            catch (DbFullException)
            {
                Console.WriteLine($"MDBX_MAP_FULL after {inserted} inserts");
            }

            // The upper bound is increased, and the inserts continue from the same point.
            var bigger = new Geometry { SizeUpper = 8 * 1024 * 1024 };

            try
            {
                env.SetGeometry(bigger);
            }
            catch (DbUnableExtendException)
            {
                // The database can't be remapped in place, e.g. on 32-bit Windows, so it is reopened.
                var reopened = geo with { SizeUpper = bigger.SizeUpper };
                env.Close();
                env.Dispose();
                env = new Env(path, new CreateParameters().SetGeometry(reopened), new OperateParameters());
            }

            value = Bytes(new string('y', 1024));

            using (var txn = env.StartWrite())
            {
                var table = txn.OpenMap();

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
}
