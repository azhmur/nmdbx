using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

/// <summary>Reusing read handles, committing without ending, turning transactions read-only and back, and abort latency.</summary>
public class TxnLifecycleTests
{
    [Test]
    public async Task ResetRenewReading_SeesNewSnapshot()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        bool foundBefore, foundAfter, usableWhileReset;

        using (var read = db.Read())
        {
            foundBefore = read.TryGet(dbi, "b", out _);
            read.ResetReading();
            usableWhileReset = !Throws(() => read.TryGet(dbi, "b", out _));

            OnOtherThread(() =>
            {
                using var write = db.Write();
                write.Put(dbi, Bytes("b"), Bytes("vb"));
                write.Commit();
            });

            read.RenewReading();
            foundAfter = read.TryGet(dbi, "b", out _);
        }

        await Assert.That(foundBefore).IsFalse();
        await Assert.That(usableWhileReset).IsFalse();
        await Assert.That(foundAfter).IsTrue();
    }

    [Test]
    public async Task Checkpoint_CommitsAndContinues()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        bool emptyCheckpoint, committed, seenByOtherThread = false, idChanged;

        using (var txn = db.Write())
        {
            emptyCheckpoint = txn.Checkpoint();
            var idBefore = txn.Id;

            txn.Put(dbi, Bytes("a"), Bytes("va"));
            committed = txn.Checkpoint(out _);
            idChanged = txn.Id != idBefore;

            // The write lock is still held, but the committed data is visible to readers.
            OnOtherThread(() =>
            {
                using var read = db.Read();
                seenByOtherThread = read.TryGet(dbi, "a", out _);
            });

            txn.Put(dbi, Bytes("b"), Bytes("vb"));
            // Not committed: the dispose aborts the changes after the checkpoint.
        }

        string keys;

        using (var read = db.Read())
        {
            keys = $"{read.TryGet(dbi, "a", out _)},{read.TryGet(dbi, "b", out _)}";
        }

        await Assert.That(emptyCheckpoint).IsFalse();
        await Assert.That(committed).IsTrue();
        await Assert.That(idChanged).IsTrue();
        await Assert.That(seenByOtherThread).IsTrue();
        await Assert.That(keys).IsEqualTo("True,False");
    }

    [Test]
    public async Task Checkpoint_WithWeakenedDurability()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        bool committed;

        using (var txn = db.Write())
        {
            txn.Put(dbi, Bytes("a"), Bytes("va"));
            committed = txn.Checkpoint(MDBX_txn_flags.MDBX_TXN_NOSYNC);
            txn.Commit();
        }

        await Assert.That(committed).IsTrue();
    }

    [Test]
    public async Task CommitEmbarkRead_ContinuesAsReader()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        bool found, writeRejected, otherWriterStarted = false;

        using (var txn = db.Write())
        {
            txn.Put(dbi, Bytes("a"), Bytes("va"));
            txn.CommitEmbarkReadGetLatency();

            found = txn.TryGet(dbi, "a", out _);
            writeRejected = Throws(() => txn.Put(dbi, Bytes("b"), Bytes("vb")));

            // The write lock is released, so another thread can write now.
            OnOtherThread(() =>
            {
                using var write = db.Env.StartWrite(dontWait: true);
                otherWriterStarted = true;
            });

        }

        await Assert.That(found).IsTrue();
        await Assert.That(writeRejected).IsTrue();
        await Assert.That(otherWriterStarted).IsTrue();
    }

    [Test]
    public async Task Amend_TurnsReaderIntoWriter()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        bool amended;

        using (var txn = db.Read())
        {
            txn.Get(dbi, "a");
            amended = txn.Amend();
            txn.Put(dbi, Bytes("b"), Bytes("vb"));
            txn.Commit();
        }

        bool found;

        using (var read = db.Read())
        {
            found = read.TryGet(dbi, "b", out _);
        }

        await Assert.That(amended).IsTrue();
        await Assert.That(found).IsTrue();
    }

    [Test]
    public async Task Amend_ReturnsFalseAfterNewerCommit()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        bool amended, stillReadable;

        using (var txn = db.Read())
        {
            OnOtherThread(() =>
            {
                using var write = db.Write();
                write.Put(dbi, Bytes("b"), Bytes("vb"));
                write.Commit();
            });

            amended = txn.Amend();
            stillReadable = txn.TryGet(dbi, "a", out _) && !txn.TryGet(dbi, "b", out _);
        }

        await Assert.That(amended).IsFalse();
        await Assert.That(stillReadable).IsTrue();
    }

    [Test]
    public async Task AbortGetLatency_EndsTransaction()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        bool found, ended;

        using (var txn = db.Write())
        {
            txn.Put(dbi, Bytes("a"), Bytes("va"));
            txn.AbortGetLatency();
            ended = ThrowsAny(() => txn.Abort());
        }

        using (var read = db.Read())
        {
            found = read.TryGet(dbi, "a", out _);
        }

        await Assert.That(found).IsFalse();
        await Assert.That(ended).IsTrue();
    }

    private static void OnOtherThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.Start();
        thread.Join();

        if (error != null)
        {
            throw error;
        }
    }

    private static bool Throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (MdbxException)
        {
            return true;
        }
    }

    private static bool ThrowsAny(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (Exception)
        {
            return true;
        }
    }
}
