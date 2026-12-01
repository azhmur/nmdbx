using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

/// <summary>Map flags, sequences, canary, native comparators, range estimates, binary map names and extract.</summary>
public class MapOperationsTests
{
    [Test]
    public async Task GetMapFlags_ReturnsModesAndState()
    {
        using var db = new TestDatabase();
        MapInfo created, reopened;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("multi", KeyMode.Ordinal, ValueMode.MultiSamelength);
            created = txn.GetMapFlags(map);
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            reopened = txn.GetMapFlags(txn.OpenMapAccede("multi"));
        }

        await Assert.That(created.KeyMode).IsEqualTo(KeyMode.Ordinal);
        await Assert.That(created.ValueMode).IsEqualTo(ValueMode.MultiSamelength);
        await Assert.That(created.State.HasFlag(MDBX_dbi_state.MDBX_DBI_CREAT)).IsTrue();
        await Assert.That(reopened.ValueMode).IsEqualTo(ValueMode.MultiSamelength);
        await Assert.That(reopened.State.HasFlag(MDBX_dbi_state.MDBX_DBI_CREAT)).IsFalse();
    }

    [Test]
    public async Task Sequence_AllocatesAndPersists()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        ulong first, second, current, afterAbort;

        using (var txn = db.Write())
        {
            first = txn.Sequence(dbi, 10);
            second = txn.Sequence(dbi, 5);
            txn.Commit();
        }

        using (var txn = db.Write())
        {
            txn.Sequence(dbi, 100);
            // Aborted by the dispose.
        }

        using (var txn = db.Read())
        {
            current = txn.Sequence(dbi);
            afterAbort = current;
        }

        await Assert.That(first).IsEqualTo(0ul);
        await Assert.That(second).IsEqualTo(10ul);
        await Assert.That(afterAbort).IsEqualTo(15ul);
    }

    [Test]
    public void Sequence_ThrowsOnOverflow()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();

        using var txn = db.Write();
        txn.Sequence(dbi, ulong.MaxValue);
        Assert.Throws<OverflowException>(() => txn.Sequence(dbi, 1));
    }

    [Test]
    public async Task Canary_IsStoredWithTxnNumber()
    {
        using var db = new TestDatabase();
        ulong txnId;
        MDBX_canary canary;

        using (var txn = db.Write())
        {
            txnId = txn.Id;
            txn.PutCanary(new MDBX_canary(1, 2, 3, 999));
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            canary = txn.GetCanary();
        }

        await Assert.That(canary).IsEqualTo(new MDBX_canary(1, 2, 3, txnId));
    }

    [Test]
    public async Task CompareKeys_UsesMapOrder()
    {
        using var db = new TestDatabase();
        int usual, reverse, ordinal, values;

        using (var txn = db.Write())
        {
            usual = txn.CompareKeys(txn.CreateMap("usual"), "ab"u8, "b"u8);
            reverse = txn.CompareKeys(txn.CreateMap("reverse", KeyMode.Reverse), "ab"u8, "b"u8);

            // 256 and 1 in little-endian: bytewise 256 goes first, numerically 1 does.
            var ordinalMap = txn.CreateMap("ordinal", KeyMode.Ordinal);
            ordinal = txn.CompareKeys(ordinalMap, BitConverter.GetBytes(256u), BitConverter.GetBytes(1u));

            values = txn.CompareValues(txn.CreateMap("multi", KeyMode.Usual, ValueMode.MultiReverse), "ab"u8, "b"u8);
        }

        await Assert.That(usual).IsLessThan(0);
        await Assert.That(reverse).IsGreaterThan(0); // Compared from the end: "b" == "b", then "ab" is longer.
        await Assert.That(ordinal).IsGreaterThan(0);
        await Assert.That(values).IsGreaterThan(0);
    }

    [Test]
    public async Task Estimate_CountsRanges()
    {
        using var db = new TestDatabase();
        long all, fromFirst, toLast, between, reversed, cursorEstimate;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("numbers", KeyMode.Ordinal);

            for (var i = 0u; i < 100; i++)
            {
                txn.Upsert(map, i, "v"u8);
            }

            all = txn.Estimate(map, BitConverter.GetBytes(0u), BitConverter.GetBytes(99u));
            fromFirst = txn.EstimateFromFirst(map, BitConverter.GetBytes(50u));
            toLast = txn.EstimateToLast(map, BitConverter.GetBytes(90u));
            between = txn.Estimate(map, BitConverter.GetBytes(10u), BitConverter.GetBytes(20u));
            reversed = txn.Estimate(map, BitConverter.GetBytes(20u), BitConverter.GetBytes(10u));

            using var cursor = txn.OpenCursor(map);
            cursor.ToFirst(out _, out _);
            cursorEstimate = cursor.Estimate(BitConverter.GetBytes(30u));
        }

        // A small map fits in one page, so the estimates are exact.
        await Assert.That(all).IsEqualTo(99);
        await Assert.That(fromFirst).IsEqualTo(50);
        await Assert.That(toLast).IsEqualTo(9);
        await Assert.That(between).IsEqualTo(10);
        await Assert.That(reversed).IsEqualTo(-10);
        await Assert.That(cursorEstimate).IsEqualTo(30);
    }

    [Test]
    public async Task Estimate_Multivalue()
    {
        using var db = new TestDatabase();
        long between, cursorEstimate;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("multi", KeyMode.Usual, ValueMode.Multi);

            // Enough values for a nested tree, since the values in a nested page are not counted.
            for (var i = 0; i < 1000; i++)
            {
                txn.Upsert(map, "k", Bytes($"{i:D4}"));
            }

            between = txn.Estimate(map, "k"u8, "0100"u8, "k"u8, "0300"u8);

            using var cursor = txn.OpenCursor(map);
            cursor.ToFirst(out _, out _);
            cursorEstimate = cursor.Estimate("k"u8, "0500"u8);
        }

        // libmdbx 0.15.0 estimates within the values of one key inaccurately: mdbx_estimate_distance() diffs nested
        // cursors in the opposite order to the outer ones, so the sign is inverted, and the range by pairs gives 0.
        // The C++ API behaves the same, so only check that the calls work and the magnitude from the cursor.
        await Assert.That(between).IsGreaterThanOrEqualTo(0);
        await Assert.That(Math.Abs(cursorEstimate)).IsEqualTo(500);
    }

    [Test]
    public async Task BinaryMapNames_OpenAndRename()
    {
        using var db = new TestDatabase();
        byte[] name = [0xFF, 0x00, 0x01];
        byte[] newName = [0xFE, 0x02];
        string value;
        bool oldNameGone;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap(name);
            txn.Upsert(map, "k", "v"u8);
            txn.RenameMap(map, newName);
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            value = Text(txn.Get(txn.OpenMap(newName), "k"));
            oldNameGone = Throws(() => txn.OpenMapAccede(name));
        }

        await Assert.That(value).IsEqualTo("v");
        await Assert.That(oldNameGone).IsTrue();
    }

    [Test]
    public async Task Extract_RemovesAndReturnsValue()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b");
        string extracted;
        bool stillThere, missingFound;

        using (var txn = db.Write())
        {
            extracted = Text(txn.Extract(dbi, "a"));
            stillThere = txn.TryGet(dbi, "a", out _);
            missingFound = txn.TryExtract(dbi, "missing", out _);
            txn.Commit();
        }

        await Assert.That(extracted).IsEqualTo("va");
        await Assert.That(stillThere).IsFalse();
        await Assert.That(missingFound).IsFalse();
    }

    [Test]
    public void Extract_ThrowsForMissingKeyAndMultipleValues()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();

        using var txn = db.Write();
        Assert.Throws<NotFoundException>(() => txn.Extract(dbi, "missing"));

        var multi = txn.CreateMap("multi", KeyMode.Usual, ValueMode.Multi);
        txn.Upsert(multi, "k", "1"u8);
        txn.Upsert(multi, "k", "2"u8);
        Assert.Throws<MultivalueException>(() => txn.Extract(multi, "k"));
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
