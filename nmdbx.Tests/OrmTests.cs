using MessagePack;
using nmdbx.Orm;

namespace nmdbx.Tests;

// Keys stored only as map keys by default, and set from them when read.
[NmdbxEntity("users")]
[MessagePackObject]
public partial class User
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public long Id { get; set; }

    [Key(0)]
    public string Name { get; set; } = "";

    [Key(1)]
    public List<string> Tags { get; set; } = [];
}

// Positional records can't set the key after construction, so they store it in the value.
[NmdbxEntity("by_name")]
[MessagePackObject]
public partial record Named([property: Key(0), NmdbxPrimaryKey(StoreInValue = true)] string Name, [property: Key(1)] int Value);

[NmdbxEntity("by_guid")]
[MessagePackObject]
public partial record ByGuid([property: Key(0), NmdbxPrimaryKey(StoreInValue = true)] Guid Id);

[NmdbxEntity("by_int")]
[MessagePackObject]
public partial struct Point
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public int X;

    [Key(0)]
    public int Y;
}

// The same map as Named, with another kind of keys.
[NmdbxEntity("by_name")]
[MessagePackObject]
public partial record NamedById([property: Key(0), NmdbxPrimaryKey(StoreInValue = true)] uint Id);

// A private key in a nested type, which MessagePack doesn't serialize without [Key].
public partial class Outer
{
    [NmdbxEntity("nested")]
    [MessagePackObject]
    public partial class Nested
    {
        [NmdbxPrimaryKey]
        private int id;

        [Key(0)]
        public string Label { get; set; } = "";

        public static Nested Create(int id) => new() { id = id, Label = "n" + id };

        public int GetId() => this.id;
    }
}

[MessagePackObject]
public class EntityBase
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public ulong Id { get; set; }
}

// The key declared in the base class.
[NmdbxEntity("derived")]
[MessagePackObject]
public partial class Derived : EntityBase
{
    [Key(0)]
    public string Text { get; set; } = "";
}

// A readonly struct, which stores the key in the value, with a key named by a keyword.
[NmdbxEntity("frozen")]
[MessagePackObject]
public readonly partial struct Frozen(byte[] @event, int value)
{
    [Key(0)]
    [NmdbxPrimaryKey(StoreInValue = true)]
    public readonly byte[] @event = @event;

    [Key(1)]
    public readonly int Value = value;
}

// The default spelled out.
[NmdbxEntity("accounts")]
[MessagePackObject]
public partial class Account
{
    [IgnoreMember]
    [NmdbxPrimaryKey(StoreInValue = false)]
    public long Id { get; set; }

    [Key(0)]
    public string Owner { get; set; } = "";
}

[NmdbxEntity("tags")]
[MessagePackObject]
public partial struct Tag
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public string Name;

    [Key(0)]
    public int Uses;
}

[NmdbxEntity("sessions")]
[MessagePackObject]
public partial class Session
{
    [IgnoreMember]
    [NmdbxPrimaryKey]
    public Guid Id { get; private set; }

    [Key(0)]
    public int Hits { get; set; }

    public static Session Create(Guid id, int hits) => new() { Id = id, Hits = hits };
}

public class OrmTests
{
    [Test]
    public async Task Insert_ThenGet_InLaterTransaction_ReturnsEntity()
    {
        using var db = new TestDatabase();

        using (var txn = db.Write())
        {
            txn.Table<User>().Insert(new User { Id = 1, Name = "Ann", Tags = ["admin", "dev"] });
            txn.Commit();
        }

        User user;
        using (var txn = db.Read())
        {
            user = txn.Table<User>().Get(1L);
        }

        await Assert.That(user.Id).IsEqualTo(1);
        await Assert.That(user.Name).IsEqualTo("Ann");
        await Assert.That(user.Tags).IsEquivalentTo(["admin", "dev"]);
    }

    [Test]
    public async Task Insert_ExistingKey_ThrowsAndTryInsertReturnsFalse()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var users = txn.Table<User>();

        users.Insert(new User { Id = 1, Name = "Ann" });

        Assert.Throws<KeyExistsException>(() => users.Insert(new User { Id = 1, Name = "Bob" }));
        await Assert.That(users.TryInsert(new User { Id = 1, Name = "Bob" })).IsFalse();
        await Assert.That(users.TryInsert(new User { Id = 2, Name = "Bob" })).IsTrue();
        await Assert.That(users.Get(1L).Name).IsEqualTo("Ann");
    }

    [Test]
    public async Task Update_OverwritesExistingAndThrowsForMissing()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var users = txn.Table<User>();

        users.Insert(new User { Id = 1, Name = "Ann" });
        users.Update(new User { Id = 1, Name = "Anna" });

        Assert.Throws<NotFoundException>(() => users.Update(new User { Id = 2, Name = "Bob" }));
        await Assert.That(users.Get(1L).Name).IsEqualTo("Anna");
        await Assert.That(users.Contains(2L)).IsFalse();
    }

    [Test]
    public async Task Upsert_InsertsAndOverwrites()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var users = txn.Table<User>();

        users.Upsert(new User { Id = 1, Name = "Ann" });
        users.Upsert(new User { Id = 1, Name = "Anna" });

        await Assert.That(users.Count).IsEqualTo(1UL);
        await Assert.That(users.Get(1L).Name).IsEqualTo("Anna");
    }

    [Test]
    public async Task Erase_RemovesEntity()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var users = txn.Table<User>();
        users.Insert(new User { Id = 1, Name = "Ann" });

        await Assert.That(users.Erase(1L)).IsTrue();
        await Assert.That(users.Erase(1L)).IsFalse();
        await Assert.That(users.TryGet(1L, out _)).IsFalse();
        Assert.Throws<NotFoundException>(() => users.Get(1L));
    }

    [Test]
    public async Task Clear_RemovesAllEntities()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var users = txn.Table<User>();
        users.Insert(new User { Id = 1 });
        users.Insert(new User { Id = 2 });

        users.Clear();

        await Assert.That(users.Count).IsEqualTo(0UL);
        await Assert.That(users.All().Count()).IsEqualTo(0);
    }

    [Test]
    public async Task All_SignedIntegerKeys_InNumericOrder()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var points = txn.Table<Point>();

        foreach (var x in new[] { 5, -1, int.MaxValue, 0, int.MinValue, 42, -300 })
        {
            points.Insert(new Point { X = x, Y = x * 2 });
        }

        var xs = points.All().Select(point => point.X).ToArray();

        await Assert.That(xs).IsEquivalentTo([int.MinValue, -300, -1, 0, 5, 42, int.MaxValue], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(points.Get(-300).Y).IsEqualTo(-600);
        await Assert.That(txn.GetMapFlags(points.Map).KeyMode).IsEqualTo(KeyMode.Ordinal);
    }

    [Test]
    public async Task LongKeys_UseOrdinalKeysOfTheLibrary()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var users = txn.Table<User>();
        users.Insert(new User { Id = -7, Name = "Ann" });

        // Stored with the key mapping of Keys, so the raw API finds it too.
        var found = txn.TryGet(users.Map, Keys.FromInt64(-7), out ReadOnlySpan<byte> _);

        await Assert.That(found).IsTrue();
    }

    [Test]
    public async Task All_StringKeys_InOrdinalOrder()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var named = txn.Table<Named>();

        foreach (var name in new[] { "b", "a", "ab", "", "B", "я" })
        {
            named.Insert(new Named(name, name.Length));
        }

        var names = named.All().Select(entity => entity.Name).ToArray();

        await Assert.That(names).IsEquivalentTo(["", "B", "a", "ab", "b", "я"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(named.Get("ab")).IsEqualTo(new Named("ab", 2));
    }

    [Test]
    public async Task StringKey_LongerThanStackBuffer_RoundTrips()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var named = txn.Table<Named>();
        var name = new string('x', 400);

        named.Insert(new Named(name, 1));

        await Assert.That(named.Get(name).Value).IsEqualTo(1);
    }

    [Test]
    public async Task All_GuidKeys_InTextOrder()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var table = txn.Table<ByGuid>();
        var ids = Enumerable.Range(0, 20).Select(_ => Guid.NewGuid()).ToArray();

        foreach (var id in ids)
        {
            table.Insert(new ByGuid(id));
        }

        var stored = table.All().Select(entity => entity.Id.ToString()).ToArray();
        var expected = ids.Select(id => id.ToString()).Order(StringComparer.Ordinal).ToArray();

        await Assert.That(stored).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(table.Contains(ids[3])).IsTrue();
    }

    [Test]
    public async Task ReadTransaction_MissingMap_IsEmptyTable()
    {
        using var db = new TestDatabase();
        using var txn = db.Read();
        var users = txn.Table<User>();

        await Assert.That(users.Exists).IsFalse();
        await Assert.That(users.Count).IsEqualTo(0UL);
        await Assert.That(users.TryGet(1L, out _)).IsFalse();
        await Assert.That(users.Contains(1L)).IsFalse();
        await Assert.That(users.All().Any()).IsFalse();
        Assert.Throws<NotFoundException>(() => users.Get(1L));
        Assert.Throws<InvalidOperationException>(() => _ = users.Map);
    }

    [Test]
    public async Task Get_WrongKeyType_Throws()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var users = txn.Table<User>();

        // An int literal is not the long key of User.
        var error = Assert.Throws<ArgumentException>(() => users.Get(1));

        await Assert.That(error.Message).Contains("Int64");
    }

    [Test]
    public void Insert_NullKey_Throws()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();

        Assert.Throws<ArgumentNullException>(() => txn.Table<Named>().Insert(new Named(null!, 0)));
    }

    [Test]
    public void Table_SameMapWithOtherKeyKind_Throws()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            txn.Table<Named>().Insert(new Named("a", 1));
            txn.Commit();
        }

        // libmdbx lets an empty map change its flags, so the conflict shows once the map has data.
        // Both a write and a read transaction, and the first open of the map in each.
        using (var txn = db.Write())
        {
            Assert.Throws<IncompatibleOperationException>(() => txn.Table<NamedById>());
        }

        using (var txn = db.Read())
        {
            Assert.Throws<IncompatibleOperationException>(() => txn.Table<NamedById>());
        }
    }

    [Test]
    public async Task GeneratedMapping_NestedTypeWithPrivateKey_RoundTrips()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var table = txn.Table<Outer.Nested>();

        table.Insert(Outer.Nested.Create(-5));
        table.Insert(Outer.Nested.Create(3));

        await Assert.That(table.Get(-5).GetId()).IsEqualTo(-5);
        await Assert.That(table.Get(-5).Label).IsEqualTo("n-5");
        await Assert.That(table.All().Select(entity => entity.GetId()).ToArray())
            .IsEquivalentTo([-5, 3], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(EntityTable<Outer.Nested>.MapName).IsEqualTo("nested");
    }

    [Test]
    public async Task GeneratedMapping_KeyInBaseClass_RoundTrips()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var table = txn.Table<Derived>();

        table.Insert(new Derived { Id = 7, Text = "seven" });

        await Assert.That(table.Get(7UL).Text).IsEqualTo("seven");
        await Assert.That(txn.GetMapFlags(table.Map).KeyMode).IsEqualTo(KeyMode.Ordinal);
    }

    [Test]
    public async Task GeneratedMapping_ReadonlyStructWithBinaryKey_RoundTrips()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var table = txn.Table<Frozen>();

        table.Insert(new Frozen([2, 0], 20));
        table.Insert(new Frozen([1, 9, 9], 10));

        await Assert.That(table.Get(new byte[] { 2, 0 }).Value).IsEqualTo(20);
        await Assert.That(table.All().Select(entity => entity.Value).ToArray())
            .IsEquivalentTo([10, 20], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task KeyNotStoredInValue_IsSetFromMapKey()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var accounts = txn.Table<Account>();

        accounts.Insert(new Account { Id = -42, Owner = "ann" });
        accounts.Insert(new Account { Id = 7, Owner = "bob" });

        var account = accounts.Get(-42L);
        var found = accounts.TryGet(7L, out var other);
        var all = accounts.All().Select(entity => $"{entity.Id}={entity.Owner}").ToArray();

        // The value holds only the owner.
        Span<byte> buffer = stackalloc byte[EntityKeys.BufferSize];
        var value = MessagePackSerializer.ConvertToJson(txn.Get(accounts.Map, EntityKeys.Encode(-42L, buffer)).ToArray());

        await Assert.That(account.Id).IsEqualTo(-42);
        await Assert.That(account.Owner).IsEqualTo("ann");
        await Assert.That(found).IsTrue();
        await Assert.That(other!.Id).IsEqualTo(7);
        await Assert.That(all).IsEquivalentTo(["-42=ann", "7=bob"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(value).IsEqualTo("[\"ann\"]");
    }

    [Test]
    public async Task KeyNotStoredInValue_StructWithStringField()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var tags = txn.Table<Tag>();

        tags.Upsert(new Tag { Name = "beta", Uses = 2 });
        tags.Upsert(new Tag { Name = "alpha", Uses = 1 });

        await Assert.That(tags.Get("beta").Name).IsEqualTo("beta");
        await Assert.That(tags.All().Select(tag => $"{tag.Name}={tag.Uses}").ToArray())
            .IsEquivalentTo(["alpha=1", "beta=2"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task KeyNotStoredInValue_PrivateSetter()
    {
        using var db = new TestDatabase();
        var id = Guid.NewGuid();

        using (var txn = db.Write())
        {
            txn.Table<Session>().Insert(Session.Create(id, 3));
            txn.Commit();
        }

        Session session;
        using (var txn = db.Read())
        {
            session = txn.Table<Session>().Get(id);
        }

        await Assert.That(session.Id).IsEqualTo(id);
        await Assert.That(session.Hits).IsEqualTo(3);
    }

    [Test]
    public async Task EntityKeys_DecodeReversesEncode()
    {
        var buffer = new byte[EntityKeys.BufferSize];
        var guid = Guid.NewGuid();
        var longText = new string('я', 300);

        await Assert.That(EntityKeys.DecodeInt32(EntityKeys.Encode(int.MinValue, buffer))).IsEqualTo(int.MinValue);
        await Assert.That(EntityKeys.DecodeInt32(EntityKeys.Encode(-1, buffer))).IsEqualTo(-1);
        await Assert.That(EntityKeys.DecodeUInt32(EntityKeys.Encode(uint.MaxValue, buffer))).IsEqualTo(uint.MaxValue);
        await Assert.That(EntityKeys.DecodeInt64(EntityKeys.Encode(long.MinValue, buffer))).IsEqualTo(long.MinValue);
        await Assert.That(EntityKeys.DecodeInt64(EntityKeys.Encode(long.MaxValue, buffer))).IsEqualTo(long.MaxValue);
        await Assert.That(EntityKeys.DecodeUInt64(EntityKeys.Encode(ulong.MaxValue, buffer))).IsEqualTo(ulong.MaxValue);
        await Assert.That(EntityKeys.DecodeGuid(EntityKeys.Encode(guid, buffer))).IsEqualTo(guid);
        await Assert.That(EntityKeys.DecodeString(EntityKeys.Encode(longText, buffer))).IsEqualTo(longText);
        await Assert.That(EntityKeys.DecodeBytes(EntityKeys.Encode(new byte[] { 1, 2 }, buffer))).IsEquivalentTo([(byte)1, (byte)2]);
        Assert.Throws<InvalidOperationException>(() => EntityKeys.DecodeInt64(new byte[4]));
        Assert.Throws<InvalidOperationException>(() => EntityKeys.DecodeGuid(new byte[8]));
    }

    [Test]
    public async Task Table_WithOptions_UsesThemForBothDirections()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var table = txn.Table<ByGuid>(MessagePackSerializerOptions.DotNetOptimized);
        var id = Guid.NewGuid();

        table.Insert(new ByGuid(id));

        await Assert.That(table.Get(id).Id).IsEqualTo(id);
        // The value is the binary Guid of DotNetOptimized, not the 36 characters of its text.
        await Assert.That(txn.Get(table.Map, (ReadOnlySpan<byte>)id.ToByteArray(bigEndian: true)).Length).IsLessThan(36);
    }
}
