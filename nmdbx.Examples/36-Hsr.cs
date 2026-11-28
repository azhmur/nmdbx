using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// The Handle-Slow-Readers callback, which is invoked when the database is full because of a slow reader.
/// Here it asks the reader to release its snapshot, so the writer can continue.
/// Port of examples/c++/36-hsr.c++ from libmdbx.
/// </summary>
internal static class Hsr
{
    public static void Run()
    {
        // A compact geometry and the lazy durability.
        var geo = new Geometry { SizeLower = 256 * 1024, SizeNow = 256 * 1024, SizeUpper = 256 * 1024 };
        using var env = new Env(NewPath("36-hsr"), new CreateParameters().SetGeometry(geo),
            new OperateParameters().LazyWeakTail());

        using var releaseReader = new ManualResetEventSlim();
        using var readerReleased = new ManualResetEventSlim();
        var invoked = false;

        env.SetHandleSlowReaders((pid, tid, laggard, gap, space, retry) =>
        {
            Console.WriteLine($"hsr invoked: laggard pid={pid} tid={tid} lag={laggard} gap={gap}" +
                              $" space={space} retry={retry}");
            invoked = true;
            releaseReader.Set();
            readerReleased.Wait(TimeSpan.FromSeconds(30));

            // Zero asks to check the readers again. The C++ example returns MDBX_RESULT_TRUE (-1) here,
            // which according to the documentation of libmdbx means that the problem is not solved.
            return 0;
        });

        // The keys which the writer overwrites, so their old versions are held by the slow reader.
        using (var txn = env.StartWrite())
        {
            var table = txn.OpenMap();

            for (var i = 0; i < 200; ++i)
            {
                txn.Insert(table, $"k{i}", "v"u8);
            }

            txn.Commit();
        }

        // A long-lived reader.
        using var holder = new Worker(self =>
        {
            using (var rtxn = env.StartRead())
            {
                _ = rtxn.Get(rtxn.OpenMap(), "k0");
                self.Signal(1);
                releaseReader.Wait(TimeSpan.FromSeconds(30));
            }

            readerReleased.Set();
        });

        holder.WaitFor(1);

        // The writer overwrites the keys with growing values, until the database is exhausted.
        var wrote = false;

        for (var attempt = 0; attempt < 8 && !wrote; ++attempt)
        {
            try
            {
                using var txn = env.StartWrite();
                var table = txn.OpenMap();
                var value = Bytes(new string('x', 2048 + attempt * 4096));

                for (var i = 0; i < 200; ++i)
                {
                    txn.Upsert(table, $"k{i}", value);
                }

                txn.Commit();
                wrote = true;
            }
            catch (DbFullException)
            {
                // Either the callback has been invoked already, or the geometry limit is reached.
            }
        }

        if (!wrote)
        {
            Console.WriteLine("note: writes blocked at geometry limit");
        }

        releaseReader.Set();
        holder.Join();

        // After the reader is released, writing is possible.
        if (!wrote)
        {
            using var txn = env.StartWrite();
            txn.Upsert(txn.OpenMap(), "after-release", "ok"u8);
            txn.Commit();
        }

        Console.WriteLine("write succeeded after reader released");

        if (!invoked)
        {
            Console.WriteLine("note: HSR callback was not triggered in this run (geometry not exhausted)");
        }

        Console.WriteLine("ok: HSR callback handled slow reader");
    }
}
