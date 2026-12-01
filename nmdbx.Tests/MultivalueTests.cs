using System.Runtime.InteropServices;
using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

/// <summary>The methods of the C++ API for maps with multiple values per key.</summary>
public class MultivalueTests
{
    [Test]
    public async Task PutMultipleSamelength_WritesAllValues()
    {
        using var db = new TestDatabase();
        nuint written;
        string values;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("multi", KeyMode.Usual, ValueMode.MultiSamelength);
            written = txn.PutMultipleSamelength(map, "k", new uint[] { 3, 1, 2 }, PutMode.Upsert);
            values = ReadValues(txn, map, "k");
        }

        await Assert.That(written).IsEqualTo((nuint)3);
        await Assert.That(values).IsEqualTo("1,2,3");
    }

    [Test]
    public async Task PutMultipleSamelength_Bytes_WritesAllValues()
    {
        using var db = new TestDatabase();
        nuint written;
        string values;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("multi", KeyMode.Usual, ValueMode.MultiSamelength);
            written = txn.PutMultipleSamelength(map, "k"u8, 2, "bbaacc"u8, PutMode.Upsert);
            values = ReadText(txn, map, "k");
        }

        await Assert.That(written).IsEqualTo((nuint)3);
        await Assert.That(values).IsEqualTo("aa,bb,cc");
    }

    [Test]
    public void PutMultipleSamelength_RejectsPartialValue()
    {
        using var db = new TestDatabase();

        using var txn = db.Write();
        var map = txn.CreateMap("multi", KeyMode.Usual, ValueMode.MultiSamelength);
        Assert.Throws<ArgumentException>(() => txn.PutMultipleSamelength(map, "k"u8, 2, "abc"u8, PutMode.Upsert));
    }

    [Test]
    public async Task PutMultipleSamelength_InsertUnique_ExistingKey()
    {
        using var db = new TestDatabase();
        nuint written;
        bool broken = false;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("multi", KeyMode.Usual, ValueMode.MultiSamelength);
            txn.PutMultipleSamelength(map, "k", new uint[] { 1 }, PutMode.Upsert);

            written = txn.PutMultipleSamelength(map, "k", new uint[] { 2, 3 }, PutMode.InsertUnique, allowPartial: true);

            try
            {
                txn.PutMultipleSamelength(map, "k", new uint[] { 4 }, PutMode.InsertUnique);
            }
            catch (KeyExistsException)
            {
                // The transaction is broken now, so the commit must fail.
                broken = Throws(txn.Commit);
            }
        }

        await Assert.That(written).IsEqualTo((nuint)0);
        await Assert.That(broken).IsTrue();
    }

    [Test]
    public async Task Cursor_PutMultipleSamelength_WritesAllValues()
    {
        using var db = new TestDatabase();
        nuint written;
        string values;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("multi", KeyMode.Ordinal, ValueMode.MultiSamelength);

            using (var cursor = txn.OpenCursor(map))
            {
                written = cursor.PutMultipleSamelength(7u, new ulong[] { 30, 10, 20 }, PutMode.Upsert);
            }

            values = ReadValues64(txn, map, 7u);
        }

        await Assert.That(written).IsEqualTo((nuint)3);
        await Assert.That(values).IsEqualTo("10,20,30");
    }

    [Test]
    public async Task Get_ReturnsFirstValueAndCount()
    {
        using var db = new TestDatabase();
        string first;
        nuint count, singleCount, missingCount;
        bool found;

        using (var txn = db.Write())
        {
            var map = CreateMulti(txn, "k", "b", "a", "c");
            first = Text(txn.Get(map, "k", out count));
            found = txn.TryGet(map, "missing", out _, out missingCount);

            var single = txn.CreateMap("single");
            txn.Upsert(single, "k", "v"u8);
            txn.Get(single, "k", out singleCount);
        }

        await Assert.That(first).IsEqualTo("a");
        await Assert.That(count).IsEqualTo((nuint)3);
        await Assert.That(found).IsFalse();
        await Assert.That(missingCount).IsEqualTo((nuint)0);
        await Assert.That(singleCount).IsEqualTo((nuint)1);
    }

    [Test]
    public void Get_WithCount_ThrowsForMissingKey()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();

        using var txn = db.Read();
        Assert.Throws<NotFoundException>(() => txn.Get(dbi, "missing", out _));
    }

    [Test]
    public async Task Append_PreservesMultivalueOrder()
    {
        using var db = new TestDatabase();
        string values;
        bool outOfOrderRejected;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("multi", KeyMode.Usual, ValueMode.Multi);
            txn.Append(map, "a", "1"u8);
            txn.Append(map, "a", "2"u8);
            txn.Append(map, "b", "1"u8);
            outOfOrderRejected = Throws(() => txn.Append(map, "b", "0"u8));
            values = ReadText(txn, map, "a") + ";" + ReadText(txn, map, "b");
        }

        await Assert.That(outOfOrderRejected).IsTrue();
        await Assert.That(values).IsEqualTo("1,2;1");
    }

    [Test]
    public async Task Append_WithoutMultivalueOrder_AddsValueOfLastKey()
    {
        using var db = new TestDatabase();
        string values;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("multi", KeyMode.Usual, ValueMode.Multi);
            txn.Append(map, "a", "2"u8);
            txn.Append(map, "a", "1"u8, multivalueOrderPreserved: false);
            values = ReadText(txn, map, "a");
        }

        await Assert.That(values).IsEqualTo("1,2");
    }

    [Test]
    public async Task Append_SingleValueMap()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable();
        string value;

        using (var txn = db.Write())
        {
            txn.Append(dbi, "a", "1"u8);
            txn.Append(dbi, "b", "2"u8);
            value = Text(txn.Get(dbi, "b"));
        }

        await Assert.That(value).IsEqualTo("2");
    }

    [Test]
    public async Task Replace_ReplacesOneMultivalue()
    {
        using var db = new TestDatabase();
        string values;
        bool missingRejected;

        using (var txn = db.Write())
        {
            var map = CreateMulti(txn, "k", "a", "b", "c");
            txn.Replace(map, "k", "b"u8, "z"u8);
            missingRejected = Throws(() => txn.Replace(map, "k", "missing"u8, "y"u8));
            values = ReadText(txn, map, "k");
        }

        await Assert.That(values).IsEqualTo("a,c,z");
        await Assert.That(missingRejected).IsTrue();
    }

    [Test]
    public async Task UpperBoundMultivalue_MovesToGreaterValue()
    {
        using var db = new TestDatabase();
        string found;
        bool foundPastLast;

        using (var txn = db.Write())
        {
            var map = CreateMulti(txn, "k", "a", "b", "c");
            using var cursor = txn.OpenCursor(map);
            cursor.UpperBoundMultivalue("k"u8, "b"u8, out _, out var value);
            found = Text(value);
            foundPastLast = cursor.UpperBoundMultivalue("k"u8, "c"u8, out _, out _);
        }

        await Assert.That(found).IsEqualTo("c");
        await Assert.That(foundPastLast).IsFalse();
    }

    [Test]
    public async Task MultipleSamelength_ReadsValuesInBatches()
    {
        using var db = new TestDatabase();
        var values = new List<uint>();
        string seekKey;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("multi", KeyMode.Usual, ValueMode.MultiSamelength);
            txn.PutMultipleSamelength(map, "k", Enumerable.Range(0, 2000).Select(i => (uint)i).ToArray(), PutMode.Upsert);
            txn.PutMultipleSamelength(map, "z", new uint[] { 1 }, PutMode.Upsert);

            using var cursor = txn.OpenCursor(map);

            // A batch holds the values of one page, so 2000 values take several batches.
            for (var found = cursor.SeekMultipleSamelength("k", out var key, out var batch);
                 found && Text(key) == "k";
                 found = cursor.NextMultipleSamelength(out key, out batch))
            {
                values.AddRange(MemoryMarshal.Cast<byte, uint>(batch).ToArray());
            }

            cursor.ToKeyExact("k", out _, out _);
            cursor.GetMultipleSamelength(out var current, out _);
            seekKey = Text(current);
        }

        // The values are sorted bytewise, not as numbers.
        await Assert.That(values.Count).IsEqualTo(2000);
        await Assert.That(values.Order().SequenceEqual(Enumerable.Range(0, 2000).Select(i => (uint)i))).IsTrue();
        await Assert.That(seekKey).IsEqualTo("k");
    }

    [Test]
    public async Task PositionChecks()
    {
        using var db = new TestDatabase();
        var checks = new List<string>();

        using (var txn = db.Write())
        {
            var map = CreateMulti(txn, "a", "1", "2");
            txn.Upsert(map, "b", "1"u8);

            using var cursor = txn.OpenCursor(map);
            checks.Add($"unpositioned eof={cursor.Eof}");

            cursor.ToFirst(out _, out _);
            checks.Add($"a1 first={cursor.OnFirst} last={cursor.OnLast} firstval={cursor.OnFirstMultival} lastval={cursor.OnLastMultival}");

            cursor.ToNext(out _, out _);
            checks.Add($"a2 firstval={cursor.OnFirstMultival} lastval={cursor.OnLastMultival}");

            cursor.ToNext(out _, out _);
            checks.Add($"b1 first={cursor.OnFirst} last={cursor.OnLast} firstval={cursor.OnFirstMultival} lastval={cursor.OnLastMultival}");

            cursor.ToNext(out _, out _);
            checks.Add($"end eof={cursor.Eof}");
        }

        await Assert.That(string.Join("; ", checks)).IsEqualTo(
            "unpositioned eof=True; " +
            "a1 first=True last=False firstval=True lastval=False; " +
            "a2 firstval=False lastval=True; " +
            "b1 first=False last=True firstval=True lastval=True; " +
            "end eof=True");
    }

    private static MapHandle CreateMulti(Txn txn, string key, params string[] values)
    {
        var map = txn.CreateMap("multi", KeyMode.Usual, ValueMode.Multi);

        foreach (var value in values)
        {
            txn.Upsert(map, key, Bytes(value));
        }

        return map;
    }

    private static string ReadText(Txn txn, MapHandle map, string key)
    {
        var values = new List<string>();
        using var cursor = txn.OpenCursor(map);

        for (var found = cursor.ToKeyExact(key, out _, out var value); found; found = cursor.ToCurrentNextMulti(out _, out value))
        {
            values.Add(Text(value));
        }

        return string.Join(",", values);
    }

    private static string ReadValues(Txn txn, MapHandle map, string key)
    {
        var values = new List<uint>();
        using var cursor = txn.OpenCursor(map);

        for (var found = cursor.ToKeyExact(key, out _, out var value); found; found = cursor.ToCurrentNextMulti(out _, out value))
        {
            values.Add(MemoryMarshal.Read<uint>(value));
        }

        return string.Join(",", values);
    }

    private static string ReadValues64(Txn txn, MapHandle map, uint key)
    {
        var values = new List<ulong>();
        using var cursor = txn.OpenCursor(map);

        for (var found = cursor.ToKeyExact(key, out _, out var value); found; found = cursor.ToCurrentNextMulti(out _, out value))
        {
            values.Add(MemoryMarshal.Read<ulong>(value));
        }

        return string.Join(",", values);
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
