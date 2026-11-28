using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

public class MapTests
{
    [Test]
    public async Task ClearMap_RemovesRecordsButKeepsTable()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b");
        bool found;

        using (var txn = db.Write())
        {
            txn.ClearMap(dbi);
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            // The handle stays valid, since the table still exists.
            found = txn.TryGet(dbi, Bytes("a"), out _);
        }

        await Assert.That(found).IsFalse();
        await Assert.That(TableNames(db)).Contains("table");
    }

    [Test]
    public async Task DropMap_RemovesTable()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");

        using (var txn = db.Write())
        {
            txn.DropMap(dbi);
            txn.Commit();
        }

        await Assert.That(TableNames(db)).DoesNotContain("table");
    }

    [Test]
    public async Task ClearMap_WithoutCommit_KeepsRecords()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        bool found;

        using (var txn = db.Write())
        {
            txn.ClearMap(dbi);
        }

        using (var txn = db.Read())
        {
            found = txn.TryGet(dbi, Bytes("a"), out _);
        }

        await Assert.That(found).IsTrue();
    }

    [Test]
    public async Task RenameMap_KeepsRecordsUnderNewName()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        string value;

        using (var txn = db.Write())
        {
            txn.RenameMap(dbi, "renamed");
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            value = Text(txn.Get(dbi, Bytes("a")));
        }

        var names = TableNames(db);

        await Assert.That(value).IsEqualTo("va");
        await Assert.That(names).Contains("renamed");
        await Assert.That(names).DoesNotContain("table");
    }

    [Test]
    public async Task TableNames_AreStoredAsUtf8()
    {
        using var db = new TestDatabase();
        MapHandle reopened;
        MapHandle original;

        using (var txn = db.Write())
        {
            original = txn.OpenMap("таблица", MDBX_db_flags.MDBX_CREATE);
            txn.RenameMap(original, "表-ñ");
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            reopened = txn.OpenMap("表-ñ", MDBX_db_flags.MDBX_DB_DEFAULTS);
        }

        // Names enumerated by the library are decoded as UTF-8.
        await Assert.That(TableNames(db)).Contains("表-ñ");
        await Assert.That(reopened).IsEqualTo(original);
    }

    [Test]
    public void RenameMap_ThrowsForReadOnlyTransaction()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");

        using var txn = db.Read();

        Assert.Throws<ApplicationException>(() => txn.RenameMap(dbi, "renamed"));
    }

    private static List<string> TableNames(TestDatabase db)
    {
        var names = new List<string>();

        using var txn = db.Read();
        txn.EnumerateTables((nint _, nint _, in MDBX_val name, MDBX_db_flags _, in MDBX_stat _, uint _) =>
        {
            names.Add(Text(name.AsSpan()));
            return 0;
        }, 0);

        return names;
    }
}
