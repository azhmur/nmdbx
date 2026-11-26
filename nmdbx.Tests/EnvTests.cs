using TUnit.Core.Enums;

namespace libmdbx.Tests;

public class EnvTests
{
    [Test]
    public async Task Open_CreatesDatabaseFile()
    {
        using var db = new TestDatabase();

        await Assert.That(File.Exists(db.Path)).IsTrue();
    }

    [Test]
    public async Task GetInfo_ReturnsPageSizes()
    {
        using var db = new TestDatabase();

        var info = db.Env.GetInfo();

        await Assert.That(info.mi_sys_pagesize).IsEqualTo((uint)Environment.SystemPageSize);
        await Assert.That(info.mi_dxb_pagesize).IsBetween((uint)Native.mdbx_limits_pgsize_min(), (uint)Native.mdbx_limits_pgsize_max());
    }

    [Test]
    public async Task GetInfo_ReturnsConsistentGeometry()
    {
        using var db = new TestDatabase();

        var info = db.Env.GetInfo();

        await Assert.That(info.mi_geo.current).IsBetween(info.mi_geo.lower, info.mi_geo.upper);
        await Assert.That(info.mi_dxb_fsize).IsEqualTo((ulong)new FileInfo(db.Path).Length);
        await Assert.That((UInt128)info.mi_dxbid).IsNotEqualTo(UInt128.Zero);
    }

    [Test]
    public async Task GetInfo_AfterCommit_AdvancesTransactionId()
    {
        using var db = new TestDatabase();
        var before = db.Env.GetInfo();

        db.CreateTable("a");
        var after = db.Env.GetInfo();

        await Assert.That(after.mi_recent_txnid).IsEqualTo(before.mi_recent_txnid + 1);
        await Assert.That(after.mi_last_pgno).IsGreaterThan(before.mi_last_pgno);
    }

    [Test]
    public async Task GetStats_OfNewDatabase_HasNoEntries()
    {
        using var db = new TestDatabase();

        var stats = db.Env.GetStats();

        await Assert.That(stats.ms_entries).IsEqualTo(0UL);
        await Assert.That(stats.ms_psize).IsEqualTo(db.Env.GetInfo().mi_dxb_pagesize);
    }

    [Test]
    public Task Delete_JustDelete_RemovesDatabaseFile()
        => AssertDeleteRemovesDatabaseFile(MDBX_env_delete_mode.MDBX_ENV_JUST_DELETE);

    // On Windows these modes fail with "Access is denied": mdbx_env_deleteW appears to remove
    // the database files while still holding its own handles to them.
    [Test]
    [ExcludeOn(OS.Windows)]
    [Arguments(MDBX_env_delete_mode.MDBX_ENV_ENSURE_UNUSED)]
    [Arguments(MDBX_env_delete_mode.MDBX_ENV_WAIT_FOR_UNUSED)]
    public Task Delete_ChecksUsage_RemovesDatabaseFile(MDBX_env_delete_mode mode)
        => AssertDeleteRemovesDatabaseFile(mode);

    private static async Task AssertDeleteRemovesDatabaseFile(MDBX_env_delete_mode mode)
    {
        using var db = new TestDatabase();
        db.Env.Dispose();

        Env.Delete(db.Path, mode);

        await Assert.That(File.Exists(db.Path)).IsFalse();
    }
}
