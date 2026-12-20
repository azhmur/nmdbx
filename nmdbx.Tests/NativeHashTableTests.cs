using System.Runtime.InteropServices;

namespace nmdbx.Tests;

public class NativeHashTableTests
{
    private readonly record struct Hash(ulong A, ulong B, ulong C, ulong D)
    {
        public override int GetHashCode() => throw new InvalidOperationException("Already hashed.");
    }

    private sealed class Cache : IDisposable
    {
        public readonly NativeHashTable<ulong, int> Entries = new(32);

        public void Dispose() => this.Entries.Dispose();
    }

    [Test]
    public async Task OwnedTable_ClassFieldSurvivesAwait()
    {
        using var cache = new Cache();
        await Assert.That(cache.Entries.Capacity).IsEqualTo((nuint)32);
        await Assert.That(cache.Entries.TryAdd(12, 34)).IsTrue();
        await Task.Yield();
        await Assert.That(cache.Entries.TryGetValue(12, out var value)).IsTrue();
        await Assert.That(value).IsEqualTo(34);
        await Assert.That(cache.Entries.Count).IsEqualTo((nuint)1);
    }

    [Test]
    public void Dispose_IsIdempotentAndPreventsFurtherBufferAccess()
    {
        CheckDisposed(new NativeHashTable<ulong, int>(1));
        CheckDisposed(new NativeHashTable<ulong, int>(new byte[100]));
        unsafe
        {
            CheckDisposed(new NativeHashTable<ulong, int>(NativeMemory.Alloc(100), 100, ownsBuffer: true));
        }

        static void CheckDisposed(NativeHashTable<ulong, int> table)
        {
            table.TryAdd(0, 1);
            table.Dispose();
            table.Dispose();
            Assert.Throws<ObjectDisposedException>(() => _ = table.Count);
            Assert.Throws<ObjectDisposedException>(() => table.TryGetValue(0, out _));
            Assert.Throws<ObjectDisposedException>(() => table.TryAdd(1, 1));
            Assert.Throws<ObjectDisposedException>(() => table.TryUpsert(0, 2));
            Assert.Throws<ObjectDisposedException>(() => table.Remove(0));
            Assert.Throws<ObjectDisposedException>(() => table.RemoveWhere(_ => true));
            Assert.Throws<ObjectDisposedException>(table.Clear);
        }
    }

    [Test]
    public async Task FullTable_DistinguishesWideKeysAndReusesRemovedSlot()
    {
        using var table = new NativeHashTable<Hash, ulong>(3);
        var first = new Hash(2, 0, 0, 1);
        var last = new Hash(2, 0, 0, 2);
        var missing = new Hash(2, 0, 0, 3);

        // Both wide keys select bucket 2 and differ only in the last word.
        var added = table.TryAdd(first, 1) && table.TryAdd(default, 0) && table.TryAdd(last, 2);
        var rejected = !table.TryAdd(last, 42) && !table.TryUpsert(missing, 3);
        var unchanged = table.TryGetValue(last, out var original) && original == 2;
        var replaced = table.TryUpsert(last, 4);
        var removed = !table.Remove(missing) && table.Remove(first) && !table.TryGetValue(first, out _);
        var kept = table.TryGetValue(default, out var zero) && zero == 0 &&
                   table.TryGetValue(last, out var updated) && updated == 4;
        var reused = table.Count == 2 && table.TryAdd(missing, 3) && table.Count == 3;

        await Assert.That(added).IsTrue();
        await Assert.That(rejected).IsTrue();
        await Assert.That(unchanged).IsTrue();
        await Assert.That(replaced).IsTrue();
        await Assert.That(removed).IsTrue();
        await Assert.That(kept).IsTrue();
        await Assert.That(reused).IsTrue();
    }

    [Test]
    public async Task Collisions_UnlinkMiddleHeadAndTailThenReuseEverySlot()
    {
        using var table = new NativeHashTable<uint, uint>(5);
        // All five keys select bucket 1. Removing a middle link must preserve both sides.
        for (uint key = 1; key <= 21; key += 5)
        {
            await Assert.That(table.TryAdd(key, key + 1)).IsTrue();
        }

        foreach (uint key in new uint[] { 11, 1, 21 })
        {
            await Assert.That(table.Remove(key)).IsTrue();
            await Assert.That(table.Remove(key)).IsFalse();
        }

        foreach (uint key in new uint[] { 0, 5, 10 })
        {
            await Assert.That(table.TryAdd(key, key + 1)).IsTrue();
        }

        await Assert.That(table.Count).IsEqualTo(table.Capacity);
        foreach (uint key in new uint[] { 6, 16, 0, 5, 10 })
        {
            await Assert.That(table.TryGetValue(key, out var value)).IsTrue();
            await Assert.That(value).IsEqualTo(key + 1);
        }

        table.Remove(5);
        table.Clear();
        await Assert.That(table.Count).IsEqualTo((nuint)0);
        for (uint key = 0; key < 5; key++)
        {
            await Assert.That(table.TryAdd(key, key)).IsTrue();
        }

        await Assert.That(table.TryGetValue(16, out _)).IsFalse();
    }

    [Test]
    public async Task RemoveWhere_ReclaimsOldValuesAndKeepsCutoffAcrossCollisions()
    {
        using var table = new NativeHashTable<uint, ulong>(6);
        // The first two, middle and last links in bucket 1 are old.
        table.TryAdd(1, 1);
        table.TryAdd(7, 2);
        table.TryAdd(13, 9);
        table.TryAdd(19, 3);
        table.TryAdd(25, 10);
        table.TryAdd(31, 4);

        await Assert.That(table.RemoveWhere(id => id < 9)).IsEqualTo((nuint)4);
        await Assert.That(table.Count).IsEqualTo((nuint)2);
        await Assert.That(table.TryGetValue(13, out var cutoff)).IsTrue();
        await Assert.That(cutoff).IsEqualTo(9UL);
        await Assert.That(table.TryGetValue(25, out var newer)).IsTrue();
        await Assert.That(newer).IsEqualTo(10UL);
        foreach (uint key in new uint[] { 1, 7, 19, 31 })
        {
            await Assert.That(table.TryGetValue(key, out _)).IsFalse();
            await Assert.That(table.TryAdd(key, 11)).IsTrue();
        }

        await Assert.That(table.RemoveWhere(id => id < 9)).IsEqualTo((nuint)0);
        await Assert.That(table.RemoveWhere(_ => true)).IsEqualTo(table.Capacity);
        await Assert.That(table.Count).IsEqualTo((nuint)0);
    }

    [Test]
    public async Task RemoveWhere_BatchesVisitOnlySelectedBuckets()
    {
        using var table = new NativeHashTable<uint, int>(4);
        table.TryAdd(0, 1);
        table.TryAdd(2, 2);
        table.TryAdd(6, 3);
        table.TryAdd(3, 4);
        await Assert.That(table.RemoveWhere(id => id < 4, 0, 2)).IsEqualTo((nuint)1);
        await Assert.That(table.TryGetValue(2, out _)).IsTrue();
        await Assert.That(table.RemoveWhere(id => id < 4, 2, 2)).IsEqualTo((nuint)2);
        await Assert.That(table.TryGetValue(3, out _)).IsTrue();
        await Assert.That(table.Count).IsEqualTo((nuint)1);
        Assert.Throws<ArgumentOutOfRangeException>(() => table.RemoveWhere(_ => true, 1, nuint.MaxValue));
    }

    [Test]
    public async Task RemoveWhere_RejectsReentrantWritesAndRecoversAfterException()
    {
        using var table = new NativeHashTable<uint, int>(2);
        table.TryAdd(0, 1);
        table.TryAdd(1, 2);
        Assert.Throws<InvalidOperationException>(() => table.RemoveWhere(id => id == 1 || table.Remove(1)));
        await Assert.That(table.Count).IsEqualTo((nuint)1);
        await Assert.That(table.TryAdd(2, 3)).IsTrue();
        await Assert.That(table.TryGetValue(1, out _)).IsTrue();
    }

    [Test]
    public async Task BorrowedNativeBuffer_UsesOnlySuppliedBytesAndRemainsCallerOwned()
    {
        bool inserted, cleared, bounds;
        unsafe
        {
            var size = NativeHashTable<byte, Hash>.GetByteCount(1);
            var buffer = (byte*)NativeMemory.Alloc(size + 2);
            try
            {
                NativeMemory.Fill(buffer, size + 2, 0xff);
                using (var table = new NativeHashTable<byte, Hash>(buffer + 1, size))
                {
                    var hash = new Hash(1, 2, 3, 4);
                    inserted = table.Count == 0 && table.Capacity == 1 && table.TryAdd(255, hash) &&
                               table.Count == 1 && table.TryGetValue(255, out var value) && value == hash;
                    table.Clear();
                    cleared = table.Count == 0 && !table.TryGetValue(255, out _) && table.TryAdd(0, default);
                }

                bounds = buffer[0] == 0xff && buffer[size + 1] == 0xff;
            }
            finally
            {
                NativeMemory.Free(buffer);
            }
        }

        await Assert.That(inserted).IsTrue();
        await Assert.That(cleared).IsTrue();
        await Assert.That(bounds).IsTrue();
    }

    [Test]
    public async Task MixedOperations_MatchDictionary()
    {
        const int capacity = 31;
        using var table = new NativeHashTable<uint, int>(new byte[(int)NativeHashTable<uint, int>.GetByteCount(capacity)]);
        var expected = new Dictionary<uint, int>();
        var random = new Random(42);
        for (var i = 0; i < 10_000; i++)
        {
            uint key = (uint)random.Next(2 * capacity);
            bool actual, wanted;
            switch (random.Next(3))
            {
                case 0:
                    actual = table.TryAdd(key, i);
                    wanted = expected.Count < capacity && expected.TryAdd(key, i);
                    break;
                case 1:
                    actual = table.TryUpsert(key, i);
                    wanted = expected.Count < capacity || expected.ContainsKey(key);
                    if (wanted)
                    {
                        expected[key] = i;
                    }

                    break;
                default:
                    actual = table.Remove(key);
                    wanted = expected.Remove(key);
                    break;
            }

            if (actual != wanted || table.Count != (nuint)expected.Count ||
                table.TryGetValue(key, out var value) != expected.TryGetValue(key, out var reference) ||
                value != reference)
            {
                throw new InvalidOperationException($"Mismatch at operation {i} on key {key}.");
            }
        }

        var matches = 0;
        foreach (var pair in expected)
        {
            if (table.TryGetValue(pair.Key, out var value) && value == pair.Value)
            {
                matches++;
            }
        }

        await Assert.That(matches).IsEqualTo(expected.Count);
    }

    [Test]
    public async Task ByteCount_UsesNarrowIndexesUntilSlotNumbersExceedUInt32()
    {
        nuint capacity = uint.MaxValue;
        var narrow = NativeHashTable<Hash, ulong>.GetByteCount(capacity);
        var wide = NativeHashTable<Hash, ulong>.GetByteCount(capacity + 1);
        await Assert.That((ulong)narrow).IsEqualTo(16UL + 48UL * uint.MaxValue);
        await Assert.That((ulong)wide).IsEqualTo(16UL + 56UL * (uint.MaxValue + 1UL));
    }

    [Test]
    public void InvalidStorage_IsRejected()
    {
        var tooSmall = new byte[(int)NativeHashTable<uint, ulong>.GetByteCount(1) - 1];
        Assert.Throws<ArgumentOutOfRangeException>(() => new NativeHashTable<uint, ulong>(0));
        Assert.Throws<OverflowException>(() => new NativeHashTable<uint, ulong>(nuint.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NativeHashTable<uint, ulong>(tooSmall));
        Assert.Throws<OverflowException>(() => NativeHashTable<uint, ulong>.GetByteCount(nuint.MaxValue));
        unsafe
        {
            Assert.Throws<ArgumentNullException>(() => new NativeHashTable<uint, ulong>(null, 100));
        }
    }
}
