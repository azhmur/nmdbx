using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

public class MaintenanceTests
{
    [Test]
    public async Task Remove_ReportsWhetherDatabaseExisted()
    {
        using var db = new TestDatabase();
        db.Env.Dispose();

        var first = Env.Remove(db.Path);
        var second = Env.Remove(db.Path);

        await Assert.That(first).IsTrue();
        await Assert.That(second).IsFalse();
    }

    [Test]
    public async Task Errors_CarryErrorCode()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        MDBX_error? error = null;

        using (var txn = db.Read())
        {
            try
            {
                _ = txn.Get(dbi, "missing").Length;
            }
            catch (MdbxException ex)
            {
                error = ex.Error;
            }
        }

        await Assert.That(error).IsEqualTo(MDBX_error.MDBX_NOTFOUND);
    }

    [Test]
    public async Task TryInsertAndErase_ReportMissingAndExistingKeys()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        bool insertedExisting, insertedNew, deletedExisting, deletedMissing;

        using (var txn = db.Write())
        {
            insertedExisting = txn.TryInsert(dbi, "a", Bytes("x"));
            insertedNew = txn.TryInsert(dbi, "b", Bytes("x"));
            deletedExisting = txn.Erase(dbi, "a");
            deletedMissing = txn.Erase(dbi, "a");
        }

        await Assert.That(insertedExisting).IsFalse();
        await Assert.That(insertedNew).IsTrue();
        await Assert.That(deletedExisting).IsTrue();
        await Assert.That(deletedMissing).IsFalse();
    }

    [Test]
    public async Task GeometryAndOptions_AreApplied()
    {
        using var db = new TestDatabase();

        db.Env.SetGeometry(new Geometry { SizeUpper = 32 * 1024 * 1024 });
        db.Env.SetExtraOption(ExtraRuntimeOption.SyncBytes, 65536);

        await Assert.That(db.Env.GetInfo().mi_geo.upper).IsEqualTo(32UL * 1024 * 1024);
        await Assert.That(db.Env.GetExtraOption(ExtraRuntimeOption.SyncBytes)).IsEqualTo(65536UL);
    }

    [Test]
    public async Task Readers_AreEnumeratedWithLag()
    {
        using var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS);
        var dbi = db.CreateTable("a");
        IReadOnlyList<ReaderInfo> readers;
        ulong snapshotId;

        using (var reader = db.Read())
        {
            snapshotId = reader.Id;

            using (var writer = db.Write())
            {
                writer.Put(dbi, "b", Bytes("vb"));
                writer.Commit();
            }

            readers = db.Env.EnumerateReaders();
        }

        await Assert.That(readers.Count).IsEqualTo(1);
        await Assert.That(readers[0].ProcessId).IsEqualTo((ulong)Environment.ProcessId);
        await Assert.That(readers[0].TransactionId).IsEqualTo(snapshotId);
        await Assert.That(readers[0].Lag).IsEqualTo(1UL);
        await Assert.That(db.Env.CheckReaders()).IsEqualTo(0);
    }

    [Test]
    public async Task ParkedReader_KeepsItsSnapshot()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        string value;
        bool restarted;

        using (var txn = db.Read())
        {
            txn.ParkReading(false);
            restarted = txn.UnparkReading();
            value = Text(txn.Get(dbi, "a"));
        }

        await Assert.That(restarted).IsFalse();
        await Assert.That(value).IsEqualTo("va");
    }

    [Test]
    public async Task HandleSlowReaders_IsCalledWhenReaderBlocksWriter()
    {
        const int size = 256 * 1024;
        using var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS,
            // The page size defaults to the OS one, which is 16 KiB on Apple Silicon: pin it so the sizes below hold everywhere.
            env => env.SetGeometry(new Geometry { SizeLower = size, SizeNow = size, SizeUpper = size, PageSize = 4096 }));
        var dbi = db.CreateTable();

        // More than a half of the space, so there is no room for a second copy.
        using (var txn = db.Write())
        {
            for (var i = 0; i < 16; ++i)
            {
                txn.Put(dbi, $"k{i}", new byte[8 * 1024]);
            }

            txn.Commit();
        }

        var laggards = new List<ulong>();
        MDBX_error? error = null;
        ulong snapshotId;

        db.Env.SetHandleSlowReaders((_, _, laggard, _, _, _) =>
        {
            laggards.Add(laggard);
            return -1;
        });

        using (var reader = db.Read())
        {
            snapshotId = reader.Id;

            // Overwriting retires pages which the reader doesn't let reuse.
            for (var i = 0; i < 16 && error is null; ++i)
            {
                try
                {
                    using var writer = db.Write();
                    var changed = new byte[8 * 1024];
                    changed[0] = 1;
                    writer.Put(dbi, $"k{i}", changed);
                    writer.Commit();
                }
                catch (MdbxException ex)
                {
                    error = ex.Error;
                }
            }
        }

        await Assert.That(error).IsEqualTo(MDBX_error.MDBX_MAP_FULL);
        await Assert.That(laggards).IsNotEmpty();
        await Assert.That(laggards[0]).IsEqualTo(snapshotId);
    }

    [Test]
    public async Task Defrag_ReportsResult()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();

        using (var txn = db.Write())
        {
            for (var i = 0; i < 500; ++i)
            {
                txn.Put(dbi, $"k{i}", new byte[2048]);
            }

            txn.Commit();
        }

        using (var txn = db.Write())
        {
            for (var i = 0; i < 400; ++i)
            {
                txn.Erase(dbi, $"k{i}");
            }

            txn.Commit();
        }

        var result = db.Env.Defrag(timeLimitDot16: 65536);

        await Assert.That(result.pages_moved).IsGreaterThan((nuint)0);
        await Assert.That(result.pages_whole).IsGreaterThan((nuint)0);
        await Assert.That(result.cycles).IsGreaterThan(0u);
        await Assert.That(result.rough_estimation_cycle_progress_permille).IsLessThanOrEqualTo(1000u);
    }

    [Test]
    public async Task BulkOperations_ReadAndEraseRanges()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b", "c", "d", "e");
        var keys = new List<string>();
        ulong removed;
        ulong left;

        using (var txn = db.Write())
        using (var cursor = txn.OpenCursor(dbi))
        {
            var batch = new MDBX_val[4];
            var op = MoveOperation.First;
            var isLast = false;

            while (!isLast)
            {
                var count = cursor.GetBatch(batch, op, out isLast);
                op = MoveOperation.Next;

                for (var i = 0; i < count; ++i)
                {
                    keys.Add(Text(batch[i * 2].AsSpan()));
                }
            }

            cursor.ToKeyExact("c", out _, out _);
            removed = cursor.EraseBunch(BunchDelete.DeleteAfterIncluding);
            left = txn.GetMapStat(dbi).ms_entries;
        }

        await Assert.That(string.Join(",", keys)).IsEqualTo("a,b,c,d,e");
        await Assert.That(removed).IsEqualTo(3UL);
        await Assert.That(left).IsEqualTo(2UL);
    }
}
