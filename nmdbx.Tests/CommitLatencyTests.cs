using System.Runtime.CompilerServices;
using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

public class CommitLatencyTests
{
    [Test]
    public async Task Commit_WithLatency_SavesChanges()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        MDBX_commit_latency latency;
        string value;

        using (var txn = db.Write())
        {
            txn.Put(dbi, Bytes("a"), new byte[1_000_000]);
            txn.Put(dbi, Bytes("b"), Bytes("vb"));
            txn.Commit(out latency);
        }

        using (var txn = db.Read())
        {
            value = Text(txn.Get(dbi, Bytes("b")));
        }

        await Assert.That(value).IsEqualTo("vb");
        await Assert.That(latency.whole).IsGreaterThan(0u);
        await Assert.That(latency.whole).IsGreaterThanOrEqualTo(latency.write);
        await Assert.That(latency.whole).IsGreaterThanOrEqualTo(latency.sync);
    }

    [Test]
    public void Commit_WithLatency_ClosesTransaction()
    {
        using var db = new TestDatabase();
        var txn = db.Write();

        txn.Commit(out _);

        Assert.Throws<ObjectDisposedException>(() => txn.Commit(out _));
    }
}
