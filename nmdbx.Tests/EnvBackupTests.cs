using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

/// <summary>Online backup, changing the flags of an open environment, and the information seen by a transaction.</summary>
public class EnvBackupTests
{
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Copy_ToPath_ContainsData(bool compactify)
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b");
        var copy = db.Path + ".copy";

        db.Env.Copy(copy, compactify);

        await Assert.That(ReadCopy(copy)).IsEqualTo("a=va;b=vb;");
    }

    [Test]
    public async Task Copy_ToExistingPath_FailsUnlessOverwrite()
    {
        using var db = new TestDatabase();
        db.CreateTable("a");
        var copy = db.Path + ".copy";
        File.WriteAllText(copy, "old");

        var rejected = Throws(() => db.Env.Copy(copy, compactify: false));
        db.Env.Copy(copy, MDBX_copy_flags.MDBX_CP_OVERWRITE | MDBX_copy_flags.MDBX_CP_COMPACT);

        await Assert.That(rejected).IsTrue();
        await Assert.That(ReadCopy(copy)).IsEqualTo("a=va;");
    }

    [Test]
    public async Task Copy_ToFileHandle_ContainsData()
    {
        using var db = new TestDatabase();
        db.CreateTable("a", "b");
        var copy = db.Path + ".copy";

        using (var file = new FileStream(copy, FileMode.CreateNew, FileAccess.ReadWrite))
        {
            db.Env.Copy(file.SafeFileHandle, compactify: true);
        }

        await Assert.That(ReadCopy(copy)).IsEqualTo("a=va;b=vb;");
    }

    [Test]
    public async Task AlterFlags_SetsAndClearsChangeableFlags()
    {
        using var db = new TestDatabase();

        db.Env.AlterFlags(MDBX_env_flags.MDBX_NOMETASYNC, true);
        var set = db.Env.GetFlags();
        db.Env.AlterFlags(MDBX_env_flags.MDBX_NOMETASYNC, false);
        var cleared = db.Env.GetFlags();

        await Assert.That(set.HasFlag(MDBX_env_flags.MDBX_NOMETASYNC)).IsTrue();
        await Assert.That(cleared.HasFlag(MDBX_env_flags.MDBX_NOMETASYNC)).IsFalse();
    }

    [Test]
    public void AlterFlags_RejectsFlagsFixedAtOpen()
    {
        using var db = new TestDatabase();

        Assert.Throws<MdbxException>(() => db.Env.AlterFlags(MDBX_env_flags.MDBX_WRITEMAP, true));
    }

    [Test]
    public async Task GetInfo_WithTxn_SeesTxnSnapshot()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        ulong readTxnId, seenByReader, latest;

        using (var read = db.Read())
        {
            readTxnId = read.Id;

            // On another thread, since a thread can't have read and write transactions at once.
            var writer = new Thread(() =>
            {
                using var write = db.Write();
                write.Put(dbi, Bytes("b"), Bytes("vb"));
                write.Commit();
            });
            writer.Start();
            writer.Join();

            seenByReader = db.Env.GetInfo(read).mi_latter_reader_txnid;
            latest = db.Env.GetInfo().mi_recent_txnid;
        }

        await Assert.That(seenByReader).IsEqualTo(readTxnId);
        await Assert.That(latest).IsGreaterThan(readTxnId);
    }

    private static string ReadCopy(string path)
    {
        var text = "";

        using var env = new Env();
        env.SetExtraOption(ExtraRuntimeOption.MaxMaps, 4);
        env.Open(path, MDBX_env_flags.MDBX_NOSUBDIR | MDBX_env_flags.MDBX_RDONLY, 0);
        using var txn = new Txn(env, MDBX_txn_flags.MDBX_TXN_RDONLY);
        using var cursor = txn.OpenCursor(txn.OpenMap("table"));

        for (var found = cursor.ToFirst(out var key, out var value); found; found = cursor.ToNext(out key, out value))
        {
            text += $"{Text(key)}={Text(value)};";
        }

        return text;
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
}
