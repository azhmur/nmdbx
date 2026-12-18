using MessagePack;
using nmdbx.Orm;

namespace nmdbx.Tests;

[NmdbxEntity("orders")]
[MessagePackObject]
public partial class Order
{
    [IgnoreMember]
    [NmdbxPrimaryKey(AutoIncrement = true)]
    public long Id { get; set; }

    [Key(0)]
    [NmdbxIndex(Unique = true)]
    public string? Code { get; set; }
}

// The key in the value too.
[NmdbxEntity("tickets")]
[MessagePackObject]
public partial class Ticket
{
    [Key(0)]
    [NmdbxPrimaryKey(AutoIncrement = true, StoreInValue = true)]
    public int Id { get; set; }

    [Key(1)]
    public string Title { get; set; } = "";
}

public class AutoIncrementTests
{
    [Test]
    public async Task Insert_AssignsTheNextNumbers()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var orders = txn.Table<Order>();
        var (a, b, c) = (new Order { Code = "a" }, new Order { Code = "b" }, new Order { Code = "c" });

        orders.Insert(a);
        orders.Insert(b);
        orders.Insert(c);

        await Assert.That((a.Id, b.Id, c.Id)).IsEqualTo((1L, 2L, 3L));
        await Assert.That(orders.Get(2L).Code).IsEqualTo("b");
        await Assert.That(txn.Sequence(orders.Map)).IsEqualTo(3UL);
    }

    [Test]
    public async Task KeyInTheValue_IsAssignedBeforeSerializing()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var tickets = txn.Table<Ticket>();

        tickets.Insert(new Ticket { Title = "first" });
        tickets.Insert(new Ticket { Title = "second" });

        await Assert.That(tickets.Get(2).Title).IsEqualTo("second");
        await Assert.That(tickets.All().Select(ticket => ticket.Id).ToArray()).IsEquivalentTo([1, 2]);
    }

    [Test]
    public async Task ExplicitKeys_MoveTheSequencePastThem()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var orders = txn.Table<Order>();

        orders.Insert(new Order { Id = 10, Code = "ten" });
        var next = new Order { Code = "next" };
        orders.Insert(next);

        // A lower key, or a negative one, doesn't move it back.
        orders.Insert(new Order { Id = 5, Code = "five" });
        orders.Insert(new Order { Id = -3, Code = "negative" });
        var after = new Order { Code = "after" };
        orders.Insert(after);

        await Assert.That(next.Id).IsEqualTo(11L);
        await Assert.That(after.Id).IsEqualTo(12L);
        await Assert.That(orders.Get(-3L).Code).IsEqualTo("negative");
    }

    [Test]
    public async Task FailedInsert_LeavesNoGapAndResetsTheKey()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var orders = txn.Table<Order>();
        orders.Insert(new Order { Code = "taken" });

        var duplicate = new Order { Code = "taken" };
        Assert.Throws<KeyExistsException>(() => orders.Insert(duplicate));
        var next = new Order { Code = "free" };
        orders.Insert(next);

        await Assert.That(duplicate.Id).IsEqualTo(0L);
        await Assert.That(next.Id).IsEqualTo(2L);
    }

    [Test]
    public async Task UpsertAndTryInsert_Assign_UpdateDoesNot()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var orders = txn.Table<Order>();
        var (upserted, tried) = (new Order { Code = "u" }, new Order { Code = "t" });

        orders.Upsert(upserted);
        var inserted = orders.TryInsert(tried);

        // Upserting it again, with its key now, updates it.
        upserted.Code = "u2";
        orders.Upsert(upserted);

        await Assert.That((upserted.Id, tried.Id, inserted)).IsEqualTo((1L, 2L, true));
        await Assert.That(orders.Get(1L).Code).IsEqualTo("u2");
        await Assert.That(orders.Count).IsEqualTo(2UL);
        Assert.Throws<NotFoundException>(() => orders.Update(new Order { Code = "x" }));
    }

    [Test]
    public async Task Sequence_IsCommittedAndAborted_WithTheTransaction()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            txn.Table<Order>().Insert(new Order { Code = "a" });
            txn.Commit();
        }

        // Aborted: its number is given again.
        using (var txn = db.Write())
        {
            txn.Table<Order>().Insert(new Order { Code = "b" });
        }

        var order = new Order { Code = "c" };
        using (var txn = db.Write())
        {
            txn.Table<Order>().Insert(order);
            txn.Commit();
        }

        await Assert.That(order.Id).IsEqualTo(2L);
    }

    [Test]
    public async Task EraseAndClear_DontReuseKeys()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var orders = txn.Table<Order>();
        orders.Insert(new Order { Code = "a" });
        orders.Insert(new Order { Code = "b" });

        orders.Erase(2L);
        var afterErase = new Order { Code = "c" };
        orders.Insert(afterErase);
        orders.Clear();
        var afterClear = new Order { Code = "d" };
        orders.Insert(afterClear);

        await Assert.That(afterErase.Id).IsEqualTo(3L);
        await Assert.That(afterClear.Id).IsEqualTo(4L);
    }

    [Test]
    public async Task ExhaustedKeys_Throw()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var tickets = txn.Table<Ticket>();
        txn.Sequence(tickets.Map, int.MaxValue - 1UL);

        var last = new Ticket { Title = "last" };
        tickets.Insert(last);
        var overflow = new Ticket { Title = "overflow" };
        Assert.Throws<OverflowException>(() => tickets.Insert(overflow));

        await Assert.That(last.Id).IsEqualTo(int.MaxValue);
        await Assert.That(overflow.Id).IsEqualTo(0);
    }
}
