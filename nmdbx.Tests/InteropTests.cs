using System.Text;

namespace nmdbx.Tests;

/// <summary>The text keys encoded on the stack, the inline arrays of the native structs, and the native callbacks.</summary>
public class InteropTests
{
    [Test]
    public async Task TextKeys_ShortLongAndNonAscii_RoundTrip()
    {
        using var db = new TestDatabase();
        var keys = new[] { "a", "ключ-€-🙂", new string('x', 255), new string('é', 200), new string('y', 1000) };
        var found = new List<string>();

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("text");
            foreach (var key in keys)
            {
                txn.Upsert(map, key, Encoding.UTF8.GetBytes(key));
            }

            foreach (var key in keys)
            {
                // Read back with the byte overload: the text ones encoded the same bytes.
                found.Add(Encoding.UTF8.GetString(txn.Get(map, Encoding.UTF8.GetBytes(key))));
                await Assert.That(txn.Get(map, key).SequenceEqual(Encoding.UTF8.GetBytes(key))).IsTrue();
            }

            await Assert.That(txn.Erase(map, keys[3])).IsTrue();
            await Assert.That(txn.TryGet(map, keys[3], out _)).IsFalse();
        }

        await Assert.That(found).IsEquivalentTo(keys);
    }

    [Test]
    public async Task CursorSeek_ByTextKey_ReturnsTheStoredKey()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var map = txn.CreateMap("text");
        var longKey = new string('k', 600);
        txn.Upsert(map, "apple", "1"u8);
        txn.Upsert(map, longKey, "2"u8);

        // Exact seeks may return the search key itself, which must stay valid after the call.
        using var cursor = txn.OpenCursor(map);
        var exact = cursor.ToKeyEqual("apple", out var key, out _);
        var exactKey = Encoding.UTF8.GetString(key);
        var longFound = cursor.ToKeyExact(longKey, out var foundLong, out _);
        var longText = Encoding.UTF8.GetString(foundLong);
        var greater = cursor.ToKeyGreaterOrEqual("b", out var next, out _);
        var nextText = Encoding.UTF8.GetString(next);

        await Assert.That(exact).IsTrue();
        await Assert.That(exactKey).IsEqualTo("apple");
        await Assert.That(longFound).IsTrue();
        await Assert.That(longText).IsEqualTo(longKey);
        await Assert.That(greater).IsTrue();
        await Assert.That(nextText).IsEqualTo(longKey);
    }

    [Test]
    public async Task TextKeys_OfUsualLength_AllocateNothing()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var map = txn.CreateMap("text");
        var key = new string('k', 200);
        txn.Upsert(map, key, "v"u8);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            txn.TryGet(map, key, out _);
            txn.Upsert(map, key, "v"u8);
        }

        await Assert.That(GC.GetAllocatedBytesForCurrentThread() - before).IsEqualTo(0L);
    }

    [Test]
    public async Task EnvInfo_MetaArrays_AreInlineArrays()
    {
        using var db = new TestDatabase();
        db.CreateTable("a", "b");
        var info = db.Env.GetInfo();

        // The newest of the 3 meta pages is the last commit.
        var txnIds = new List<ulong>();
        foreach (var txnId in info.mi_meta_txnid)
        {
            txnIds.Add(txnId);
        }

        await Assert.That(txnIds.Count).IsEqualTo(MDBX_envinfo.Size3Array<ulong>.Length);
        await Assert.That(txnIds.Max()).IsEqualTo(info.mi_recent_txnid);
        await Assert.That(info.mi_meta_sign.ToArray().Length).IsEqualTo(3);
        await Assert.That(info.mi_dxb_pagesize).IsGreaterThan(0u);
        await Assert.That(info.ToString()).Contains($"mi_meta_txnid=[{string.Join(", ", txnIds)}]");
    }

    [Test]
    public async Task SlowReaders_EachEnvironmentGetsItsOwnCallback()
    {
        // Two environments at once: the native callback finds each one's managed callback by the environment.
        var (first, firstLaggards) = FullDatabase();
        var (second, secondLaggards) = FullDatabase();
        using (first)
        using (second)
        {
            var firstError = FillWithReader(first);
            var secondError = FillWithReader(second);

            await Assert.That(firstError).IsEqualTo(MDBX_error.MDBX_MAP_FULL);
            await Assert.That(secondError).IsEqualTo(MDBX_error.MDBX_MAP_FULL);
            await Assert.That(firstLaggards.Count).IsGreaterThan(0);
            await Assert.That(secondLaggards.Count).IsGreaterThan(0);

            // Removed: the writer fails without calling it.
            first.Env.SetHandleSlowReaders(null);
            var calls = firstLaggards.Count;
            FillWithReader(first);
            await Assert.That(firstLaggards.Count).IsEqualTo(calls);
        }
    }

    [Test]
    public async Task SlowReaders_ExceptionOfTheCallback_DoesntCrossNativeCode()
    {
        var (db, _) = FullDatabase();
        using (db)
        {
            db.Env.SetHandleSlowReaders((_, _, _, _, _, _) => throw new InvalidOperationException("callback"));

            // The exception is the callback's failure, which fails the write.
            await Assert.That(FillWithReader(db)).IsNotNull();
        }
    }

    // A small database filled over half, with a callback which records the laggards and gives up.
    private static (TestDatabase Db, List<ulong> Laggards) FullDatabase()
    {
        const int size = 256 * 1024;
        var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS,
            env => env.SetGeometry(new Geometry { SizeLower = size, SizeNow = size, SizeUpper = size, PageSize = 4096 }));
        var dbi = db.CreateTable();
        using (var txn = db.Write())
        {
            for (var i = 0; i < 16; ++i)
            {
                txn.Put(dbi, $"k{i}", new byte[8 * 1024]);
            }

            txn.Commit();
        }

        var laggards = new List<ulong>();
        db.Env.SetHandleSlowReaders((_, _, laggard, _, _, _) =>
        {
            laggards.Add(laggard);
            return -1;
        });

        return (db, laggards);
    }

    // Overwrites the data while a reader holds the old snapshot, until the database is full.
    private static MDBX_error? FillWithReader(TestDatabase db)
    {
        using var reader = db.Read();
        for (var i = 0; i < 16; ++i)
        {
            try
            {
                using var writer = db.Write();
                var changed = new byte[8 * 1024];
                changed[0] = (byte)(i + 1);
                writer.Put(writer.OpenMap("table"), $"k{i}", changed);
                writer.Commit();
            }
            catch (MdbxException ex)
            {
                return ex.Error;
            }
        }

        return null;
    }
}
