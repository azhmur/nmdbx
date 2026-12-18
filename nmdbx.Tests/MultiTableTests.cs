using MessagePack;
using nmdbx.Orm;
using TUnit.Assertions.Enums;

namespace nmdbx.Tests;

// Any number of visits for a user.
[NmdbxEntity("visits")]
[MessagePackObject]
public partial class Visit
{
    [IgnoreMember]
    [NmdbxPrimaryKey(Unique = false)]
    public long UserId { get; set; }

    [Key(0)]
    public string Page { get; set; } = "";

    [Key(1)]
    public int Seconds { get; set; }
}

// The same map, as entities with a unique key.
[NmdbxEntity("visits")]
[MessagePackObject]
public partial class VisitByUser
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public long UserId { get; set; }
}

// The key in the value too.
[NmdbxEntity("labels")]
[MessagePackObject]
public partial record Label([property: Key(0), NmdbxPrimaryKey(Unique = false, StoreInValue = true)] string Owner, [property: Key(1)] string Text);

public class MultiTableTests
{
    private static Visit V(long user, string page, int seconds = 1) => new() { UserId = user, Page = page, Seconds = seconds };

    private static string[] Pages(IEnumerable<Visit> visits) => visits.Select(visit => $"{visit.UserId}:{visit.Page}").ToArray();

    [Test]
    public async Task Entities_OfAKey_AreAllKept()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var visits = txn.MultiTable<Visit>();
        visits.Insert(V(1, "home"));
        visits.Insert(V(1, "cart"));
        visits.Insert(V(2, "home"));
        visits.Insert(V(1, "about"));

        await Assert.That(Pages(visits.Find(1L)).Order().ToArray()).IsEquivalentTo(["1:about", "1:cart", "1:home"], CollectionOrdering.Matching);
        await Assert.That(visits.CountOf(1L)).IsEqualTo(3UL);
        await Assert.That(visits.CountOf(3L)).IsEqualTo(0UL);
        await Assert.That(visits.Count).IsEqualTo(4UL);
        await Assert.That(visits.Get(2L).Page).IsEqualTo("home");
        await Assert.That(visits.Contains(2L)).IsTrue();
        await Assert.That(visits.Contains(V(1, "cart"))).IsTrue();
        await Assert.That(visits.Contains(V(1, "cart", seconds: 2))).IsFalse();
        await Assert.That(txn.GetMapFlags(visits.Map).ValueMode).IsEqualTo(ValueMode.Multi);
    }

    [Test]
    public async Task SameEntity_IsStoredOnce()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var visits = txn.MultiTable<Visit>();
        visits.Insert(V(1, "home"));

        Assert.Throws<KeyExistsException>(() => visits.Insert(V(1, "home")));
        var tried = visits.TryInsert(V(1, "home"));
        visits.Upsert(V(1, "home"));
        visits.Upsert(V(1, "cart"));

        await Assert.That(tried).IsFalse();
        await Assert.That(visits.CountOf(1L)).IsEqualTo(2UL);
    }

    [Test]
    public async Task Erase_OneEntityOrAllOfAKey()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var visits = txn.MultiTable<Visit>();
        visits.Insert(V(1, "home"));
        visits.Insert(V(1, "cart"));
        visits.Insert(V(2, "home"));

        await Assert.That(visits.Erase(V(1, "cart"))).IsTrue();
        await Assert.That(visits.Erase(V(1, "cart"))).IsFalse();
        await Assert.That(Pages(visits.All())).IsEquivalentTo(["1:home", "2:home"], CollectionOrdering.Matching);

        await Assert.That(visits.Erase(1L)).IsTrue();
        await Assert.That(visits.Erase(1L)).IsFalse();
        await Assert.That(Pages(visits.All())).IsEquivalentTo(["2:home"]);

        visits.Clear();
        await Assert.That(visits.Count).IsEqualTo(0UL);
    }

    [Test]
    public async Task Replace_ChangesOneEntity()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var visits = txn.MultiTable<Visit>();
        visits.Insert(V(1, "home", 5));
        visits.Insert(V(1, "cart", 7));

        visits.Replace(V(1, "home", 5), V(1, "home", 6));
        // To another key.
        visits.Replace(V(1, "cart", 7), V(2, "cart", 7));
        // The same: nothing to do.
        visits.Replace(V(2, "cart", 7), V(2, "cart", 7));

        await Assert.That(visits.Find(1L).Single().Seconds).IsEqualTo(6);
        await Assert.That(Pages(visits.Find(2L))).IsEquivalentTo(["2:cart"]);

        // Not stored: nothing changes.
        Assert.Throws<NotFoundException>(() => visits.Replace(V(1, "home", 5), V(1, "home", 9)));
        await Assert.That(visits.Count).IsEqualTo(2UL);
        await Assert.That(visits.Contains(V(1, "home", 9))).IsFalse();
    }

    [Test]
    public async Task All_InKeyOrder_AndReusing()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var visits = txn.MultiTable<Visit>();
        foreach (var user in new long[] { 3, -1, 2 })
        {
            visits.Insert(V(user, "a"));
            visits.Insert(V(user, "b"));
        }

        var users = visits.All().Select(visit => visit.UserId).ToArray();
        var instances = new HashSet<Visit>(ReferenceEqualityComparer.Instance);
        var pages = new List<string>();
        foreach (var visit in visits.Find(2L).Reusing())
        {
            instances.Add(visit);
            pages.Add($"{visit.UserId}:{visit.Page}");
        }

        await Assert.That(users).IsEquivalentTo([-1L, -1L, 2L, 2L, 3L, 3L], CollectionOrdering.Matching);
        await Assert.That(instances.Count).IsEqualTo(1);
        await Assert.That(pages.Order().ToArray()).IsEquivalentTo(["2:a", "2:b"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task KeyInTheValue_AndRecords()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var labels = txn.MultiTable<Label>();
        labels.Insert(new Label("ann", "red"));
        labels.Insert(new Label("ann", "blue"));

        await Assert.That(labels.Find("ann").Select(label => label.Text).Order().ToArray()).IsEquivalentTo(["blue", "red"], CollectionOrdering.Matching);
        await Assert.That(labels.Find("ann").All(label => label.Owner == "ann")).IsTrue();
    }

    [Test]
    public async Task ReadTransaction_MissingMap_IsEmpty()
    {
        using var db = new TestDatabase();
        using var txn = db.Read();
        var visits = txn.MultiTable<Visit>();

        await Assert.That(visits.Exists).IsFalse();
        await Assert.That(visits.Count).IsEqualTo(0UL);
        await Assert.That(visits.CountOf(1L)).IsEqualTo(0UL);
        await Assert.That(visits.Find(1L).Any()).IsFalse();
        await Assert.That(visits.All().Any()).IsFalse();
        await Assert.That(visits.TryGet(1L, out _)).IsFalse();
    }

    [Test]
    public void UniqueAndMultiEntities_OfTheSameMap_AreIncompatible()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            txn.MultiTable<Visit>().Insert(V(1, "home"));
            txn.Commit();
        }

        using var write = db.Write();
        Assert.Throws<IncompatibleOperationException>(() => write.Table<VisitByUser>());
    }
}
