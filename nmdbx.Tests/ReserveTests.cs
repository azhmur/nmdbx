using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

/// <summary>Writes with <see cref="MDBX_put_flags.MDBX_RESERVE"/>, same as the *_reserve() methods of the C++ API.</summary>
public class ReserveTests
{
    [Test]
    public async Task InsertReserve_WritesFilledValue()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();

        using (var txn = db.Write())
        {
            var space = txn.InsertReserve(dbi, "a", 5);
            await Assert.That(space.Length).IsEqualTo(5);
            "hello"u8.CopyTo(txn.InsertReserve(dbi, "b", 5));
            "world"u8.CopyTo(txn.UpsertReserve(dbi, "a", 5));
            txn.Commit();
        }

        await Assert.That(ReadAll(db, dbi)).IsEqualTo("a=world;b=hello;");
    }

    [Test]
    public async Task Reserve_IntegerKeys()
    {
        using var db = new TestDatabase();
        string values;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("ordinal", KeyMode.Ordinal);
            "one"u8.CopyTo(txn.InsertReserve(map, 1u, 3));
            "two"u8.CopyTo(txn.UpsertReserve(map, 2u, 3));
            "1"u8.CopyTo(txn.UpdateReserve(map, 1u, 1));
            values = Text(txn.Get(map, 1u)) + Text(txn.Get(map, 2u));
        }

        await Assert.That(values).IsEqualTo("1two");
    }

    [Test]
    public void InsertReserve_ThrowsForExistingKey()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");

        using var txn = db.Write();
        Assert.Throws<KeyExistsException>(() => txn.InsertReserve(dbi, "a", 1));
    }

    [Test]
    public async Task TryInsertReserve_ReturnsFalseAndKeepsExistingValue()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        bool inserted, insertedNew;
        int length;

        using (var txn = db.Write())
        {
            inserted = txn.TryInsertReserve(dbi, "a", 3, out var value);
            length = value.Length;
            insertedNew = txn.TryInsertReserve(dbi, "b", 3, out value);
            "new"u8.CopyTo(value);
            txn.Commit();
        }

        await Assert.That(inserted).IsFalse();
        await Assert.That(length).IsEqualTo(0);
        await Assert.That(insertedNew).IsTrue();
        await Assert.That(ReadAll(db, dbi)).IsEqualTo("a=va;b=new;");
    }

    [Test]
    public void UpdateReserve_ThrowsForMissingKey()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();

        using var txn = db.Write();
        Assert.Throws<NotFoundException>(() => txn.UpdateReserve(dbi, "missing", 1));
    }

    [Test]
    public async Task TryUpdateReserve_ResizesExistingAndSkipsMissing()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");
        bool updated, updatedMissing;

        using (var txn = db.Write())
        {
            updated = txn.TryUpdateReserve(dbi, "a", 6, out var value);
            "longer"u8.CopyTo(value);
            updatedMissing = txn.TryUpdateReserve(dbi, "missing", 1, out _);
            txn.Commit();
        }

        await Assert.That(updated).IsTrue();
        await Assert.That(updatedMissing).IsFalse();
        await Assert.That(ReadAll(db, dbi)).IsEqualTo("a=longer;");
    }

    [Test]
    public void Reserve_RejectsNegativeLength()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();

        using var txn = db.Write();
        Assert.Throws<ArgumentOutOfRangeException>(() => txn.UpsertReserve(dbi, "a", -1));
    }

    [Test]
    public void Reserve_FailsForMultivalueMap()
    {
        using var db = new TestDatabase();

        using var txn = db.Write();
        var map = txn.CreateMap("multi", KeyMode.Usual, ValueMode.Multi);
        Assert.Throws<MdbxException>(() => txn.UpsertReserve(map, "a", 1));
    }

    [Test]
    public async Task Cursor_Reserve_WritesFilledValues()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "c");
        bool insertedExisting;

        using (var txn = db.Write())
        using (var cursor = txn.OpenCursor(dbi))
        {
            "B"u8.CopyTo(cursor.InsertReserve("b", 1));
            "D"u8.CopyTo(cursor.UpsertReserve("d", 1));
            insertedExisting = cursor.TryInsertReserve("a", 1, out _);
            cursor.ToKeyExact("c", out _, out _);
            "C"u8.CopyTo(cursor.UpdateReserve("c", 1));
            "E"u8.CopyTo(cursor.InsertReserve("e", 1));
            txn.Commit();
        }

        await Assert.That(insertedExisting).IsFalse();
        await Assert.That(ReadAll(db, dbi)).IsEqualTo("a=va;b=B;c=C;d=D;e=E;");
    }

    [Test]
    public void Cursor_UpdateReserve_ThrowsWhenPositionedAtAnotherKey()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b");

        using var txn = db.Write();
        using var cursor = txn.OpenCursor(dbi);
        cursor.ToFirst(out _, out _);
        Assert.Throws<KeyMismatchException>(() => cursor.UpdateReserve("b", 1));
    }

    [Test]
    public async Task Cursor_UpdateCurrentReserve_OverwritesCurrentValue()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b");

        using (var txn = db.Write())
        using (var cursor = txn.OpenCursor(dbi))
        {
            cursor.ToLast(out _, out _);
            "last"u8.CopyTo(cursor.UpdateCurrentReserve(4));
            txn.Commit();
        }

        await Assert.That(ReadAll(db, dbi)).IsEqualTo("a=va;b=last;");
    }

    [Test]
    public void Cursor_UpdateCurrentReserve_ThrowsWhenNotPositioned()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a");

        using var txn = db.Write();
        using var cursor = txn.OpenCursor(dbi);
        Assert.Throws<MdbxException>(() => cursor.UpdateCurrentReserve(1));
    }

    private static string ReadAll(TestDatabase db, MapHandle dbi)
    {
        var text = "";

        using var txn = db.Read();
        using var cursor = txn.OpenCursor(dbi);

        for (var found = cursor.ToFirst(out var key, out var value); found; found = cursor.ToNext(out key, out value))
        {
            text += $"{Text(key)}={Text(value)};";
        }

        return text;
    }
}
