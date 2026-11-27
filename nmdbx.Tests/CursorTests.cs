using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

public class CursorTests
{
    [Test]
    public async Task TryGet_OnEmptyTable_ReturnsFalse()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        bool found;

        using (var txn = db.Read())
        using (var cursor = txn.OpenCursor(dbi))
        {
            found = cursor.TryGet(MDBX_cursor_op.MDBX_FIRST, out _, out _);
        }

        await Assert.That(found).IsFalse();
    }

    [Test]
    public async Task TryGet_Next_IteratesInKeyOrder()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("c", "a", "b");
        var items = new List<string>();

        using (var txn = db.Read())
        using (var cursor = txn.OpenCursor(dbi))
        {
            while (cursor.TryGet(MDBX_cursor_op.MDBX_NEXT, out var key, out var value))
            {
                items.Add($"{Text(key)}={Text(value)}");
            }
        }

        await Assert.That(string.Join(",", items)).IsEqualTo("a=va,b=vb,c=vc");
    }

    [Test]
    [Arguments(MDBX_cursor_op.MDBX_SET, "d", true)]
    [Arguments(MDBX_cursor_op.MDBX_SET_KEY, "d", true)]
    [Arguments(MDBX_cursor_op.MDBX_SET_RANGE, "c", true)]
    [Arguments(MDBX_cursor_op.MDBX_SET_LOWERBOUND, "c", false)]
    [Arguments(MDBX_cursor_op.MDBX_SET_LOWERBOUND, "d", true)]
    public async Task TryGet_Lookup_PositionsAtKey(MDBX_cursor_op op, string searchKey, bool expectedExact)
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("b", "d", "f");
        bool found, exact;
        string item;

        using (var txn = db.Read())
        using (var cursor = txn.OpenCursor(dbi))
        {
            found = cursor.TryGet(op, Bytes(searchKey), default, out var key, out var value, out exact);
            item = $"{Text(key)}={Text(value)}";
        }

        await Assert.That(found).IsTrue();
        await Assert.That(exact).IsEqualTo(expectedExact);
        await Assert.That(item).IsEqualTo("d=vd");
    }

    [Test]
    public async Task PutCountDelete_ModifyTable()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        nuint count;
        bool foundAfterDelete;

        using (var txn = db.Write())
        using (var cursor = txn.OpenCursor(dbi))
        {
            cursor.Put(Bytes("a"), Bytes("va"));
            count = cursor.Count();
            cursor.Delete();
            foundAfterDelete = txn.TryGet(dbi, Bytes("a"), out _);
        }

        await Assert.That(count).IsEqualTo((nuint)1);
        await Assert.That(foundAfterDelete).IsFalse();
    }

    [Test]
    public async Task CharSpanKeys_AreEncodedAsUtf8()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        string item;

        using (var txn = db.Write())
        using (var cursor = txn.OpenCursor(dbi))
        {
            cursor.Put("ключ".AsSpan(), Bytes("value"));
            txn.Commit();
        }

        using (var txn = db.Read())
        using (var cursor = txn.OpenCursor(dbi))
        {
            var found = cursor.TryGet(MDBX_cursor_op.MDBX_SET, "ключ".AsSpan(), default,
                out var key, out var value, out var exact);
            item = $"{Text(key)}={Text(value)}:{exact}:{found}";
        }

        await Assert.That(item).IsEqualTo("ключ=value:True:True");
    }

    [Test]
    public async Task Renew_AllowsReuseInNewTransaction()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        string found;

        var first = db.Read();
        using (var cursor = first.OpenCursor(dbi))
        {
            first.Dispose();

            using var second = db.Read();
            cursor.Renew(second);
            cursor.TryGet(MDBX_cursor_op.MDBX_FIRST, out var key, out _);
            found = Text(key);
        }

        await Assert.That(found).IsEqualTo("a");
    }
}
