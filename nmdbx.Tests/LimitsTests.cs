namespace libmdbx.Tests;

/// <summary>The limits of the sizes of keys and values, and the depth mask of multi-value maps.</summary>
public class LimitsTests
{
    [Test]
    public async Task KeyMax_ValueMax_ForPageSize()
    {
        var keyMax = Env.KeyMax(4096, KeyMode.Usual);
        var multiKeyMax = Env.KeyMax(4096, MDBX_db_flags.MDBX_DUPSORT);
        var valueMax = Env.ValueMax(4096, ValueMode.Single);
        var multiValueMax = Env.ValueMax(4096, ValueMode.Multi);
        var biggerPageKeyMax = Env.KeyMax(65536, KeyMode.Usual);

        await Assert.That(keyMax).IsGreaterThan(0);
        await Assert.That(multiKeyMax).IsLessThanOrEqualTo(keyMax);
        await Assert.That(multiValueMax).IsLessThan(valueMax);
        await Assert.That(biggerPageKeyMax).IsGreaterThan(keyMax);
    }

    [Test]
    public void KeyMax_ThrowsForInvalidPageSize()
    {
        Assert.Throws<ArgumentException>(() => Env.KeyMax(1000, KeyMode.Usual));
    }

    [Test]
    public async Task KeyMax_ValueMax_ForEnvironment_MatchWrites()
    {
        using var db = new TestDatabase();
        var keyMax = db.Env.KeyMax(KeyMode.Usual);
        var multiValueMax = db.Env.ValueMax(ValueMode.Multi);
        var pageSize = (nint)db.Env.GetStat().ms_psize;
        bool longestKeyWritten, tooLongKeyRejected, longestValueWritten, tooLongValueRejected;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("single");
            longestKeyWritten = !Throws(() => txn.Upsert(map, new byte[keyMax], "v"u8));
            tooLongKeyRejected = Throws(() => txn.Upsert(map, new byte[keyMax + 1], "v"u8));

            var multi = txn.CreateMap("multi", KeyMode.Usual, ValueMode.Multi);
            longestValueWritten = !Throws(() => txn.Upsert(multi, "k"u8, new byte[multiValueMax]));
            tooLongValueRejected = Throws(() => txn.Upsert(multi, "k"u8, new byte[multiValueMax + 1]));
        }

        await Assert.That(keyMax).IsEqualTo(Env.KeyMax(pageSize, KeyMode.Usual));
        await Assert.That(longestKeyWritten).IsTrue();
        await Assert.That(tooLongKeyRejected).IsTrue();
        await Assert.That(longestValueWritten).IsTrue();
        await Assert.That(tooLongValueRejected).IsTrue();
    }

    [Test]
    public async Task GetTreeDeepmask_ReflectsMultivalueLayout()
    {
        using var db = new TestDatabase();
        uint single, empty, oneValue, nestedTree;

        using (var txn = db.Write())
        {
            var plain = txn.CreateMap("single");
            txn.Upsert(plain, "a", "v"u8);
            single = txn.GetTreeDeepmask(plain);

            var multi = txn.CreateMap("multi", KeyMode.Usual, ValueMode.MultiSamelength);
            empty = txn.GetTreeDeepmask(multi);

            txn.Upsert(multi, "one", "vvvv"u8);
            oneValue = txn.GetTreeDeepmask(multi);

            // Enough values to need a nested tree instead of a nested page.
            txn.PutMultipleSamelength(multi, "many", Enumerable.Range(0, 5000).Select(i => (uint)i).ToArray(), PutMode.Upsert);
            nestedTree = txn.GetTreeDeepmask(multi);
        }

        await Assert.That(single).IsEqualTo(0u);
        await Assert.That(empty).IsEqualTo(0u);
        await Assert.That(oneValue).IsEqualTo(1u);
        await Assert.That(nestedTree & 1u).IsEqualTo(1u);
        await Assert.That(nestedTree & ~3u).IsNotEqualTo(0u);
    }

    private static bool Throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (MdbxException)
        {
            return true;
        }
    }
}
