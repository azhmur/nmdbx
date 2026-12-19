using System.Buffers.Binary;
using MessagePack;
using nmdbx.Orm;

namespace nmdbx.Tests;

// The process has one dictionary of an entity type, so each test which builds one has an entity type of its own.

[NmdbxEntity("stories", Compressed = true)]
[MessagePackObject]
public partial class Story
{
    [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)]
    public long Id { get; set; }

    [Key(0), NmdbxIndex(Unique = true)]
    public string Title { get; set; } = "";

    [Key(1)]
    public string Body { get; set; } = "";
}

[NmdbxEntity("memos", Compressed = true)]
[MessagePackObject]
public partial class Memo
{
    [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)]
    public long Id { get; set; }

    [Key(0)]
    public string Text { get; set; } = "";
}

[NmdbxEntity("reports", Compressed = true)]
[MessagePackObject]
public partial class Report
{
    [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)]
    public long Id { get; set; }

    [Key(0)]
    public string Text { get; set; } = "";
}

[NmdbxEntity("tokens", Compressed = true)]
[MessagePackObject]
public partial class Token
{
    [IgnoreMember, NmdbxPrimaryKey]
    public int Id { get; set; }

    [Key(0)]
    public byte[] Bytes { get; set; } = [];
}

// The same map, compressed and not.
[NmdbxEntity("switched", Compressed = true)]
[MessagePackObject]
public partial class CompressedNote
{
    [IgnoreMember, NmdbxPrimaryKey]
    public int Id { get; set; }

    [Key(0)]
    public string Text { get; set; } = "";
}

[NmdbxEntity("switched")]
[MessagePackObject]
public partial class PlainNote
{
    [IgnoreMember, NmdbxPrimaryKey]
    public int Id { get; set; }

    [Key(0)]
    public string Text { get; set; } = "";
}

public class CompressionTests
{
    // Enough for the dictionary: 4,096 samples, every 4th entity written.
    private const int Trained = 4096 * 4;

    [Test]
    public async Task Entities_RoundTrip_BeforeAndAfterTheDictionary()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            var stories = txn.Table<Story>();
            for (var i = 1; i <= Trained + 500; i++)
            {
                stories.Insert(NewStory(i));
            }

            // Compressed without a dictionary at first, then with the one built from the samples.
            await Assert.That(DictionaryOf(Raw(txn, stories.Map, 1L))).IsEqualTo(0u);
            var dictionary = DictionaryOf(Raw(txn, stories.Map, Trained + 500L));
            await Assert.That(dictionary).IsNotEqualTo(0u);
            await Assert.That(Raw(txn, stories.Map, Trained + 500L).Length)
                .IsLessThan(Raw(txn, stories.Map, 1L).Length);
            await Assert.That(stories.TryGetStoredLength(1L, out var stored)).IsTrue();
            await Assert.That(stored).IsLessThan(MessagePackSerializer.Serialize(NewStory(1)).Length);
            await Assert.That(DictionaryIds(txn, "stories")).IsEquivalentTo([dictionary]);

            // Read as usual: by key, by index, in order, into one instance.
            await Assert.That(stories.Get(1L).Body).IsEqualTo(NewStory(1).Body);
            await Assert.That(stories.ByTitle.Get("Story 2100").Id).IsEqualTo(2100L);
            var count = 0;
            foreach (var story in stories.All().Reusing())
            {
                count++;
                if (story.Title != $"Story {story.Id}" || story.Body != NewStory((int)story.Id).Body)
                {
                    throw new InvalidOperationException($"Story {story.Id} reads back wrong.");
                }
            }

            await Assert.That(count).IsEqualTo(Trained + 500);

            // The indexes are kept from the compressed old values.
            var renamed = stories.Get(7L);
            renamed.Title = "Renamed";
            stories.Update(renamed);
            stories.Erase(8L);
            await Assert.That(stories.ByTitle.Contains("Story 7")).IsFalse();
            await Assert.That(stories.ByTitle.Get("Renamed").Id).IsEqualTo(7L);
            await Assert.That(stories.ByTitle.Contains("Story 8")).IsFalse();
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            var stories = txn.Table<Story>();
            await Assert.That(stories.Count).IsEqualTo((ulong)(Trained + 499));
            await Assert.That(stories.Get(Trained + 500L).Body).IsEqualTo(NewStory(Trained + 500).Body);
            await Assert.That(stories.All().Count()).IsEqualTo(Trained + 499);
        }
    }

    [Test]
    public async Task IncompressibleEntity_IsStoredSerialized()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var tokens = txn.Table<Token>();
        var token = new Token { Id = 1, Bytes = new byte[64] };
        new Random(1).NextBytes(token.Bytes);

        tokens.Insert(token);

        var serialized = MessagePackSerializer.Serialize(token);
        await Assert.That(Raw(txn, tokens.Map, 1).SequenceEqual(serialized)).IsTrue();
        await Assert.That(tokens.Get(1).Bytes.SequenceEqual(token.Bytes)).IsTrue();
    }

    [Test]
    public async Task AbortedTransaction_StoresTheDictionaryAgain()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            var memos = txn.Table<Memo>();
            for (var i = 1; i <= Trained + 10; i++)
            {
                memos.Insert(new Memo { Text = Text(i) });
            }

            // Not committed: neither the memos nor the dictionary are stored.
        }

        uint dictionary;
        using (var txn = db.Write())
        {
            var memos = txn.Table<Memo>();
            memos.Insert(new Memo { Text = Text(1) });
            dictionary = DictionaryOf(Raw(txn, memos.Map, 1L));
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            await Assert.That(dictionary).IsNotEqualTo(0u);
            await Assert.That(DictionaryIds(txn, "memos")).IsEquivalentTo([dictionary]);
            await Assert.That(txn.Table<Memo>().Get(1L).Text).IsEqualTo(Text(1));
        }
    }

    [Test]
    public async Task AnotherDatabase_GetsACopyOfTheDictionary()
    {
        using var first = new TestDatabase();
        using var second = new TestDatabase();
        using (var txn = first.Write())
        {
            for (var i = 1; i <= Trained + 10; i++)
            {
                txn.Table<Report>().Insert(new Report { Text = Text(i) });
            }

            txn.Commit();
        }

        using (var txn = second.Write())
        {
            txn.Table<Report>().Insert(new Report { Text = Text(5) });
            txn.Commit();
        }

        using var read = second.Read();
        var reports = read.Table<Report>();
        await Assert.That(DictionaryIds(read, "reports")).IsEquivalentTo([DictionaryOf(Raw(read, reports.Map, 1L))]);
        await Assert.That(reports.Get(1L).Text).IsEqualTo(Text(5));
    }

    [Test]
    public async Task CompressionTurnedOnOrOff_ReadsTheStoredEntities()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        // Repeats, which LZ4 compresses without a dictionary.
        var text = string.Concat(Enumerable.Repeat(Text(1), 3));
        txn.Table<CompressedNote>().Insert(new CompressedNote { Id = 1, Text = text });
        txn.Table<PlainNote>().Insert(new PlainNote { Id = 2, Text = Text(2) });

        await Assert.That(Raw(txn, txn.Table<PlainNote>().Map, 1)[0]).IsEqualTo((byte)0xC1);
        await Assert.That(txn.Table<PlainNote>().Get(1).Text).IsEqualTo(text);
        await Assert.That(txn.Table<CompressedNote>().Get(2).Text).IsEqualTo(Text(2));
    }

    [Test]
    public async Task MissingDictionary_Throws()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var notes = txn.Table<PlainNote>();

        // A value compressed with the dictionary 12345, which the database doesn't have.
        txn.Upsert(notes.Map, EntityKeys.Encode(3, stackalloc byte[EntityKeys.BufferSize]), [0xC1, 10, 0, 0, 0x30, 0x39, 0xA0]);

        await Assert.That(() => notes.Get(3)).Throws<InvalidDataException>().WithMessageContaining("12345");
    }

    private static Story NewStory(int i) => new()
    {
        Title = $"Story {i}",
        Body = $"Story {i} is about storing entities in libmdbx, compressed with LZ4 and a dictionary. " + Text(i),
    };

    private static string Text(int i)
        => $"Each value repeats words which the others have too, such as database, transaction and entity, number {i}.";

    private static byte[] Raw(Txn txn, MapHandle map, long key)
        => txn.Get(map, EntityKeys.Encode(key, stackalloc byte[EntityKeys.BufferSize])).ToArray();

    private static byte[] Raw(Txn txn, MapHandle map, int key)
        => txn.Get(map, EntityKeys.Encode(key, stackalloc byte[EntityKeys.BufferSize])).ToArray();

    // The dictionary of a compressed value: after the marker and the length, as a varint.
    private static uint DictionaryOf(byte[] value)
    {
        if (value[0] != 0xC1)
        {
            throw new InvalidOperationException("The value is not compressed.");
        }

        var position = 1;
        while ((value[position++] & 0x80) != 0)
        {
        }

        return BinaryPrimitives.ReadUInt32BigEndian(value.AsSpan(position));
    }

    // The IDs of the dictionaries stored for the map: the keys are the map name, a 0 byte and the ID.
    private static List<uint> DictionaryIds(Txn txn, string mapName)
    {
        var ids = new List<uint>();
        using var cursor = txn.OpenCursor(txn.OpenMap("nmdbx.dictionaries"));
        for (var found = cursor.Move(MoveOperation.First, out var key, out _); found; found = cursor.Move(MoveOperation.Next, out key, out _))
        {
            if (key.Length == mapName.Length + 5 && TestDatabase.Text(key[..mapName.Length]) == mapName && key[mapName.Length] == 0)
            {
                ids.Add(BinaryPrimitives.ReadUInt32BigEndian(key[(mapName.Length + 1)..]));
            }
        }

        return ids;
    }
}
