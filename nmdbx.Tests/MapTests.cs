using static nmdbx.Tests.TestDatabase;

namespace nmdbx.Tests;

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

    // A read-only transaction opens a map that isn't in its snapshot, while another transaction has a handle for its
    // name. libmdbx mishandles it (https://github.com/Mithril-mine/libmdbx/issues/381), so OpenMap doesn't pass it on:
    // - v0.15.0 returns the handle, which fails with MDBX_BAD_DBI in the reader: what nmdbx.CtLogs hit. With other
    //   flags than the map's, it returns MDBX_INCOMPATIBLE and closes the handle for the environment, so the other
    //   transactions using it fail with MDBX_BAD_DBI.
    // - later versions return MDBX_NOTFOUND, but close the handle with any flags, the writer's too.

    [Test]
    public async Task OpenMap_WhileAWriterCreatesTheMap_IsNotFound_AndTheWriterGoesOn()
    {
        using var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS);
        db.CreateTable("a");
        bool found;

        using (var older = db.Read())
        {
            using (var writer = db.Write())
            {
                var map = writer.CreateMap("late");
                writer.Put(map, "k1", Bytes("v1"));

                Assert.Throws<NotFoundException>(() => older.OpenMap("late"));
                Assert.Throws<NotFoundException>(() => older.OpenMap(Bytes("late")));

                writer.Put(map, "k2", Bytes("v2"));
                writer.Commit();
            }

            using var newer = db.Read();
            found = newer.TryGet(newer.OpenMap("late"), Bytes("k2"), out _);
        }

        await Assert.That(found).IsTrue();
    }

    [Test]
    public async Task OpenMap_OfAMapNewerThanTheSnapshot_IsNotFound_AndNewerReadersGoOn()
    {
        using var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS);
        db.CreateTable("a");
        bool found;

        using (var older = db.Read())
        {
            using (var writer = db.Write())
            {
                writer.Put(writer.CreateMap("late"), "k", Bytes("v"));
                writer.Commit();
            }

            using var newer = db.Read();
            var map = newer.OpenMap("late");

            Assert.Throws<NotFoundException>(() => older.OpenMap("late"));
            Assert.Throws<NotFoundException>(() => older.OpenMapAccede("late"));

            found = newer.TryGet(map, Bytes("k"), out _);
        }

        await Assert.That(found).IsTrue();
    }

    [Test]
    public async Task OpenMap_OfAMapNewerThanTheSnapshot_WithOtherModes_IsNotFound_AndNewerReadersGoOn()
    {
        using var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS);
        db.CreateTable("a");
        bool found;

        using (var older = db.Read())
        {
            using (var writer = db.Write())
            {
                writer.Put(writer.CreateMap("late"), "k", Bytes("v"));
                writer.Commit();
            }

            using var newer = db.Read();
            var map = newer.OpenMap("late");

            // Rather than an IncompatibleOperationException, as the map doesn't exist for this transaction.
            Assert.Throws<NotFoundException>(() => older.OpenMap("late", KeyMode.Ordinal));

            found = newer.TryGet(map, Bytes("k"), out _);
        }

        await Assert.That(found).IsTrue();
    }

    [Test]
    public async Task HasMap_SeesTheMapsOfTheSnapshot_AndOfItsOwnTransaction()
    {
        using var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS);
        db.CreateTable("a");
        bool olderHas, writerHas, newerHas, missing;

        using (var older = db.Read())
        {
            using (var writer = db.Write())
            {
                writer.CreateMap("late");
                writerHas = writer.HasMap("late");
                writer.Commit();
            }

            olderHas = older.HasMap("late");
            using var newer = db.Read();
            newerHas = newer.HasMap(Bytes("late"));
            missing = newer.HasMap("other");
        }

        await Assert.That(writerHas).IsTrue();
        await Assert.That(olderHas).IsFalse();
        await Assert.That(newerHas).IsTrue();
        await Assert.That(missing).IsFalse();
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
