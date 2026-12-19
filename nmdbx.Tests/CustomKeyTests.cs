using System.Buffers.Binary;
using MessagePack;
using nmdbx.Orm;
using SerializerFoundation;

namespace nmdbx.Tests;

// A key type of its own: 16 bytes in big-endian order, so the maps order the keys like the values, and a MessagePack
// formatter where it's serialized in the value.
[MessagePackFormatter(typeof(Hash128Formatter<,>))]
public readonly record struct Hash128(ulong High, ulong Low) : INmdbxKey<Hash128>
{
    public int EncodeKey(Span<byte> buffer)
    {
        BinaryPrimitives.WriteUInt64BigEndian(buffer, this.High);
        BinaryPrimitives.WriteUInt64BigEndian(buffer[8..], this.Low);
        return 16;
    }

    public static Hash128 DecodeKey(ReadOnlySpan<byte> key)
        => new(BinaryPrimitives.ReadUInt64BigEndian(key), BinaryPrimitives.ReadUInt64BigEndian(key[8..]));
}

public sealed class Hash128Formatter<TWriteBuffer, TReadBuffer> : IMessagePackFormatter<TWriteBuffer, TReadBuffer, Hash128>
    where TWriteBuffer : struct, IWriteBuffer, allows ref struct
    where TReadBuffer : struct, IReadBuffer, allows ref struct
{
    public void Initialize(MessagePackFormatterResolver resolver)
    {
    }

    public void Serialize(ref TWriteBuffer buffer, ref SerializeState state, Hash128 value)
    {
        Span<byte> bytes = stackalloc byte[16];
        value.EncodeKey(bytes);
        buffer.WriteBinary(bytes);
    }

    public void Deserialize(ref TReadBuffer buffer, ref DeserializeState state, ref Hash128 value)
    {
        if (buffer.ReadBinHeader() != 16)
        {
            throw new MessagePackSerializationException("A Hash128 isn't 16 bytes.");
        }

        Span<byte> bytes = stackalloc byte[16];
        buffer.CopyTo(bytes);
        buffer.Advance(16);
        value = Hash128.DecodeKey(bytes);
    }
}

[NmdbxEntity("hashed_blobs")]
[MessagePackObject]
public partial class HashedBlob
{
    [IgnoreMember, NmdbxPrimaryKey]
    public Hash128 Hash { get; set; }

    [Key(0)] public string Name { get; set; } = "";

    [Key(1), NmdbxIndex(Unique = true)] public Hash128 Content { get; set; }

    [Key(2), NmdbxIndex] public Hash128? Parent { get; set; }

    [Key(3), NmdbxIndex] public Hash128[] Links { get; set; } = [];
}

// The key stored in the value too.
[NmdbxEntity("stored_hashes")]
[MessagePackObject]
public partial record StoredHash([property: Key(0), NmdbxPrimaryKey(StoreInValue = true)] Hash128 Hash, [property: Key(1)] int Value);

public class CustomKeyTests
{
    private static readonly Hash128 A = new(1, 2);
    private static readonly Hash128 B = new(1, 3);
    private static readonly Hash128 C = new(2, 0);

    [Test]
    public async Task PrimaryKey_OfOwnType_RoundTripsInEncodedOrder()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            var blobs = txn.Table<HashedBlob>();
            blobs.Insert(new HashedBlob { Hash = C, Name = "c", Content = new(9, 3) });
            blobs.Insert(new HashedBlob { Hash = A, Name = "a", Content = new(9, 1) });
            blobs.Insert(new HashedBlob { Hash = B, Name = "b", Content = new(9, 2) });
            Assert.Throws<KeyExistsException>(() => blobs.Insert(new HashedBlob { Hash = A, Content = new(9, 4) }));
            txn.Commit();
        }

        using (var txn = db.Read())
        {
            var blobs = txn.Table<HashedBlob>();
            await Assert.That(blobs.Get(B).Name).IsEqualTo("b");
            await Assert.That(blobs.Get(B).Hash).IsEqualTo(B);
            await Assert.That(blobs.Contains(new Hash128(5, 5))).IsFalse();
            await Assert.That(blobs.All().Select(blob => blob.Hash).ToList()).IsEquivalentTo([A, B, C], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task PrimaryKey_OfOwnType_StoredInValue()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var table = txn.Table<StoredHash>();
        table.Insert(new StoredHash(B, 2));
        table.Insert(new StoredHash(A, 1));

        await Assert.That(table.Get(A).Value).IsEqualTo(1);
        await Assert.That(table.All().Select(entity => entity.Hash).ToList()).IsEquivalentTo([A, B], TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Indexes_OfOwnType_UniqueNullableAndCollection()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var blobs = txn.Table<HashedBlob>();
        blobs.Insert(new HashedBlob { Hash = A, Name = "a", Content = new(7, 1), Links = [B, C] });
        blobs.Insert(new HashedBlob { Hash = B, Name = "b", Content = new(7, 2), Parent = A, Links = [C] });
        blobs.Insert(new HashedBlob { Hash = C, Name = "c", Content = new(7, 3), Parent = A });

        await Assert.That(blobs.ByContent.Get(new(7, 2)).Name).IsEqualTo("b");
        await Assert.That(blobs.ByContent.Contains(new(7, 4))).IsFalse();
        Assert.Throws<KeyExistsException>(() => blobs.Insert(new HashedBlob { Hash = new(3, 3), Content = new(7, 1) }));
        await Assert.That(blobs.ByParent.Find(A).Select(blob => blob.Name).ToList()).IsEquivalentTo(["b", "c"]);
        await Assert.That(blobs.ByParent.Count).IsEqualTo(2UL);
        await Assert.That(blobs.ByLinks.Find(C).Select(blob => blob.Name).ToList()).IsEquivalentTo(["a", "b"]);

        blobs.Update(new HashedBlob { Hash = B, Name = "b", Content = new(7, 5) });
        await Assert.That(blobs.ByContent.Contains(new(7, 2))).IsFalse();
        await Assert.That(blobs.ByParent.Find(A).Select(blob => blob.Name).ToList()).IsEquivalentTo(["c"]);
        await Assert.That(blobs.ByLinks.Find(C).Select(blob => blob.Name).ToList()).IsEquivalentTo(["a"]);
    }

    [Test]
    public async Task Get_ByKeyOfOwnType_DoesNotAllocate()
    {
        using var db = new TestDatabase();
        using var txn = db.Write();
        var blobs = txn.Table<HashedBlob>();
        blobs.Insert(new HashedBlob { Hash = A, Content = new(7, 1) });

        var found = 0;
        for (var i = 0; i < 1000; i++)
        {
            found += blobs.Contains(A) && blobs.ByContent.Contains(new(7, 1)) ? 1 : 0;
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            found += blobs.Contains(A) && blobs.ByContent.Contains(new(7, 1)) ? 1 : 0;
        }

        await Assert.That(GC.GetAllocatedBytesForCurrentThread() - before).IsEqualTo(0L);
        await Assert.That(found).IsEqualTo(2000);
    }
}
