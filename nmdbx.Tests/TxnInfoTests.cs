using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

public class TxnInfoTests
{
    [Test]
    public async Task Id_OfReaders_MatchesSnapshot()
    {
        using var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS);
        db.CreateTable("a");
        ulong first, second, fromInfo;

        using (var one = db.Read())
        using (var two = db.Read())
        {
            first = one.Id;
            second = two.Id;
            fromInfo = one.GetInfo().txn_id;
        }

        await Assert.That(first).IsEqualTo(db.Env.GetInfo().mi_recent_txnid);
        await Assert.That(second).IsEqualTo(first);
        await Assert.That(fromInfo).IsEqualTo(first);
    }

    [Test]
    public async Task Id_OfWriteTransaction_FollowsLastCommitted()
    {
        using var db = new TestDatabase();
        db.CreateTable("a");
        var committed = db.Env.GetInfo().mi_recent_txnid;
        ulong id;

        using (var txn = db.Write())
        {
            id = txn.Id;
        }

        await Assert.That(id).IsEqualTo(committed + 1);
    }

    [Test]
    public async Task GetInfo_OfReadTransaction_ReturnsSnapshotId()
    {
        using var db = new TestDatabase();
        db.CreateTable("a");
        MDBX_txn_info info;

        using (var txn = db.Read())
        {
            info = txn.GetInfo();
        }

        var envInfo = db.Env.GetInfo();

        await Assert.That(info.txn_id).IsEqualTo(envInfo.mi_recent_txnid);
        await Assert.That(info.txn_reader_lag).IsEqualTo(0UL);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GetInfo_ReturnsConsistentSpaceLimits(bool scanReadersTable)
    {
        using var db = new TestDatabase();
        db.CreateTable("a");
        MDBX_txn_info info;

        using (var txn = db.Read())
        {
            info = txn.GetInfo(scanReadersTable);
        }

        var geometry = db.Env.GetInfo().mi_geo;

        await Assert.That(info.txn_space_limit_soft).IsEqualTo(geometry.current);
        await Assert.That(info.txn_space_limit_hard).IsEqualTo(geometry.upper);
        await Assert.That(info.txn_space_used).IsBetween(1UL, info.txn_space_limit_soft);
    }

    [Test]
    public async Task GetInfo_OfReadTransaction_ReportsLag()
    {
        using var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS);
        var dbi = db.CreateTable();
        MDBX_txn_info info;

        using (var reader = db.Read())
        {
            for (var i = 0; i < 2; i++)
            {
                using var writer = db.Write();
                writer.Put(dbi, Bytes("key" + i), Bytes("value"));
                writer.Commit();
            }

            info = reader.GetInfo();
        }

        await Assert.That(info.txn_reader_lag).IsEqualTo(2UL);
    }

    [Test]
    public async Task GetInfo_OfWriteTransaction_ReportsDirtySpace()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        MDBX_txn_info before, after;

        using (var txn = db.Write())
        {
            before = txn.GetInfo();
            txn.Put(dbi, Bytes("a"), new byte[100_000]);
            after = txn.GetInfo();
        }

        await Assert.That(after.txn_id).IsEqualTo(before.txn_id);
        await Assert.That(after.txn_space_dirty).IsGreaterThanOrEqualTo(before.txn_space_dirty + 100_000);
        await Assert.That(after.txn_space_leftover).IsLessThan(before.txn_space_leftover);
    }
}
