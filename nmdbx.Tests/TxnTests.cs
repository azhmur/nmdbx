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
    public async Task Put_NoOverwrite_ThrowsForExistingKey()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");

        using var txn = db.Write();

        // A synchronous assertion, since the transaction must stay on the thread which started it.
        ApplicationException? error = null;
        try
        {
            txn.Put(dbi, Bytes("a"), Bytes("other"), MDBX_put_flags.MDBX_NOOVERWRITE);
        }
        catch (ApplicationException e)
        {
            error = e;
        }

        txn.Dispose();

        await Assert.That(error).IsNotNull();
    }

    [Test]
    public async Task GetStats_CountsEntries()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b", "c");
        MDBX_stat stats;

        using (var txn = db.Read())
        {
            stats = txn.GetStats();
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
