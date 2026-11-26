using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

public class IntegerKeyTests
{
    [Test]
    public async Task Txn_UInt32Keys_PutAndGet()
    {
        using var db = new TestDatabase();
        string value, found;
        bool missing;

        using (var txn = db.Write())
        {
            var dbi = OpenTable(txn);
            txn.Put(dbi, 42u, Bytes("answer"));
            value = Text(txn.Get(dbi, 42u));
            txn.TryGet(dbi, 42u, out var bytes);
            found = Text(bytes);
            missing = !txn.TryGet(dbi, 43u, out _);
        }

        await Assert.That(value).IsEqualTo("answer");
        await Assert.That(found).IsEqualTo("answer");
        await Assert.That(missing).IsTrue();
    }

    [Test]
    public async Task Txn_UInt64Keys_PutAndGet()
    {
        using var db = new TestDatabase();
        string value, found;
        bool missing;

        using (var txn = db.Write())
        {
            var dbi = OpenTable(txn);
            txn.Put(dbi, ulong.MaxValue, Bytes("max"));
            value = Text(txn.Get(dbi, ulong.MaxValue));
            txn.TryGet(dbi, ulong.MaxValue, out var bytes);
            found = Text(bytes);
            missing = !txn.TryGet(dbi, 1UL, out _);
        }

        await Assert.That(value).IsEqualTo("max");
        await Assert.That(found).IsEqualTo("max");
        await Assert.That(missing).IsTrue();
    }

    [Test]
    public async Task Cursor_UInt32Keys_IteratesInNumericOrder()
    {
        using var db = new TestDatabase();
        var keys = new List<uint>();

        using (var txn = db.Write())
        {
            var dbi = OpenTable(txn);
            using var cursor = txn.OpenCursor(dbi);

            foreach (var key in new uint[] { 70_000, 2, uint.MaxValue, 256, 1 })
            {
                cursor.Put(key, Bytes("v"));
            }

            // A new cursor, since the one used for putting is already positioned.
            using var reader = txn.OpenCursor(dbi);
            while (reader.TryGet(MDBX_cursor_op.MDBX_NEXT, out var key, out _))
            {
                keys.Add(BitConverter.ToUInt32(key));
            }
        }

        await Assert.That(string.Join(",", keys)).IsEqualTo($"1,2,256,70000,{uint.MaxValue}");
    }

    [Test]
    [Arguments(MDBX_cursor_op.MDBX_SET, 20UL, true)]
    [Arguments(MDBX_cursor_op.MDBX_SET_KEY, 20UL, true)]
    [Arguments(MDBX_cursor_op.MDBX_SET_RANGE, 11UL, true)]
    [Arguments(MDBX_cursor_op.MDBX_SET_LOWERBOUND, 11UL, false)]
    public async Task Cursor_UInt64Keys_Lookup(MDBX_cursor_op op, ulong searchKey, bool expectedExact)
    {
        using var db = new TestDatabase();
        bool found, exact;
        ulong foundKey, currentKey;
        string foundValue;

        using (var txn = db.Write())
        {
            var dbi = OpenTable(txn);
            txn.Put(dbi, 10UL, Bytes("ten"));
            txn.Put(dbi, 20UL, Bytes("twenty"));
            using var cursor = txn.OpenCursor(dbi);

            found = cursor.TryGet(op, searchKey, default, out foundKey, out var value, out exact);
            foundValue = Text(value);
            cursor.TryGet(MDBX_cursor_op.MDBX_GET_CURRENT, out var current, out _);
            currentKey = BitConverter.ToUInt64(current);
        }

        await Assert.That(found).IsTrue();
        await Assert.That(exact).IsEqualTo(expectedExact);
        await Assert.That(foundKey).IsEqualTo(20UL);
        await Assert.That(currentKey).IsEqualTo(20UL);
        await Assert.That(foundValue).IsEqualTo("twenty");
    }

    [Test]
    public async Task Cursor_UInt32Lookup_ReturnsFalseForMissingKey()
    {
        using var db = new TestDatabase();
        bool found;

        using (var txn = db.Write())
        {
            var dbi = OpenTable(txn);
            using var cursor = txn.OpenCursor(dbi);
            cursor.Put(1u, Bytes("one"));

            found = cursor.TryGet(MDBX_cursor_op.MDBX_SET, 2u, default, out _, out _, out _);
        }

        await Assert.That(found).IsFalse();
    }

    [Test]
    public async Task Txn_DoubleKeys_AreOrdered()
    {
        using var db = new TestDatabase();
        var values = new List<string>();

        using (var txn = db.Write())
        {
            var dbi = OpenTable(txn);

            foreach (var number in new[] { 2.5, -10, 0 })
            {
                txn.Put(dbi, Keys.FromDouble(number), Bytes($"{number:F0}"));
            }

            using var cursor = txn.OpenCursor(dbi);
            while (cursor.TryGet(MDBX_cursor_op.MDBX_NEXT, out _, out var value))
            {
                values.Add(Text(value));
            }
        }

        await Assert.That(string.Join(",", values)).IsEqualTo("-10,0,2");
    }

    private static uint OpenTable(Txn txn)
        => txn.OpenDbi("integers", MDBX_db_flags.MDBX_INTEGERKEY | MDBX_db_flags.MDBX_CREATE);
}
