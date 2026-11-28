using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

/// <summary>The members which mirror the C++ API of libmdbx.</summary>
public class CppApiTests
{
    [Test]
    public async Task OperateParameters_Defaults_MatchDefaultOpenFlags()
    {
        await Assert.That(new OperateParameters().MakeFlags()).IsEqualTo(Env.DefaultOpenFlags);
    }

    [Test]
    [Arguments(Durability.RobustSynchronous, MDBX_env_flags.MDBX_SYNC_DURABLE)]
    [Arguments(Durability.HalfSynchronousWeakLast, MDBX_env_flags.MDBX_NOMETASYNC)]
    [Arguments(Durability.LazyWeakTail, MDBX_env_flags.MDBX_SAFE_NOSYNC)]
    [Arguments(Durability.WholeFragile, MDBX_env_flags.MDBX_UTTERLY_NOSYNC)]
    public async Task OperateParameters_Durability_AddsFlags(Durability durability, MDBX_env_flags expected)
    {
        var flags = new OperateParameters().SetDurability(durability).MakeFlags();

        await Assert.That(flags).IsEqualTo(Env.DefaultOpenFlags | expected);
    }

    [Test]
    public async Task OperateParameters_Options_AddAndRemoveFlags()
    {
        var flags = new OperateParameters().NestedTransactions().Lifo().Exclusive().NoStickyThreads()
            .MakeFlags(accede: false, useSubdirectory: true);

        await Assert.That(flags).IsEqualTo(MDBX_env_flags.MDBX_LIFORECLAIM | MDBX_env_flags.MDBX_EXCLUSIVE |
                                           MDBX_env_flags.MDBX_NOSTICKYTHREADS);
    }

    [Test]
    public async Task OperateParameters_ReadOnly_IgnoresDurabilityAndReclaiming()
    {
        var flags = new OperateParameters().ReadOnly().LazyWeakTail().Lifo().MakeFlags();

        await Assert.That(flags).IsEqualTo(MDBX_env_flags.MDBX_RDONLY | MDBX_env_flags.MDBX_ACCEDE |
                                           MDBX_env_flags.MDBX_NOSUBDIR);
    }

    [Test]
    public async Task OperateParameters_With_CopiesOptions()
    {
        var original = new OperateParameters().SetMaxMaps(8);
        var copy = (original with { }).Exclusive();

        await Assert.That(original.Options.Exclusive).IsFalse();
        await Assert.That(copy.Options.Exclusive).IsTrue();
        await Assert.That(copy.MaxMaps).IsEqualTo(8u);
    }

    [Test]
    public async Task Geometry_MakeDynamicAndFixed_SetSizes()
    {
        var dynamic = new Geometry().MakeDynamic(Geometry.MiB, 64 * Geometry.MiB);
        var fixedSize = new Geometry().MakeFixed(Geometry.MiB);

        await Assert.That(dynamic).IsEqualTo(new Geometry
        {
            SizeLower = Geometry.MiB, SizeNow = Geometry.MiB, SizeUpper = 64 * Geometry.MiB,
        });
        await Assert.That(fixedSize).IsEqualTo(new Geometry
        {
            SizeLower = Geometry.MiB, SizeNow = Geometry.MiB, SizeUpper = Geometry.MiB, GrowthStep = 0,
            ShrinkThreshold = 0,
        });
    }

    [Test]
    public async Task Constructor_WithCreateParameters_CreatesDatabaseWithGeometryAndMaxMaps()
    {
        using var directory = new TemporaryDirectory();
        var geometry = new Geometry().MakeDynamic(Geometry.MiB, 16 * Geometry.MiB);
        ulong upper;
        uint maxMaps;

        using (var env = new Env(directory.File, new CreateParameters().SetGeometry(geometry),
                   new OperateParameters().SetMaxMaps(7)))
        {
            upper = env.GetInfo().mi_geo.upper;
            maxMaps = env.GetMaxMaps();
        }

        await Assert.That(upper).IsEqualTo((ulong)(16 * Geometry.MiB));
        await Assert.That(maxMaps).IsGreaterThanOrEqualTo(7u);
    }

    [Test]
    public async Task Constructor_WithoutCreateParameters_OpensOnlyExistingDatabase()
    {
        using var directory = new TemporaryDirectory();

        await Assert.That(() => new Env(directory.File, new OperateParameters())).Throws<MdbxException>();

        new Env(directory.File, new CreateParameters(), new OperateParameters()).Dispose();

        using var existing = new Env(directory.File, new OperateParameters());
        await Assert.That(existing.GetStat().ms_entries).IsEqualTo(0UL);
    }

    [Test]
    public async Task Close_ReleasesEnvironment_AndIsIdempotent()
    {
        using var directory = new TemporaryDirectory();
        var env = new Env(directory.File, new CreateParameters(), new OperateParameters());

        env.Close();
        env.Close();
        env.Dispose();

        await Assert.That(env.Handle.IsClosed).IsTrue();

        // The database is not used anymore, so it can be reopened exclusively.
        using var exclusive = new Env(directory.File, new OperateParameters().Exclusive());
    }

    [Test]
    public async Task SyncThresholdAndPeriod_RoundTrip()
    {
        using var db = new TestDatabase();

        db.Env.SetSyncThreshold(65536).SetSyncPeriod(TimeSpan.FromSeconds(1.5));

        await Assert.That(db.Env.GetSyncThreshold()).IsEqualTo((nuint)65536);
        await Assert.That(db.Env.GetSyncPeriod()).IsEqualTo(TimeSpan.FromSeconds(1.5));
    }

    [Test]
    public async Task Abort_DiscardsChanges_AndEndsTransaction()
    {
        using var db = new TestDatabase();
        var map = db.CreateTable();
        bool found;

        using (var txn = db.Write())
        {
            txn.Put(map, Bytes("a"), Bytes("va"));
            txn.Abort();

            Assert.Throws<ObjectDisposedException>(() => txn.Abort());
        }

        using (var txn = db.Read())
        {
            found = txn.TryGet(map, Bytes("a"), out _);
        }

        await Assert.That(found).IsFalse();
    }

    [Test]
    public async Task StartNested_CommitJoinsAndAbortDiscards()
    {
        using var db = new TestDatabase();
        var map = db.CreateTable();
        bool committed, aborted;

        using (var txn = db.Write())
        {
            using (var nested = txn.StartNested())
            {
                nested.Put(map, Bytes("a"), Bytes("va"));
                nested.Commit();
            }

            using (var nested = txn.StartNested())
            {
                nested.Put(map, Bytes("b"), Bytes("vb"));
                nested.Abort();
            }

            committed = txn.TryGet(map, Bytes("a"), out _);
            aborted = txn.TryGet(map, Bytes("b"), out _);
        }

        await Assert.That(committed).IsTrue();
        await Assert.That(aborted).IsFalse();
    }

    [Test]
    public async Task CommitGetLatency_CommitsAndReturnsLatency()
    {
        using var db = new TestDatabase();
        var map = db.CreateTable();
        MDBX_commit_latency latency;

        using (var txn = db.Write())
        {
            txn.Put(map, Bytes("a"), Bytes("va"));
            latency = txn.CommitGetLatency();
        }

        using var rtxn = db.Read();

        await Assert.That(latency.whole).IsGreaterThanOrEqualTo(latency.write);
        await Assert.That(rtxn.TryGet(map, Bytes("a"), out _)).IsTrue();
    }

    [Test]
    public async Task Errors_AreThrownAsTypedExceptions()
    {
        using var db = new TestDatabase();
        var map = db.CreateTable("a");
        using var txn = db.Write();

        var keyExists = Assert.Throws<KeyExistsException>(() => txn.Insert(map, Bytes("a"), Bytes("x")));
        var notFound = Assert.Throws<NotFoundException>(() => _ = txn.Get(map, Bytes("missing")).Length);
        Assert.Throws<NotFoundException>(() => txn.OpenMap("missing"));

        await Assert.That(keyExists.Error).IsEqualTo(MDBX_error.MDBX_KEYEXIST);
        await Assert.That(notFound.Error).IsEqualTo(MDBX_error.MDBX_NOTFOUND);
    }

    [Test]
    public void Commit_WhenMapIsFull_ThrowsDbFullException()
    {
        const int size = 256 * 1024;
        using var db = new TestDatabase(configure: env => env.SetGeometry(new Geometry().MakeFixed(size)));
        var map = db.CreateTable();

        Assert.Throws<DbFullException>(() =>
        {
            using var txn = db.Write();

            for (var i = 0; ; ++i)
            {
                txn.Put(map, $"k{i}", new byte[1024]);
            }
        });
    }

    [Test]
    public async Task Erase_ReportsWhetherKeyOrPairWasFound()
    {
        using var db = new TestDatabase();
        var multi = OpenMulti(db);

        using var txn = db.Write();

        await Assert.That(txn.Erase(multi, "k", "v1"u8)).IsTrue();
        await Assert.That(txn.Erase(multi, "k", "v1"u8)).IsFalse();
        await Assert.That(txn.Erase(multi, "k")).IsTrue();
        await Assert.That(txn.Erase(multi, "k")).IsFalse();
    }

    [Test]
    public async Task CursorErase_DeletesCurrentValueOrWholeMultivalue()
    {
        using var db = new TestDatabase();
        var multi = OpenMulti(db);
        nuint countAfterSingle;
        bool erasedPair, erasedMissingPair, erasedKey, erasedMissingKey, found;

        using (var txn = db.Write())
        using (var cursor = txn.OpenCursor(multi))
        {
            cursor.ToKeyExact("k", out _, out _);
            cursor.Erase();
            countAfterSingle = cursor.ToKeyExact("k", out _, out _) ? cursor.Count() : 0;

            erasedPair = cursor.Erase("k", "v2"u8);
            erasedMissingPair = cursor.Erase("k", "v2"u8);
            erasedKey = cursor.Erase("k");
            erasedMissingKey = cursor.Erase("k");
            found = cursor.ToKeyExact("k", out _, out _);
        }

        await Assert.That(countAfterSingle).IsEqualTo((nuint)2);
        await Assert.That(erasedPair).IsTrue();
        await Assert.That(erasedMissingPair).IsFalse();
        await Assert.That(erasedKey).IsTrue();
        await Assert.That(erasedMissingKey).IsFalse();
        await Assert.That(found).IsFalse();
    }

    [Test]
    public async Task CreateMap_OrdinalKeys_AreSortedNumerically()
    {
        using var db = new TestDatabase();
        var keys = new List<ulong>();

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("ordinal", KeyMode.Ordinal, ValueMode.Single);

            foreach (var key in (ulong[])[300, 2, 70_000, 1])
            {
                txn.Insert(map, key, "v"u8);
            }

            using var cursor = txn.OpenCursor(map);

            for (var found = cursor.ToFirst(out var key, out _); found; found = cursor.ToNext(out key, out _))
            {
                keys.Add(key.AsUInt64());
            }
        }

        await Assert.That(string.Join(",", keys)).IsEqualTo("1,2,300,70000");
    }

    [Test]
    public async Task OpenMapAccede_OpensMapWithItsOwnModes()
    {
        using var db = new TestDatabase();
        OpenMulti(db);
        nuint count;

        using (var txn = db.Read())
        {
            using var cursor = txn.OpenCursor(txn.OpenMapAccede("multi"));
            cursor.ToKeyExact("k", out _, out _);
            count = cursor.Count();
        }

        await Assert.That(count).IsEqualTo((nuint)3);
    }

    [Test]
    public async Task ParkReading_ByDefault_UnparksAutomatically()
    {
        using var db = new TestDatabase();
        var map = db.CreateTable("a");
        string value;

        using (var txn = db.Read())
        {
            txn.ParkReading();
            value = txn.Get(map, Bytes("a")).AsString();
        }

        await Assert.That(value).IsEqualTo("va");
    }

    [Test]
    public async Task GetStat_OfTransaction_SeesItsChanges()
    {
        using var db = new TestDatabase();
        var map = db.CreateTable();
        ulong entries;

        using (var txn = db.Write())
        {
            txn.Put(map, Bytes("a"), Bytes("va"));
            entries = db.Env.GetStat(txn).ms_entries;
        }

        await Assert.That(entries).IsGreaterThanOrEqualTo(1UL);
    }

    [Test]
    public async Task SliceExtensions_ConvertValues()
    {
        await Assert.That(((ReadOnlySpan<byte>)"text"u8).AsString()).IsEqualTo("text");
        await Assert.That(((ReadOnlySpan<byte>)BitConverter.GetBytes(42UL)).AsUInt64()).IsEqualTo(42UL);
        await Assert.That(((ReadOnlySpan<byte>)BitConverter.GetBytes(-7)).AsInt32()).IsEqualTo(-7);

        Assert.Throws<BadValueSizeException>(() => ((ReadOnlySpan<byte>)"abc"u8).AsUInt32());
    }

    [Test]
    public async Task GetCopy_StaysValidAfterTransactionEnds()
    {
        using var db = new TestDatabase();
        var map = db.CreateTable("a");
        byte[] copy;

        using (var txn = db.Read())
        {
            copy = txn.GetCopy(map, "a");
            Assert.Throws<NotFoundException>(() => txn.GetCopy(map, "missing"));
        }

        // The database is changed and closed, so the mapped memory is not readable anymore.
        using (var txn = db.Write())
        {
            txn.Upsert(map, "a", "changed"u8);
            txn.Commit();
        }

        db.Env.Close();

        await Assert.That(((ReadOnlySpan<byte>)copy).AsString()).IsEqualTo("va");
    }

    [Test]
    public async Task TryGetCopy_ReportsMissingKey()
    {
        using var db = new TestDatabase();
        var map = db.CreateTable("a");
        bool found, missing;
        byte[]? value, absent;

        using (var txn = db.Read())
        {
            found = txn.TryGetCopy(map, "a", out value);
            missing = txn.TryGetCopy(map, "missing", out absent);
        }

        await Assert.That(found).IsTrue();
        await Assert.That(Text(value)).IsEqualTo("va");
        await Assert.That(missing).IsFalse();
        await Assert.That(absent).IsNull();
    }

    [Test]
    public async Task TryGet_IntoBuffer_CopiesValueOrThrowsIfTooSmall()
    {
        using var db = new TestDatabase();
        var map = db.CreateTable("a");
        var buffer = new byte[16];
        bool found, missing;
        int written;

        using (var txn = db.Read())
        {
            found = txn.TryGet(map, "a", buffer, out written);
            missing = txn.TryGet(map, "missing", buffer, out _);

            Assert.Throws<ArgumentException>(() => txn.TryGet(map, "a", new byte[1], out _));
        }

        await Assert.That(found).IsTrue();
        await Assert.That(Text(buffer.AsSpan(0, written))).IsEqualTo("va");
        await Assert.That(missing).IsFalse();
    }

    [Test]
    public async Task TryGet_IntoBufferWriter_AppendsValue()
    {
        using var db = new TestDatabase();
        var map = db.CreateTable("a", "b");
        var writer = new System.Buffers.ArrayBufferWriter<byte>();
        bool missing;

        using (var txn = db.Read())
        {
            txn.TryGet(map, "a", writer);
            txn.TryGet(map, "b", writer);
            missing = txn.TryGet(map, "missing", writer);
        }

        await Assert.That(Text(writer.WrittenSpan)).IsEqualTo("vavb");
        await Assert.That(missing).IsFalse();
    }

    [Test]
    public async Task GetCopy_WithIntegerKey_ReturnsValue()
    {
        using var db = new TestDatabase();
        byte[] copy;
        bool found;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("ordinal", KeyMode.Ordinal, ValueMode.Single);
            txn.Insert(map, 42UL, "answer"u8);

            copy = txn.GetCopy(map, 42UL);
            found = txn.TryGetCopy(map, 43UL, out _);
        }

        await Assert.That(Text(copy)).IsEqualTo("answer");
        await Assert.That(found).IsFalse();
    }

    private static MapHandle OpenMulti(TestDatabase db)
    {
        using var txn = db.Write();
        var multi = txn.CreateMap("multi", KeyMode.Usual, ValueMode.Multi);

        foreach (var value in (string[])["v1", "v2", "v3"])
        {
            txn.Upsert(multi, "k", Bytes(value));
        }

        txn.Commit();
        return multi;
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("nmdbx-tests-");

        public string File => Path.Combine(this.directory.FullName, "data.mdbx");

        public void Dispose() => this.directory.Delete(recursive: true);
    }
}
