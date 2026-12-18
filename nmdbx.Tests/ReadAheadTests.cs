using nmdbx.Orm;
using TUnit.Assertions.Enums;

namespace nmdbx.Tests;

/// <summary>
/// Enumerations of tables in read-only transactions, which read the records in batches of
/// 64, and in read-write ones, which read one record per step.
/// </summary>
public class ReadAheadTests
{
    [Test]
    [Arguments(1)]
    [Arguments(63)]
    [Arguments(64)]
    [Arguments(65)]
    [Arguments(128)]
    [Arguments(300)]
    public async Task All_ReadOnly_ReturnsEveryEntityInOrder(int count)
    {
        using var db = Fill(count);
        using var txn = db.Read();

        var users = txn.Table<User>().All().Select(user => $"{user.Id}={user.Name}").ToArray();

        await Assert.That(users).IsEquivalentTo(Expected(count), CollectionOrdering.Matching);
    }

    [Test]
    public async Task All_ReadOnly_Reusing_ReturnsEveryEntityInOrder()
    {
        using var db = Fill(150);
        using var txn = db.Read();
        var users = new List<string>();

        foreach (var user in txn.Table<User>().All().Reusing())
        {
            users.Add($"{user.Id}={user.Name}");
        }

        await Assert.That(users).IsEquivalentTo(Expected(150), CollectionOrdering.Matching);
    }

    [Test]
    public async Task All_ReadOnly_NestedEnumerations_EachReturnsEveryEntity()
    {
        using var db = Fill(150);
        using var txn = db.Read();
        var table = txn.Table<User>();
        var outer = 0;
        var inner = new List<int>();

        foreach (var _ in table.All())
        {
            if (outer++ < 3)
            {
                inner.Add(table.All().Count());
            }
        }

        await Assert.That(outer).IsEqualTo(150);
        await Assert.That(inner).IsEquivalentTo([150, 150, 150]);
    }

    [Test]
    public async Task All_ReadOnly_LeftEarly_ThenEnumeratedAgainFromTheStart()
    {
        using var db = Fill(150);
        using var txn = db.Read();
        var table = txn.Table<User>();

        var first = table.All().Take(70).Select(user => user.Id).ToArray();
        var again = table.All().Select(user => $"{user.Id}={user.Name}").ToArray();

        await Assert.That(first).IsEquivalentTo(Enumerable.Range(1, 70).Select(i => (long)i), CollectionOrdering.Matching);
        await Assert.That(again).IsEquivalentTo(Expected(150), CollectionOrdering.Matching);
    }

    [Test]
    public async Task All_ReadOnly_AllocatesOnlyTheEntities()
    {
        using var db = Fill(150);
        using var txn = db.Read();
        var table = txn.Table<User>();

        var one = Allocated(() => table.Get(1L));
        var all = Allocated(() => { foreach (var _ in table.All()) { } });

        // The runtime allocates a few KB now and then, e.g. while tiering up methods. A buffer per enumeration
        // (100 x 2 KB) or anything per record (15,000 times) would exceed this.
        await Assert.That(all - (150 * one)).IsLessThan(16 * 1024L);
    }

    [Test]
    public async Task All_ReadWrite_EntitiesUpdatedWhileEnumerating()
    {
        using var db = Fill(150);

        using (var txn = db.Write())
        {
            var table = txn.Table<User>();
            foreach (var user in table.All())
            {
                user.Name = user.Name.ToUpperInvariant();
                table.Update(user);
            }

            txn.Commit();
        }

        using var read = db.Read();
        var users = read.Table<User>().All().Select(user => $"{user.Id}={user.Name}").ToArray();

        await Assert.That(users).IsEquivalentTo(Expected(150).Select(user => user.ToUpperInvariant()),
            CollectionOrdering.Matching);
    }

    private static TestDatabase Fill(int count)
    {
        var db = new TestDatabase();
        using var txn = db.Write();
        var users = txn.Table<User>();
        for (var i = 1; i <= count; i++)
        {
            users.Insert(new User { Id = i, Name = Name(i) });
        }

        txn.Commit();
        return db;
    }

    // Of the same length, so every entity allocates the same.
    private static string Name(int i) => $"user {i:D3}";

    private static IEnumerable<string> Expected(int count) => Enumerable.Range(1, count).Select(i => $"{i}={Name(i)}");

    // Synchronous, so the counter is of this thread alone.
    private static long Allocated(Action action)
    {
        for (var i = 0; i < 100; i++)
        {
            action();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            action();
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
