using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Parking of a long read-only transaction, which lets writers and the garbage collector progress, and resuming
/// it on the same snapshot. Port of examples/c++/16-parking.c++ from libmdbx.
/// </summary>
internal static class Parking
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("16-parking"));

        using (var txn = env.StartWrite())
        {
            txn.Insert(txn.OpenMap(), "key", "v1"u8);
            txn.Commit();
        }

        using var rtxn = env.StartRead();
        var table = rtxn.OpenMap();
        Console.WriteLine($"reader before park: {rtxn.Get(table, "key").AsString()}");

        // The parked reader stops holding the snapshot.
        rtxn.ParkReading(false);

        // A writer needs its own thread, since this one has an active read-only transaction.
        using (var writer = new Worker(_ =>
               {
                   using var wtxn = env.StartWrite();
                   wtxn.Upsert(wtxn.OpenMap(), "key", "v2"u8);
                   wtxn.Commit();
               }))
        {
            writer.Join();
        }

        Console.WriteLine("writer committed v2 while reader parked");

        // The reader continues with its previous snapshot.
        rtxn.UnparkReading();
        Console.WriteLine($"reader after unpark: {rtxn.Get(table, "key").AsString()}");

        Console.WriteLine("ok: parked reader released slot, resumed with unchanged snapshot");
    }
}
