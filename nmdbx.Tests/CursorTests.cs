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
    public async Task MoveFirstNextLastPrevious_MoveOverItems()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("c", "a", "b");
        var items = new List<string>();

        using (var txn = db.Read())
        using (var cursor = txn.OpenCursor(dbi))
        {
            Add(cursor.MoveFirst(out var key, out _), key);
            Add(cursor.MoveNext(out key, out _), key);
            Add(cursor.Current(out key, out _), key);
            Add(cursor.MoveLast(out key, out _), key);
            Add(cursor.MoveNext(out key, out _), key);
            Add(cursor.MoveLast(out key, out _), key);
            Add(cursor.MovePrevious(out key, out _), key);
        }

        await Assert.That(string.Join(",", items)).IsEqualTo("a,b,b,c,-,c,b");

        void Add(bool found, ReadOnlySpan<byte> key) => items.Add(found ? Text(key) : "-");
    }

    [Test]
    public async Task ToKey_SeeksRelativeToExistingKey()
    {
        await Assert.That(Seek("d")).IsEqualTo("d,b,d,d,d,f");
    }

    [Test]
    public async Task ToKey_SeeksRelativeToMissingKey()
    {
        await Assert.That(Seek("c")).IsEqualTo("-,b,b,-,d,d");
    }

    [Test]
    public async Task ToKey_BeyondTheEnds_ReturnsFalse()
    {
        await Assert.That(Seek("a")).IsEqualTo("-,-,-,-,b,b");
        await Assert.That(Seek("g")).IsEqualTo("-,f,f,-,-,-");
    }

    [Test]
    public async Task ToMulti_MovesOverValuesAndKeys()
    {
        using var db = new TestDatabase();
        var items = new List<string>();
        uint dbi;

        using (var txn = db.Write())
        {
            dbi = txn.OpenDbi("dups", MDBX_db_flags.MDBX_CREATE | MDBX_db_flags.MDBX_DUPSORT);

            foreach (var (key, value) in new[] { ("a", "1"), ("a", "2"), ("a", "3"), ("b", "4"), ("b", "5") })
            {
                txn.Put(dbi, key, Bytes(value));
            }

            txn.Commit();
        }

        using (var txn = db.Read())
        using (var cursor = txn.OpenCursor(dbi))
        {
            Add(cursor.MoveFirst(out var key, out var value), value);
            Add(cursor.ToCurrentLastMulti(out key, out value), value);
            Add(cursor.ToCurrentPrevMulti(out key, out value), value);
            Add(cursor.ToCurrentFirstMulti(out key, out value), value);
            Add(cursor.ToCurrentNextMulti(out key, out value), value);
            Add(cursor.ToNextFirstMulti(out key, out value), value);
            Add(cursor.ToPreviousLastMulti(out key, out value), value);
        }

        await Assert.That(string.Join(",", items)).IsEqualTo("1,3,2,1,2,4,3");

        void Add(bool found, ReadOnlySpan<byte> value) => items.Add(found ? Text(value) : "-");
    }

    /// <summary>
    /// Results of ToKeyExact, ToKeyLesserThan, ToKeyLesserOrEqual, ToKeyEqual, ToKeyGreaterOrEqual
    /// and ToKeyGreaterThan in a table with the keys "b", "d" and "f". "-" means not found.
    /// </summary>
    private static string Seek(string searchKey)
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("b", "d", "f");
        var items = new List<string>();

        using (var txn = db.Read())
        using (var cursor = txn.OpenCursor(dbi))
        {
            Add(cursor.ToKeyExact(searchKey, out var key, out _), key);
            Add(cursor.ToKeyLesserThan(searchKey, out key, out _), key);
            Add(cursor.ToKeyLesserOrEqual(searchKey, out key, out _), key);
            Add(cursor.ToKeyEqual(searchKey, out key, out _), key);
            Add(cursor.ToKeyGreaterOrEqual(searchKey, out key, out _), key);
            Add(cursor.ToKeyGreaterThan(searchKey, out key, out _), key);
        }

        return string.Join(",", items);

        void Add(bool found, ReadOnlySpan<byte> key) => items.Add(found ? Text(key) : "-");
    }

    // The table has the values 1, 3 and 5 of the key "a", and the value 2 of the key "c".
    // The results are of LesserThan, LesserOrEqual, Equal, GreaterOrEqual and GreaterThan, "-" means not found.
    [Test]
    [Arguments("a", "3", "a1,a3,a3,a3,a5")]
    [Arguments("a", "4", "a3,a3,-,a5,a5")]
    [Arguments("a", "6", "a5,a5,-,-,-")]
    [Arguments("b", "0", "-,-,-,-,-")]
    public async Task ToExactKeyValue_SeeksValuesOfGivenKey(string searchKey, string searchValue, string expected)
    {
        using var db = new TestDatabase();
        var dbi = CreateDuplicates(db);
        var items = new List<string>();

        using (var txn = db.Read())
        using (var cursor = txn.OpenCursor(dbi))
        {
            var needle = Bytes(searchValue);

            Add(cursor.ToExactKeyValueLesserThan(searchKey, needle, out var key, out var value), key, value);
            Add(cursor.ToExactKeyValueLesserOrEqual(searchKey, needle, out key, out value), key, value);
            Add(cursor.ToExactKeyValueEqual(searchKey, needle, out key, out value), key, value);
            Add(cursor.ToExactKeyValueGreaterOrEqual(searchKey, needle, out key, out value), key, value);
            Add(cursor.ToExactKeyValueGreaterThan(searchKey, needle, out key, out value), key, value);
        }

        await Assert.That(string.Join(",", items)).IsEqualTo(expected);

        void Add(bool found, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value)
            => items.Add(found ? Text(key) + Text(value) : "-");
    }

    [Test]
    [Arguments("a", "3", "a1,a3,a3,a3,a3,a5")]
    [Arguments("a", "6", "a5,a5,-,-,c2,c2")]
    [Arguments("b", "0", "a5,a5,-,-,c2,c2")]
    [Arguments("c", "2", "a5,c2,c2,c2,c2,-")]
    public async Task ToPair_SeeksPairs(string searchKey, string searchValue, string expected)
    {
        using var db = new TestDatabase();
        var dbi = CreateDuplicates(db);
        var items = new List<string>();

        using (var txn = db.Read())
        using (var cursor = txn.OpenCursor(dbi))
        {
            var needle = Bytes(searchValue);

            Add(cursor.ToPairLesserThan(searchKey, needle, out var key, out var value), key, value);
            Add(cursor.ToPairLesserOrEqual(searchKey, needle, out key, out value), key, value);
            Add(cursor.ToPairEqual(searchKey, needle, out key, out value), key, value);
            Add(cursor.ToPairExact(searchKey, needle, out key, out value), key, value);
            Add(cursor.ToPairGreaterOrEqual(searchKey, needle, out key, out value), key, value);
            Add(cursor.ToPairGreaterThan(searchKey, needle, out key, out value), key, value);
        }

        await Assert.That(string.Join(",", items)).IsEqualTo(expected);

        void Add(bool found, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value)
            => items.Add(found ? Text(key) + Text(value) : "-");
    }

    private static uint CreateDuplicates(TestDatabase db)
    {
        using var txn = db.Write();
        var dbi = txn.OpenDbi("dups", MDBX_db_flags.MDBX_CREATE | MDBX_db_flags.MDBX_DUPSORT);

        foreach (var (key, value) in new[] { ("a", "1"), ("a", "3"), ("a", "5"), ("c", "2") })
        {
            txn.Put(dbi, key, Bytes(value));
        }

        txn.Commit();
        return dbi;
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
