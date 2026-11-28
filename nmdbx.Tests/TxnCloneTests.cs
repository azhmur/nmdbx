using System.Runtime.ExceptionServices;
using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

public class TxnCloneTests
{
    [Test]
    public async Task Clone_OfReadTransaction_ReadsSameSnapshot()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        string? original = null;
        var cloneSeesNewKey = true;

        using (var origin = db.Read())
        {
            // A newer snapshot, which neither the origin nor its clone should see.
            OnNewThread(() => Put(db, dbi, "b"));

            OnNewThread(() =>
            {
                using var clone = origin.Clone();
                original = Text(clone.Get(dbi, Bytes("a")));
                cloneSeesNewKey = clone.TryGet(dbi, Bytes("b"), out _);
            });
        }

        await Assert.That(original).IsEqualTo("va");
        await Assert.That(cloneSeesNewKey).IsFalse();
    }

    [Test]
    public async Task Clone_StaysUsableAfterOriginIsDisposed()
    {
        using var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS);
        var dbi = db.CreateTable("a");
        string value;

        var origin = db.Read();
        using (var clone = origin.Clone())
        {
            origin.Dispose();
            value = Text(clone.Get(dbi, Bytes("a")));
        }

        await Assert.That(value).IsEqualTo("va");
    }

    [Test]
    public async Task Clone_OfCleanWriteTransaction_IsReadOnly()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        string? value = null;
        Exception? putError = null;

        using (var origin = db.Write())
        {
            OnNewThread(() =>
            {
                using var clone = origin.Clone();
                value = Text(clone.Get(dbi, Bytes("a")));

                try
                {
                    clone.Put(dbi, Bytes("b"), Bytes("vb"));
                }
                catch (ApplicationException e)
                {
                    putError = e;
                }
            });
        }

        await Assert.That(value).IsEqualTo("va");
        await Assert.That(putError).IsNotNull();
    }

    [Test]
    public void Clone_OfDirtyWriteTransaction_Throws()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();

        using var origin = db.Write();
        origin.Put(dbi, Bytes("a"), Bytes("va"));

        Assert.Throws<ApplicationException>(() => OnNewThread(() => origin.Clone().Dispose()));
    }

    [Test]
    public void Clone_OfCommittedTransaction_Throws()
    {
        using var db = new TestDatabase();
        var origin = db.Write();
        origin.Commit();

        // The handle is closed by the commit, so it can't be passed to the library anymore.
        Assert.Throws<ObjectDisposedException>(() => origin.Clone());
    }

    [Test]
    public async Task CloneTo_RestartsTargetOnOriginSnapshot()
    {
        using var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS);
        var dbi = db.CreateTable("a");
        bool seenBefore, seenAfter;

        using (var target = db.Read())
        {
            Put(db, dbi, "b");
            seenBefore = target.TryGet(dbi, Bytes("b"), out _);

            using var origin = db.Read();
            var handle = target.Handle.DangerousGetHandle();
            origin.CloneTo(target);

            seenAfter = target.TryGet(dbi, Bytes("b"), out _) && target.Handle.DangerousGetHandle() == handle;
        }

        await Assert.That(seenBefore).IsFalse();
        await Assert.That(seenAfter).IsTrue();
    }

    [Test]
    public void CloneTo_WriteTransaction_Throws()
    {
        using var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS);

        using var origin = db.Read();
        using var target = db.Write();

        Assert.Throws<ArgumentException>(() => origin.CloneTo(target));
        Assert.Throws<ArgumentException>(() => origin.CloneTo(origin));
    }

    private static void Put(TestDatabase db, MapHandle dbi, string key)
    {
        using var txn = db.Write();
        txn.Put(dbi, Bytes(key), Bytes("v" + key));
        txn.Commit();
    }

    /// <summary>Transactions are bound to threads, so some of the operations need another one.</summary>
    private static void OnNewThread(Action action)
    {
        ExceptionDispatchInfo? error = null;

        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                error = ExceptionDispatchInfo.Capture(e);
            }
        });

        thread.Start();
        thread.Join();
        error?.Throw();
    }
}
