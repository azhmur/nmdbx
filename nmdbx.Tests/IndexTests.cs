using MessagePack;
using nmdbx.Orm;
using TUnit.Assertions.Enums;

namespace nmdbx.Tests;

[NmdbxEntity("people")]
[MessagePackObject]
public partial class Person
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public int Id { get; set; }

    [Key(0)]
    [NmdbxIndex(Unique = true)]
    public string? Email { get; set; }

    [Key(1)]
    [NmdbxIndex]
    public string City { get; set; } = "";

    [Key(2)]
    [NmdbxIndex("people.by_age")]
    public int? Age { get; set; }
}

// Variable-length primary keys in a non-unique index.
[NmdbxEntity("books")]
[MessagePackObject]
public partial class Book
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public string Isbn { get; set; } = "";

    [Key(0)]
    [NmdbxIndex]
    public Guid AuthorId { get; set; }
}

// Guid primary keys, and an index of a private field.
[NmdbxEntity("secrets")]
[MessagePackObject(AllowPrivate = true)]
public partial class Secret
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public Guid Id { get; set; }

    [Key(0)]
    [NmdbxIndex]
    private long code;

    public static Secret Create(Guid id, long code) => new() { Id = id, code = code };

    public long GetCode() => this.code;
}

// The same map before and after an index is added.
[NmdbxEntity("cities")]
[MessagePackObject]
public partial class CityV1
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public long Id { get; set; }

    [Key(0)]
    public string Country { get; set; } = "";
}

[NmdbxEntity("cities")]
[MessagePackObject]
public partial class CityV2
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public long Id { get; set; }

    [Key(0)]
    [NmdbxIndex]
    public string Country { get; set; } = "";
}

[NmdbxEntity("cities")]
[MessagePackObject]
public partial class CityV3
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public long Id { get; set; }

    [Key(0)]
    [NmdbxIndex("cities.unique_country", Unique = true)]
    public string Country { get; set; } = "";
}

// Collections, indexed by each of their elements.
[NmdbxEntity("articles")]
[MessagePackObject]
public partial class Article
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public int Id { get; set; }

    [Key(0)]
    [NmdbxIndex]
    public List<string?> Tags { get; set; } = [];

    [Key(1)]
    [NmdbxIndex(Unique = true)]
    public string[]? Aliases { get; set; }

    [Key(2)]
    [NmdbxIndex]
    public HashSet<long> Scores { get; set; } = [];
}

// The same map, before its indexes were added.
[NmdbxEntity("articles")]
[MessagePackObject]
public partial class ArticleDraft
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public int Id { get; set; }

    [Key(0)]
    public List<string?> Tags { get; set; } = [];

    [Key(1)]
    public string[]? Aliases { get; set; }

    [Key(2)]
    public HashSet<long> Scores { get; set; } = [];
}

// Binary keys which aren't stored in the value.
[NmdbxEntity("blobs")]
[MessagePackObject]
public partial class Blob
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public byte[] Hash { get; set; } = [];

    [Key(0)]
    public int Size { get; set; }
}

public class IndexTests
{
    private static Article A(int id, string?[]? tags = null, string[]? aliases = null, long[]? scores = null)
        => new() { Id = id, Tags = [.. tags ?? []], Aliases = aliases, Scores = [.. scores ?? []] };

    private static int[] Ids(IEnumerable<Article> articles) => articles.Select(article => article.Id).ToArray();

    private static Person P(int id, string city, string? email = null, int? age = null)
        => new() { Id = id, City = city, Email = email, Age = age };

    private static int[] Ids(IEnumerable<Person> people) => people.Select(person => person.Id).ToArray();

    [Test]
    public async Task Find_ReturnsMatchesInPrimaryKeyOrder()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();
        foreach (var person in new[] { P(5, "Paris"), P(1, "Paris"), P(2, "Rome"), P(3, "Paris") })
        {
            people.Insert(person);
        }

        var byCity = people.ByCity;

        await Assert.That(Ids(byCity.Find("Paris"))).IsEquivalentTo([1, 3, 5], CollectionOrdering.Matching);
        await Assert.That(Ids(byCity.Find("Oslo"))).IsEmpty();
        await Assert.That(byCity.Get("Paris").Id).IsEqualTo(1);
        await Assert.That(byCity.Contains("Rome")).IsTrue();
        await Assert.That(byCity.Count).IsEqualTo(4UL);
        await Assert.That(txn.GetMapFlags(byCity.Map).ValueMode).IsEqualTo(ValueMode.MultiOrdinal);
    }

    // A read-only transaction from before the maps were created sees an empty table and index, while a newer one has
    // the handles of the maps. libmdbx v0.15.0 gave the older one those handles, so that its lookup failed with
    // MDBX_BAD_DBI, as nmdbx.CtLogs did on a new database; later versions close them for the newer one. See
    // MapTests and https://github.com/Mithril-mine/libmdbx/issues/381.
    [Test]
    public async Task Index_InSnapshotOlderThanItsMaps_IsEmpty_AndNewerReadersGoOn()
    {
        using var db = new TestDatabase(MDBX_env_flags.MDBX_NOSTICKYTHREADS);
        bool olderContains, newerContains;
        Person? newerPerson;

        using (var older = db.Read())
        {
            using (var writer = db.Write())
            {
                writer.Table<Person>().Insert(P(1, "Paris", email: "a@example.org"));
                writer.Commit();
            }

            using var newer = db.Read();
            var byEmail = newer.Table<Person>().ByEmail;

            olderContains = older.Table<Person>().ByEmail.Contains("a@example.org");

            newerContains = byEmail.Contains("a@example.org");
            newerPerson = newer.Table<Person>().ByCity.Find("Paris").FirstOrDefault();
        }

        await Assert.That(olderContains).IsFalse();
        await Assert.That(newerContains).IsTrue();
        await Assert.That(newerPerson?.Id).IsEqualTo(1);
    }

    [Test]
    public async Task UniqueIndex_GetsTheEntity()
    {
        using var db = new TestDatabase();

        using (var txn = db.Write())
        {
            var people = txn.Table<Person>();
            people.Insert(P(1, "Paris", "ann@example.com"));
            people.Insert(P(2, "Rome", "bob@example.com"));
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            var byEmail = txn.Table<Person>().ByEmail;

            await Assert.That(byEmail.Get("bob@example.com").Id).IsEqualTo(2);
            await Assert.That(byEmail.TryGet("eve@example.com", out _)).IsFalse();
            await Assert.That(Ids(byEmail.Find("ann@example.com"))).IsEquivalentTo([1]);
            await Assert.That(txn.GetMapFlags(byEmail.Map).ValueMode).IsEqualTo(ValueMode.Single);
            Assert.Throws<NotFoundException>(() => byEmail.Get("eve@example.com"));
        }
    }

    [Test]
    public async Task UniqueViolation_ThrowsAndWritesNothing()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();
        people.Insert(P(1, "Paris", "ann@example.com"));

        Assert.Throws<KeyExistsException>(() => people.Insert(P(2, "Rome", "ann@example.com")));
        Assert.Throws<KeyExistsException>(() => people.TryInsert(P(2, "Rome", "ann@example.com")));
        Assert.Throws<KeyExistsException>(() => people.Upsert(P(2, "Rome", "ann@example.com")));

        await Assert.That(people.Count).IsEqualTo(1UL);
        await Assert.That(Ids(people.ByCity.Find("Rome"))).IsEmpty();
        await Assert.That(people.ByEmail.Get("ann@example.com").Id).IsEqualTo(1);
    }

    [Test]
    public async Task UniqueViolation_OnUpdate_KeepsTheOldEntity()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();
        people.Insert(P(1, "Paris", "ann@example.com"));
        people.Insert(P(2, "Rome", "bob@example.com"));

        Assert.Throws<KeyExistsException>(() => people.Update(P(2, "Oslo", "ann@example.com")));

        await Assert.That(people.Get(2).City).IsEqualTo("Rome");
        await Assert.That(people.ByEmail.Get("bob@example.com").Id).IsEqualTo(2);
        await Assert.That(Ids(people.ByCity.Find("Oslo"))).IsEmpty();
    }

    [Test]
    public async Task Update_MovesTheIndexEntries()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();
        people.Insert(P(1, "Paris", "ann@example.com", 30));

        // Its own unique value doesn't conflict.
        people.Upsert(P(1, "Paris", "ann@example.com", 31));
        people.Update(P(1, "Rome", "anna@example.com", 31));

        // The old email is free.
        people.Insert(P(2, "Oslo", "ann@example.com"));

        var byCity = people.ByCity;
        var byEmail = people.ByEmail;
        await Assert.That(Ids(byCity.Find("Paris"))).IsEmpty();
        await Assert.That(Ids(byCity.Find("Rome"))).IsEquivalentTo([1]);
        await Assert.That(byEmail.Get("anna@example.com").Id).IsEqualTo(1);
        await Assert.That(byEmail.Get("ann@example.com").Id).IsEqualTo(2);
        await Assert.That(Ids(people.ByAge.Find(31))).IsEquivalentTo([1]);
        await Assert.That(people.ByAge.Count).IsEqualTo(1UL);
    }

    [Test]
    public async Task NullValues_AreNotIndexed()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();

        // Two null emails don't conflict.
        people.Insert(P(1, "Paris"));
        people.Insert(P(2, "Rome", age: 40));

        var byEmail = people.ByEmail;
        var byAge = people.ByAge;
        await Assert.That(byEmail.Count).IsEqualTo(0UL);
        await Assert.That(byEmail.Find(null).Any()).IsFalse();
        await Assert.That(Ids(byAge.All())).IsEquivalentTo([2]);
    }

    [Test]
    public async Task Erase_AndClear_RemoveTheIndexEntries()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();
        people.Insert(P(1, "Paris", "ann@example.com"));
        people.Insert(P(2, "Paris", "bob@example.com"));

        await Assert.That(people.Erase(1)).IsTrue();
        await Assert.That(people.Erase(1)).IsFalse();
        await Assert.That(Ids(people.ByCity.Find("Paris"))).IsEquivalentTo([2]);
        await Assert.That(people.ByEmail.Contains("ann@example.com")).IsFalse();

        people.Clear();

        await Assert.That(people.ByCity.Count).IsEqualTo(0UL);
        await Assert.That(people.ByEmail.Count).IsEqualTo(0UL);
    }

    [Test]
    public async Task Range_AndAll_InValueOrder()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();
        foreach (var (id, age) in new[] { (1, 50), (2, 20), (3, 35), (4, 20), (5, -1) })
        {
            people.Insert(P(id, "Paris", age: age));
        }

        var byAge = people.ByAge;

        await Assert.That(Ids(byAge.All())).IsEquivalentTo([5, 2, 4, 3, 1], CollectionOrdering.Matching);
        await Assert.That(Ids(byAge.Range(20, 35))).IsEquivalentTo([2, 4, 3], CollectionOrdering.Matching);
        await Assert.That(Ids(byAge.Range(21, null))).IsEquivalentTo([3, 1], CollectionOrdering.Matching);
        await Assert.That(Ids(byAge.Range(null, 0))).IsEquivalentTo([5], CollectionOrdering.Matching);
        await Assert.That(Ids(byAge.Range(36, 49))).IsEmpty();
        await Assert.That(byAge.Info.MapName).IsEqualTo("people.by_age");
    }

    [Test]
    public async Task StringPrimaryKeys_InANonUniqueIndex()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var books = txn.Table<Book>();
        var author = Guid.NewGuid();
        books.Insert(new Book { Isbn = "978-3", AuthorId = author });
        books.Insert(new Book { Isbn = "978-1", AuthorId = author });
        books.Insert(new Book { Isbn = "978-2", AuthorId = Guid.NewGuid() });

        var byAuthor = books.ByAuthorId;

        await Assert.That(byAuthor.Find(author).Select(book => book.Isbn).ToArray())
            .IsEquivalentTo(["978-1", "978-3"], CollectionOrdering.Matching);
        await Assert.That(txn.GetMapFlags(byAuthor.Map).ValueMode).IsEqualTo(ValueMode.Multi);
    }

    [Test]
    public async Task PrivateMember_ByName_WithGuidPrimaryKeys()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var secrets = txn.Table<Secret>();
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        secrets.Insert(Secret.Create(a, 7));
        secrets.Insert(Secret.Create(b, 7));

        var byCode = secrets.Index<long>("code");

        await Assert.That(byCode.Find(7).Select(secret => secret.Id).Order().ToArray()).IsEquivalentTo(new[] { a, b }.Order().ToArray());
        await Assert.That(byCode.Get(7).GetCode()).IsEqualTo(7);
        await Assert.That(txn.GetMapFlags(byCode.Map).ValueMode).IsEqualTo(ValueMode.MultiSamelength);
    }

    [Test]
    public async Task IndexAddedLater_IsBuiltByAWriteTransaction()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            var cities = txn.Table<CityV1>();
            cities.Insert(new CityV1 { Id = 1, Country = "FR" });
            cities.Insert(new CityV1 { Id = 2, Country = "IT" });
            cities.Insert(new CityV1 { Id = 3, Country = "FR" });
            txn.Commit();
        }

        // Not built yet, which a read-only transaction can't do.
        using (var txn = db.Read())
        {
            var byCountry = txn.Table<CityV2>().ByCountry;

            await Assert.That(byCountry.Exists).IsFalse();
            Assert.Throws<InvalidOperationException>(() => byCountry.Find("FR").ToArray());
        }

        using (var txn = db.Write())
        {
            txn.Table<CityV2>();
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            var found = txn.Table<CityV2>().ByCountry.Find("FR").Select(city => city.Id).ToArray();

            await Assert.That(found).IsEquivalentTo([1L, 3L], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task UniqueIndexAddedLater_OverDuplicates_Throws()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var cities = txn.Table<CityV1>();
        cities.Insert(new CityV1 { Id = 1, Country = "FR" });
        cities.Insert(new CityV1 { Id = 2, Country = "FR" });

        var error = Assert.Throws<KeyExistsException>(() => txn.Table<CityV3>());

        await Assert.That(error.Message).Contains("cities.unique_country");
    }

    [Test]
    public async Task ReadTransaction_NoMaps_EmptyIndex()
    {
        using var db = new TestDatabase();
        using var txn = db.Read();
        var byCity = txn.Table<Person>().ByCity;

        await Assert.That(byCity.Exists).IsFalse();
        await Assert.That(byCity.Count).IsEqualTo(0UL);
        await Assert.That(byCity.Find("Paris").Any()).IsFalse();
        await Assert.That(byCity.TryGet("Paris", out _)).IsFalse();
    }

    [Test]
    public async Task GeneratedTableMembers_AndDefinitions()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();
        people.Insert(P(1, "Paris", "ann@example.com", 30));
        people.Insert(P(2, "Paris", age: 25));

        var byCity = people.ByCity;
        var byEmail = people.ByEmail;
        var byAge = people.ByAge;

        await Assert.That(Ids(byCity.Find("Paris"))).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
        await Assert.That(byEmail.Get("ann@example.com").Id).IsEqualTo(1);
        await Assert.That(Ids(byAge.Range(null, 26))).IsEquivalentTo([2]);
        await Assert.That(byAge.Info).IsSameReferenceAs(people.Indexes[2]);
        await Assert.That(people.Indexes.Select(index => index.Member).ToArray())
            .IsEquivalentTo(["Email", "City", "Age"], CollectionOrdering.Matching);

        // The definitions describe the members.
        await Assert.That(byEmail.Info.Unique).IsTrue();
        await Assert.That(byAge.Info.MapName).IsEqualTo("people.by_age");
        await Assert.That(((EntityIndexInfo<Person, string>)byCity.Info).GetValues(P(3, "Rome")).ToArray()).IsEquivalentTo(["Rome"]);
    }

    [Test]
    public async Task PrivateMember_GetsAnInternalTableMember()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var secrets = txn.Table<Secret>();
        var id = Guid.NewGuid();
        secrets.Insert(Secret.Create(id, 42));

        await Assert.That(secrets.ByCode.Get(42).Id).IsEqualTo(id);
        var getter = typeof(SecretNmdbxIndexExtensions).GetMethod(
            "get_ByCode", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        await Assert.That(getter!.IsAssembly).IsTrue();
    }

    [Test]
    public void GeneratedDefinition_NotOfTheTable_Throws()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();

        // The same entity type, but a definition the table doesn't know.
        var stranger = new EntityIndexInfo<Person, string>("City", "people.City", false, KeyMode.Usual,
            person => person.City, EntityKeys.TryEncode);

        Assert.Throws<ArgumentException>(() => txn.Table<Person>().Index(stranger));
    }

    [Test]
    public async Task ReadOnlyTableAndIndex_AllocateNothing()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            txn.Table<Person>().Insert(P(1, "Paris", "ann@example.com"));
            txn.Table<User>().Insert(new User { Id = 1, Name = "Ann" });
            txn.Commit();
        }

        using var read = db.Read();

        // Synchronous, so the counter is of this thread alone.
        static long Allocated(Action action)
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

        var tables = Allocated(() => { read.Table<Person>(); read.Table<User>(); });
        var lookup = Allocated(() => read.Table<Person>().ByEmail.Contains("ann@example.com"));
        var byName = Allocated(() => read.Table<Person>().Index<string>("City").Contains("Paris"));

        await Assert.That(tables).IsEqualTo(0L);
        await Assert.That(lookup).IsEqualTo(0L);
        await Assert.That(byName).IsEqualTo(0L);
    }

    [Test]
    public async Task UnchangedEntity_IsNotWritten()
    {
        using var db = new TestDatabase();

        // The transaction which last changed each map: the entity map, ByCity and ByEmail.
        (ulong Entity, ulong City, ulong Email) Modified()
        {
            using var txn = db.Read();
            var people = txn.Table<Person>();
            return (txn.GetMapStat(people.Map).ms_mod_txnid, txn.GetMapStat(people.ByCity.Map).ms_mod_txnid,
                txn.GetMapStat(people.ByEmail.Map).ms_mod_txnid);
        }

        void Write(Action<EntityTable<Person>> action)
        {
            using var txn = db.Write();
            action(txn.Table<Person>());
            txn.Commit();
        }

        Write(people => people.Insert(P(1, "Paris", "ann@example.com", 30)));
        var inserted = Modified();

        Write(people =>
        {
            people.Upsert(P(1, "Paris", "ann@example.com", 30));
            people.Update(P(1, "Paris", "ann@example.com", 30));
        });
        var unchanged = Modified();

        // A changed entity is written, with only the index which changed.
        Write(people => people.Upsert(P(1, "Rome", "ann@example.com", 30)));
        var changed = Modified();

        await Assert.That(unchanged).IsEqualTo(inserted);
        await Assert.That(changed.Entity).IsGreaterThan(inserted.Entity);
        await Assert.That(changed.City).IsGreaterThan(inserted.City);
        await Assert.That(changed.Email).IsEqualTo(inserted.Email);
    }

    [Test]
    public async Task ScalarIndexedWrites_AllocateOnlyTheOldEntity()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();
        people.Insert(P(1, "Paris", "ann@example.com", 30));
        var (a, b) = (P(1, "Paris", "ann@example.com", 30), P(1, "Rome!", "bob@example.com", 31));
        var flip = false;

        var unchanged = Allocated(() => people.Upsert(a));
        var read = Allocated(() => people.Get(1));
        var changed = Allocated(() => people.Update((flip = !flip) ? b : a));

        await Assert.That(unchanged).IsEqualTo(0L);
        await Assert.That(changed).IsLessThanOrEqualTo(read);
    }

    [Test]
    public async Task GetByStringKey_UsesTheCallersString()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var books = txn.Table<Book>();
        books.Insert(new Book { Isbn = "978-1", AuthorId = Guid.NewGuid() });

        // Another instance with the same text: the entity gets this one, not a string decoded from the map key.
        var isbn = new string("978-1".AsSpan());

        await Assert.That(books.Get(isbn).Isbn).IsSameReferenceAs(isbn);
        await Assert.That(books.All().Single().Isbn).IsEqualTo("978-1");
    }

    [Test]
    public async Task Enumerations_AllocateOnlyTheEntities()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();
        for (var i = 1; i <= 10; i++)
        {
            people.Insert(P(i, i % 2 == 0 ? "Paris" : "Rome", age: i));
        }

        var byCity = people.ByCity;
        var byAge = people.ByAge;
        var one = Allocated(() => people.Get(1));
        var find = Allocated(() => { foreach (var _ in byCity.Find("Paris")) { } });
        var range = Allocated(() => { foreach (var _ in byAge.Range(3, 7)) { } });
        var all = Allocated(() => { foreach (var _ in people.All()) { } });
        var none = Allocated(() => { foreach (var _ in byCity.Find("Oslo")) { } });

        await Assert.That(find).IsEqualTo(5 * one);
        await Assert.That(range).IsEqualTo(5 * one);
        await Assert.That(all).IsEqualTo(10 * one);
        await Assert.That(none).IsEqualTo(0L);
    }

    // Alone: an update rents two buffers of a size from ArrayPool<byte>.Shared, the second from the stacks its threads
    // share, which other tests renting the same size can empty, so it allocates one.
    [Test]
    [NotInParallel]
    public async Task CollectionIndexedWrites_AllocateOnlyTheOldEntity()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var articles = txn.Table<Article>();
        var (a, b) = (A(1, ["db", "cs"], ["x"], [1, 2]), A(1, ["db", "go"], ["y"], [1, 3]));
        articles.Insert(a);
        var flip = false;

        var read = Allocated(() => articles.Get(1));
        var changed = Allocated(() => articles.Update((flip = !flip) ? b : a));

        await Assert.That(changed).IsLessThanOrEqualTo(read);
    }

    [Test]
    public async Task LongStringKey_AllocatesNoMoreThanAShortOne()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var books = txn.Table<Book>();
        var (shortIsbn, longIsbn) = ("978-1", new string('9', 600));
        books.Insert(new Book { Isbn = shortIsbn });
        books.Insert(new Book { Isbn = longIsbn });

        var shortGet = Allocated(() => books.Get(shortIsbn));
        var longGet = Allocated(() => books.Get(longIsbn));
        var longContains = Allocated(() => books.Contains(longIsbn));

        await Assert.That(longGet).IsEqualTo(shortGet);
        await Assert.That(longContains).IsEqualTo(0L);
    }

    [Test]
    public async Task Reusing_FillsOneInstanceForEveryEntity()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();
        for (var i = 1; i <= 5; i++)
        {
            people.Insert(P(i, i % 2 == 0 ? "Paris" : "Rome", $"p{i}@example.com", 20 + i));
        }

        var seen = new List<(int Id, string City, string? Email, int? Age)>();
        var instances = new HashSet<Person>(ReferenceEqualityComparer.Instance);
        foreach (var person in people.All().Reusing())
        {
            seen.Add((person.Id, person.City, person.Email, person.Age));
            instances.Add(person);
        }

        // The keys, which aren't stored in the value, are set too.
        await Assert.That(instances.Count).IsEqualTo(1);
        await Assert.That(seen.Select(item => item.Id).ToArray()).IsEquivalentTo([1, 2, 3, 4, 5], CollectionOrdering.Matching);
        await Assert.That(seen[3]).IsEqualTo((4, "Paris", "p4@example.com", (int?)24));

        // An index scan fills the instance the caller gives.
        var mine = new Person();
        var paris = new List<int>();
        foreach (var person in people.ByCity.Find("Paris").Reusing(mine))
        {
            await Assert.That(person).IsSameReferenceAs(mine);
            paris.Add(person.Id);
        }

        var ages = new List<int?>();
        foreach (var person in people.ByAge.Range(22, 24).Reusing(mine))
        {
            ages.Add(person.Age);
        }

        await Assert.That(paris).IsEquivalentTo([2, 4], CollectionOrdering.Matching);
        await Assert.That(ages).IsEquivalentTo(new int?[] { 22, 23, 24 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Reusing_RefillsCollections()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var articles = txn.Table<Article>();
        articles.Insert(A(1, ["a", "b", "c"]));
        articles.Insert(A(2, ["d"]));
        articles.Insert(A(3));

        var tags = new List<string>();
        foreach (var article in articles.All().Reusing())
        {
            tags.Add(string.Join(",", article.Tags));
        }

        await Assert.That(tags).IsEquivalentTo(["a,b,c", "d", ""], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Reusing_StructsAndRecords()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var points = txn.Table<Point>();
        points.Insert(new Point { X = 1, Y = 10 });
        points.Insert(new Point { X = 2, Y = 20 });
        var named = txn.Table<Named>();
        named.Insert(new Named("a", 1));
        named.Insert(new Named("b", 2));

        var ys = new List<int>();
        foreach (var point in points.All().Reusing())
        {
            ys.Add(point.Y);
        }

        // A positional record can't be filled, so each entity is a new one, with the right values.
        var records = new List<Named>();
        foreach (var record in named.All().Reusing())
        {
            records.Add(record);
        }

        await Assert.That(ys).IsEquivalentTo([10, 20], CollectionOrdering.Matching);
        await Assert.That(records).IsEquivalentTo([new Named("a", 1), new Named("b", 2)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Reusing_AllocatesLessThanNewEntities()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();
        for (var i = 1; i <= 20; i++)
        {
            people.Insert(P(i, "Paris", age: i));
        }

        var fresh = Allocated(() => { foreach (var _ in people.All()) { } });
        var reused = Allocated(() => { foreach (var _ in people.All().Reusing()) { } });

        // Only the City strings, which MessagePack can't reuse, and the first instance.
        await Assert.That(reused).IsLessThan(fresh / 2);
    }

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

    [Test]
    public async Task Enumerations_ReuseCursors_NestedAndAbandoned()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            var people = txn.Table<Person>();
            for (var id = 1; id <= 5; id++)
            {
                people.Insert(P(id, id % 2 == 0 ? "Paris" : "Rome", age: id));
            }

            txn.Commit();
        }

        for (var round = 0; round < 2; round++)
        {
            using var txn = db.Read();
            var people = txn.Table<Person>();
            var pairs = new List<string>();

            // Two cursors at once, and enumerations left early, which release theirs.
            foreach (var outer in people.All())
            {
                foreach (var inner in people.ByCity.Find(outer.City))
                {
                    pairs.Add($"{outer.Id}-{inner.Id}");
                    break;
                }
            }

            foreach (var _ in people.ByAge.Range(1, 5))
            {
                break;
            }

            await Assert.That(pairs).IsEquivalentTo(["1-1", "2-2", "3-1", "4-2", "5-1"], CollectionOrdering.Matching);
            await Assert.That(Ids(people.ByAge.Range(2, 4))).IsEquivalentTo([2, 3, 4], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task TableCache_FollowsTheTransaction()
    {
        using var db = new TestDatabase();
        using var read = db.Read();

        // No map yet, at this snapshot.
        await Assert.That(read.Table<Person>().Exists).IsFalse();

        // On a thread of its own, as libmdbx doesn't allow a read and a write transaction on one. Joined, rather than
        // awaited, so the read transaction stays on this thread; a task could even run inline on it.
        Exception? error = null;
        var writer = new Thread(() =>
        {
            try
            {
                using var txn = db.Write();
                txn.Table<Person>().Insert(P(1, "Paris"));

                // Committed, and continued with another ID: the table opens its maps again.
                txn.Checkpoint();
                txn.Table<Person>().Insert(P(2, "Rome"));
                txn.Commit();
            }
            catch (Exception exception)
            {
                error = exception;
            }
        });
        writer.Start();
        writer.Join();

        await Assert.That(error).IsNull();

        await Assert.That(read.Table<Person>().Exists).IsFalse();

        // The same transaction object at a newer snapshot.
        read.ResetReading();
        read.RenewReading();

        await Assert.That(read.Table<Person>().Exists).IsTrue();
        await Assert.That(Ids(read.Table<Person>().ByCity.All())).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
    }

    [Test]
    public async Task LongStringKeysAndValues_Work()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var named = txn.Table<Named>();
        var people = txn.Table<Person>();
        var longName = new string('я', 200);
        var longCity = new string('c', 300);
        named.Insert(new Named(longName, 1));
        people.Insert(P(1, longCity));
        people.Insert(P(2, longCity + "z"));

        await Assert.That(named.Get(longName).Value).IsEqualTo(1);
        await Assert.That(named.Contains(longName)).IsTrue();
        await Assert.That(people.ByCity.Get(longCity).Id).IsEqualTo(1);
        await Assert.That(people.ByCity.Contains(longCity + "z")).IsTrue();
        await Assert.That(Ids(people.ByCity.Range(longCity, longCity + "z"))).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
        await Assert.That(Ids(people.ByCity.Range(null, longCity))).IsEquivalentTo([1]);
        await Assert.That(named.Erase(longName)).IsTrue();
    }

    [Test]
    public async Task Get_SetsTheCallersKey_ButCopiesBinaryKeys()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var tags = txn.Table<Tag>();
        var blobs = txn.Table<Blob>();
        tags.Insert(new Tag { Name = "beta", Uses = 2 });
        blobs.Insert(new Blob { Hash = [1, 2, 3], Size = 3 });

        var name = new string(['b', 'e', 't', 'a']);
        var hash = new byte[] { 1, 2, 3 };
        var tag = tags.Get(name);
        var blob = blobs.Get(hash);

        await Assert.That(ReferenceEquals(tag.Name, name)).IsTrue();
        await Assert.That(blob.Hash).IsEquivalentTo(hash);
        await Assert.That(ReferenceEquals(blob.Hash, hash)).IsFalse();
    }

    [Test]
    public async Task DefaultTableAndIndex_Throw()
    {
        var table = default(EntityTable<Person>);
        var index = default(EntityIndex<Person, string>);

        var error = Assert.Throws<InvalidOperationException>(() => table.TryGet(1, out _));
        Assert.Throws<InvalidOperationException>(() => _ = table.ByCity);
        Assert.Throws<InvalidOperationException>(() => index.Contains("Paris"));

        await Assert.That(error.Message).Contains("default value");
    }

    [Test]
    public void ReadOnlyTransaction_WritesThrow()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            txn.Table<Person>().Insert(P(1, "Paris"));
            txn.Table<User>().Insert(new User { Id = 1 });
            txn.Commit();
        }

        using var read = db.Read();
        var people = read.Table<Person>();

        Assert.Throws<PermissionDeniedOrNotWriteableException>(() => people.Upsert(P(2, "Rome")));
        Assert.Throws<PermissionDeniedOrNotWriteableException>(() => people.Erase(1));
        Assert.Throws<PermissionDeniedOrNotWriteableException>(() => read.Table<User>().Upsert(new User { Id = 1 }));
    }

    [Test]
    public async Task CollectionIndex_FindsEntitiesByEachElement()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var articles = txn.Table<Article>();
        articles.Insert(A(1, ["db", "cs", "db"]));
        articles.Insert(A(2, ["cs"]));
        articles.Insert(A(3));
        articles.Insert(A(4, [null, "db"]));

        var byTags = articles.ByTags;

        // A repeated element counts once, and null elements aren't indexed.
        await Assert.That(Ids(byTags.Find("db"))).IsEquivalentTo([1, 4], CollectionOrdering.Matching);
        await Assert.That(Ids(byTags.Find("cs"))).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
        await Assert.That(byTags.Get("cs").Id).IsEqualTo(1);
        await Assert.That(byTags.Count).IsEqualTo(4UL);
        await Assert.That(byTags.Info.IsCollection).IsTrue();
        await Assert.That(byTags.Info.ValueType).IsEqualTo(typeof(string));
        await Assert.That(((EntityIndexInfo<Article, string?>)byTags.Info).GetValues(A(5, ["a", null])).ToArray())
            .IsEquivalentTo(new string?[] { "a" });
    }

    [Test]
    public async Task CollectionIndex_UpdateAndErase_ChangeOnlyTheirElements()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var articles = txn.Table<Article>();
        articles.Insert(A(1, ["db", "cs"]));
        articles.Insert(A(2, ["db"]));

        articles.Update(A(1, ["cs", "go"]));

        var byTags = articles.ByTags;
        await Assert.That(Ids(byTags.Find("db"))).IsEquivalentTo([2]);
        await Assert.That(Ids(byTags.Find("cs"))).IsEquivalentTo([1]);
        await Assert.That(Ids(byTags.Find("go"))).IsEquivalentTo([1]);
        await Assert.That(byTags.Count).IsEqualTo(3UL);

        articles.Erase(1);

        await Assert.That(byTags.Find("cs").Any()).IsFalse();
        await Assert.That(byTags.Find("go").Any()).IsFalse();
        await Assert.That(byTags.Count).IsEqualTo(1UL);
    }

    [Test]
    public async Task CollectionIndex_ManyElements_KeepsDistinctValues()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var articles = txn.Table<Article>();

        // More elements than the insertion sort handles, repeated, and longer in total than the first pooled buffer.
        string[] Tags(int from) => Enumerable.Range(from, 60).Select(i => $"tag-{i % 40:D3}-{new string('x', 10)}").ToArray();
        articles.Insert(A(1, Tags(0)));
        articles.Insert(A(2, Tags(20)));

        await Assert.That(articles.ByTags.Count).IsEqualTo(80UL);
        await Assert.That(Ids(articles.ByTags.Find(Tags(0)[5]))).IsEquivalentTo([1, 2], CollectionOrdering.Matching);

        // Different elements: 20 lost, 20 gained, 20 kept.
        articles.Update(A(1, Enumerable.Range(20, 40).Select(i => $"new-{i:D3}").Concat(Tags(0).Take(20)).ToArray()));

        var tagsOfOne = articles.ByTags.All().Where(article => article.Id == 1).Count();
        await Assert.That(tagsOfOne).IsEqualTo(60);
        await Assert.That(Ids(articles.ByTags.Find(Tags(0)[25]))).IsEquivalentTo([2]);
        await Assert.That(Ids(articles.ByTags.Find("new-030"))).IsEquivalentTo([1]);
    }

    [Test]
    public async Task UniqueCollectionIndex_NoElementInTwoEntities()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var articles = txn.Table<Article>();
        articles.Insert(A(1, aliases: ["x", "y"]));

        Assert.Throws<KeyExistsException>(() => articles.Insert(A(2, ["new"], aliases: ["z", "y"])));

        // The failed write changed nothing.
        await Assert.That(articles.Contains(2)).IsFalse();
        await Assert.That(articles.ByAliases.Contains("z")).IsFalse();
        await Assert.That(articles.ByTags.Contains("new")).IsFalse();

        // An element repeated in one entity, and the elements an entity keeps, don't conflict.
        articles.Insert(A(2, aliases: ["z", "z"]));
        articles.Update(A(1, aliases: ["y", "x", "w"]));

        await Assert.That(articles.ByAliases.Get("w").Id).IsEqualTo(1);
        await Assert.That(articles.ByAliases.Get("z").Id).IsEqualTo(2);
        await Assert.That(articles.ByAliases.Count).IsEqualTo(4UL);
    }

    [Test]
    public async Task CollectionIndex_RangeReturnsAnEntityPerMatchingElement()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var articles = txn.Table<Article>();
        articles.Insert(A(1, scores: [10, 20]));
        articles.Insert(A(2, scores: [15]));
        articles.Insert(A(3, scores: [30]));

        var byScores = articles.ByScores;

        await Assert.That(Ids(byScores.Range(10, 20))).IsEquivalentTo([1, 2, 1], CollectionOrdering.Matching);
        await Assert.That(Ids(byScores.All())).IsEquivalentTo([1, 2, 1, 3], CollectionOrdering.Matching);
        await Assert.That(txn.GetMapFlags(byScores.Map).KeyMode).IsEqualTo(KeyMode.Ordinal);
    }

    [Test]
    public async Task CollectionIndexAddedLater_IsBuiltFromTheElements()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            var drafts = txn.Table<ArticleDraft>();
            drafts.Insert(new ArticleDraft { Id = 1, Tags = ["db", "cs"], Aliases = ["one"] });
            drafts.Insert(new ArticleDraft { Id = 2, Tags = ["cs"], Aliases = ["two", "2"] });
            txn.Commit();
        }

        using (var txn = db.Write())
        {
            var articles = txn.Table<Article>();

            await Assert.That(Ids(articles.ByTags.Find("cs"))).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
            await Assert.That(articles.ByAliases.Get("2").Id).IsEqualTo(2);
            await Assert.That(articles.ByAliases.Count).IsEqualTo(3UL);
        }
    }

    [Test]
    public async Task Index_InvalidLookups_Throw()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var people = txn.Table<Person>();

        var notMember = Assert.Throws<ArgumentException>(() => people.Index(person => person.City.ToUpper()));
        var notIndexed = Assert.Throws<ArgumentException>(() => people.Index(person => person.Id));
        var wrongType = Assert.Throws<ArgumentException>(() => people.Index<long>("Age"));

        await Assert.That(notMember.Message).Contains("must read an indexed member");
        await Assert.That(notIndexed.Message).Contains("NmdbxIndexAttribute");
        await Assert.That(wrongType.Message).Contains("has Int32? values, not Int64");

        // The underlying type of a nullable member works too.
        await Assert.That(people.Index<int>("Age").Info.Member).IsEqualTo("Age");
    }
}
