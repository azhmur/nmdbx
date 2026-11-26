using System.Runtime.InteropServices;
using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

public class TxnCommitFailureTests
{
    // Marks the transaction as failed, so the following commit aborts it. Not wrapped by the library yet.
    [DllImport("mdbx")]
    private static extern MDBX_error mdbx_txn_break(nint txn);

    [Test]
    public async Task Commit_Failed_ClosesTransaction()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        bool closed, found;

        using (var txn = db.Write())
        {
            txn.Put(dbi, Bytes("a"), Bytes("va"));
            mdbx_txn_break(txn.Handle.DangerousGetHandle());

            Assert.Throws<ApplicationException>(() => txn.Commit());

            closed = txn.Handle.IsClosed || txn.Handle.IsInvalid;
            Assert.Throws<ObjectDisposedException>(() => txn.Commit());
        }

        // The write lock must be released and the changes discarded.
        using (var txn = db.Write())
        {
            found = txn.TryGet(dbi, Bytes("a"), out _);
            txn.Commit();
        }

        await Assert.That(closed).IsTrue();
        await Assert.That(found).IsFalse();
    }

    [Test]
    public async Task Commit_FromWrongThread_KeepsTransactionAlive()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        Exception? error = null;
        bool found;

        using (var txn = db.Write())
        {
            txn.Put(dbi, Bytes("a"), Bytes("va"));

            var thread = new Thread(() =>
            {
                try
                {
                    txn.Commit();
                }
                catch (ApplicationException e)
                {
                    error = e;
                }
            });
            thread.Start();
            thread.Join();

            txn.Commit();
        }

        using (var txn = db.Read())
        {
            found = txn.TryGet(dbi, Bytes("a"), out _);
        }

        await Assert.That(error).IsNotNull();
        await Assert.That(found).IsTrue();
    }
}
