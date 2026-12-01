using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

public class TxnTests
{
    [Test]
    public async Task Get_ReturnsCommittedValue()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        string value;

        using (var txn = db.Read())
        {
            value = Text(txn.Get(dbi, Bytes("a")));
        }

        await Assert.That(value).IsEqualTo("va");
    }

    [Test]
    public async Task TryGet_ReturnsFalseForMissingKey()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        bool found;

        using (var txn = db.Read())
        {
            found = txn.TryGet(dbi, Bytes("missing"), out _);
        }

        await Assert.That(found).IsFalse();
    }

    [Test]
    public async Task Dispose_WithoutCommit_DiscardsChanges()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        bool found;

        using (var txn = db.Write())
        {
            txn.Put(dbi, Bytes("a"), Bytes("va"));
        }

        using (var txn = db.Read())
        {
            found = txn.TryGet(dbi, Bytes("a"), out _);
        }

        await Assert.That(found).IsFalse();
    }

    [Test]
    public void Put_NoOverwrite_ThrowsForExistingKey()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");

        using var txn = db.Write();

        // A synchronous test, since the transaction must stay on the thread which started it.
        Assert.Throws<ApplicationException>(
            () => txn.Put(dbi, Bytes("a"), Bytes("other"), MDBX_put_flags.MDBX_NOOVERWRITE));
    }

    [Test]
    [Arguments(MDBX_put_flags.MDBX_RESERVE)]
    [Arguments(MDBX_put_flags.MDBX_MULTIPLE)]
    public void Put_RejectsFlagsThatRequireNativeValueDescriptors(MDBX_put_flags flags)
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();

        using var txn = db.Write();
        Assert.Throws<ArgumentException>(() => txn.Put(dbi, "a"u8, "value"u8, flags));
        Assert.Throws<ArgumentException>(() => txn.Put(dbi, "a", "value"u8, flags | MDBX_put_flags.MDBX_NOOVERWRITE));
    }

    [Test]
    public async Task OpenMap_WithoutArguments_OpensMainTable()
    {
        using var db = new TestDatabase();
        string value;

        using (var txn = db.Write())
        {
            txn.Insert(txn.OpenMap(), "a", Bytes("va"));
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            value = Text(txn.Get(txn.OpenMap(name: null), "a"));
        }

        await Assert.That(value).IsEqualTo("va");
    }

    [Test]
    public async Task Insert_AddsNewKey()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        string value;

        using (var txn = db.Write())
        {
            txn.Insert(dbi, "a", Bytes("va"));
            value = Text(txn.Get(dbi, Bytes("a")));
        }

        await Assert.That(value).IsEqualTo("va");
    }

    [Test]
    public void Insert_ThrowsForExistingKey()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");

        using var txn = db.Write();

        Assert.Throws<ApplicationException>(() => txn.Insert(dbi, Bytes("a"), Bytes("other")));
    }

    [Test]
    public async Task Erase_RemovesKey()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b");
        bool foundA;
        bool foundB;

        using (var txn = db.Write())
        {
            txn.Erase(dbi, Bytes("a"));
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            foundA = txn.TryGet(dbi, Bytes("a"), out _);
            foundB = txn.TryGet(dbi, Bytes("b"), out _);
        }

        await Assert.That(foundA).IsFalse();
        await Assert.That(foundB).IsTrue();
    }

    [Test]
    public async Task Erase_WithValue_RemovesMatchingPair()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b");
        bool foundA;
        bool foundB;

        using (var txn = db.Write())
        {
            txn.Erase(dbi, Bytes("a"), Bytes("va"));
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            foundA = txn.TryGet(dbi, Bytes("a"), out _);
            foundB = txn.TryGet(dbi, Bytes("b"), out _);
        }

        await Assert.That(foundA).IsFalse();
        await Assert.That(foundB).IsTrue();
    }

    [Test]
    [Arguments(MDBX_put_flags.MDBX_RESERVE)]
    [Arguments(MDBX_put_flags.MDBX_MULTIPLE)]
    public void Replace_RejectsFlagsThatRequireNativeValueDescriptors(MDBX_put_flags flags)
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");

        using var txn = db.Write();
        Assert.Throws<ArgumentException>(() => txn.Replace(dbi, "a"u8, "value"u8, flags));
    }

    [Test]
    public async Task Replace_UpdatesExistingValue()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        string value;

        using (var txn = db.Write())
        {
            txn.Replace(dbi, Bytes("a"), Bytes("new-value"));
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            value = Text(txn.Get(dbi, Bytes("a")));
        }

        await Assert.That(value).IsEqualTo("new-value");
    }

    [Test]
    public async Task Replace_InsertsMissingValue()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();

        using (var txn = db.Write())
        {
            txn.Replace(dbi, Bytes("a"), Bytes("new-value"));
            txn.Commit();
        }

        using var read = db.Read();
        await Assert.That(Text(read.Get(dbi, Bytes("a")))).IsEqualTo("new-value");
    }

    [Test]
    public async Task Replace_HandlesValueWrittenEarlierInTransaction()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();

        using (var txn = db.Write())
        {
            txn.Put(dbi, Bytes("a"), Bytes("a-long-value-written-in-this-transaction"));
            txn.Replace(dbi, Bytes("a"), Bytes("new"));
            txn.Commit();
        }

        using var read = db.Read();
        await Assert.That(Text(read.Get(dbi, Bytes("a")))).IsEqualTo("new");
    }

    [Test]
    public async Task CharSpanKeys_AreEncodedAsUtf8()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        const string key = "ключ-表";
        bool found;
        string value;
        string cachedValue;

        using (var txn = db.Write())
        {
            txn.Put(dbi, key.AsSpan(), Bytes("initial"));
            txn.Replace(dbi, key.AsSpan(), Bytes("updated"));
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            value = Text(txn.Get(dbi, Bytes("ключ-表")));
            found = txn.TryGet(dbi, key.AsSpan(), out _);
            var cacheEntry = default(MDBX_cache_entry);
            cachedValue = Text(txn.GetCached(dbi, key.AsSpan(), ref cacheEntry));
        }

        await Assert.That(value).IsEqualTo("updated");
        await Assert.That(cachedValue).IsEqualTo("updated");
        await Assert.That(found).IsTrue();

        using (var txn = db.Write())
        {
            txn.Erase(dbi, key.AsSpan());
            txn.Commit();
        }

        using var read = db.Read();
        await Assert.That(read.TryGet(dbi, key.AsSpan(), out _)).IsFalse();
    }

    [Test]
    public async Task GetStat_CountsEntries()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b", "c");
        MDBX_stat stats;

        using (var txn = db.Read())
        {
            stats = db.Env.GetStat(txn);
        }

        // Statistics of the whole environment: three records and the record of the table itself.
        await Assert.That(stats.ms_entries).IsEqualTo(4UL);
        await Assert.That(stats.ms_depth).IsGreaterThan(0u);
    }

    [Test]
    public async Task EnumerateTables_ListsNamedTables()
    {
        using var db = new TestDatabase();
        db.CreateTable("a");
        var names = new List<string>();

        using (var txn = db.Read())
        {
            txn.EnumerateTables((nint _, nint _, in MDBX_val name, MDBX_db_flags _, in MDBX_stat _, uint _) =>
            {
                names.Add(Text(name.AsSpan()));
                return 0;
            }, 0);
        }

        await Assert.That(names).Contains("table");
    }
}
