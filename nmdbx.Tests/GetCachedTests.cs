using System.Runtime.CompilerServices;
using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

public class GetCachedTests
{
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TryGetCached_FillsEntryThenHits(bool singleThreaded)
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b");
        var entry = default(MDBX_cache_entry);
        string first, second;
        MDBX_cache_status firstStatus, secondStatus;

        using (var txn = db.Read())
        {
            txn.TryGetCached(dbi, Bytes("a"), ref entry, out var value, out firstStatus, singleThreaded);
            first = Text(value);

            txn.TryGetCached(dbi, Bytes("a"), ref entry, out value, out secondStatus, singleThreaded);
            second = Text(value);
        }

        await Assert.That(first).IsEqualTo("va");
        await Assert.That(firstStatus).IsEqualTo(MDBX_cache_status.MDBX_CACHE_REFRESHED);
        await Assert.That(second).IsEqualTo("va");
        await Assert.That(secondStatus).IsEqualTo(MDBX_cache_status.MDBX_CACHE_HIT);
        await Assert.That(entry.offset).IsNotEqualTo(0u);
        await Assert.That(entry.length).IsEqualTo(2u);
    }

    [Test]
    public async Task TryGetCached_ConfirmsEntryAfterUnrelatedCommit()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        var entry = default(MDBX_cache_entry);
        MDBX_cache_status status;
        string value;

        using (var txn = db.Read())
        {
            txn.TryGetCached(dbi, Bytes("a"), ref entry, out _, out _);
        }

        // A commit which doesn't touch the table of the cached key.
        using (var txn = db.Write())
        {
            var other = txn.OpenMap("other", MDBX_db_flags.MDBX_CREATE);
            txn.Put(other, Bytes("x"), Bytes("vx"));
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            txn.TryGetCached(dbi, Bytes("a"), ref entry, out var data, out status);
            value = Text(data);
        }

        await Assert.That(value).IsEqualTo("va");
        await Assert.That(status).IsEqualTo(MDBX_cache_status.MDBX_CACHE_CONFIRMED);
    }

    [Test]
    public async Task TryGetCached_RefreshesEntryAfterValueChanged()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        var entry = default(MDBX_cache_entry);
        MDBX_cache_status status;
        string value;

        using (var txn = db.Read())
        {
            txn.TryGetCached(dbi, Bytes("a"), ref entry, out _, out _);
        }

        using (var txn = db.Write())
        {
            txn.Put(dbi, Bytes("a"), Bytes("changed"));
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            txn.TryGetCached(dbi, Bytes("a"), ref entry, out var data, out status);
            value = Text(data);
        }

        await Assert.That(value).IsEqualTo("changed");
        await Assert.That(status).IsEqualTo(MDBX_cache_status.MDBX_CACHE_REFRESHED);
    }

    [Test]
    public async Task TryGetCached_ReportsDirtyValueInWriteTransaction()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        var entry = default(MDBX_cache_entry);
        MDBX_cache_status status;
        string value;

        using (var txn = db.Write())
        {
            txn.Put(dbi, Bytes("a"), Bytes("uncommitted"));
            txn.TryGetCached(dbi, Bytes("a"), ref entry, out var data, out status);
            value = Text(data);
        }

        await Assert.That(value).IsEqualTo("uncommitted");
        await Assert.That(status).IsEqualTo(MDBX_cache_status.MDBX_CACHE_DIRTY);

        // The uncommitted value must not get into the cache.
        await Assert.That(entry.offset).IsEqualTo(0u);
    }

    [Test]
    public async Task TryGetCached_ReturnsFalseForMissingKey()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        var entry = default(MDBX_cache_entry);
        bool first, second;
        MDBX_cache_status secondStatus;

        using (var txn = db.Read())
        {
            first = txn.TryGetCached(dbi, Bytes("missing"), ref entry, out _, out _);
            second = txn.TryGetCached(dbi, Bytes("missing"), ref entry, out _, out secondStatus);
        }

        // The absence of a key is cached too.
        await Assert.That(first).IsFalse();
        await Assert.That(second).IsFalse();
        await Assert.That(secondStatus).IsEqualTo(MDBX_cache_status.MDBX_CACHE_HIT);
    }

    [Test]
    public void GetCached_ThrowsForMissingKey()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        var entry = default(MDBX_cache_entry);

        using var txn = db.Read();

        Assert.Throws<ApplicationException>(() => txn.GetCached(dbi, Bytes("missing"), ref entry));
    }

    [Test]
    public async Task GetCached_ReturnsValue()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        var entry = default(MDBX_cache_entry);
        string value;

        using (var txn = db.Read())
        {
            value = Text(txn.GetCached(dbi, Bytes("a"), ref entry));
        }

        await Assert.That(value).IsEqualTo("va");
    }
}
