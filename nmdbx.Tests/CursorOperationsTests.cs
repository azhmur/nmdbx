using static libmdbx.Tests.TestDatabase;

namespace libmdbx.Tests;

/// <summary>Clone and assign, bind and unbind, predicate scans, position comparison, distance, scrolling, distribution.</summary>
public class CursorOperationsTests
{
    [Test]
    public async Task Clone_KeepsPositionIndependently()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b", "c");
        string cloneKey, originalKey;

        using (var txn = db.Read())
        using (var cursor = txn.OpenCursor(dbi))
        {
            cursor.ToKeyExact("b", out _, out _);

            using var clone = cursor.Clone();
            clone.Current(out var key, out _);
            cloneKey = Text(key);

            clone.ToNext(out _, out _);
            cursor.Current(out key, out _);
            originalKey = Text(key);
        }

        await Assert.That(cloneKey).IsEqualTo("b");
        await Assert.That(originalKey).IsEqualTo("b");
    }

    [Test]
    public async Task Assign_CopiesPosition()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b", "c");
        string key;

        using (var txn = db.Read())
        using (var source = txn.OpenCursor(dbi))
        using (var target = new Cursor())
        {
            source.ToLast(out _, out _);
            target.Assign(source).Current(out var current, out _);
            key = Text(current);
        }

        await Assert.That(key).IsEqualTo("c");
    }

    [Test]
    public async Task Bind_Unbind_Rebind()
    {
        using var db = new TestDatabase();
        var first = db.CreateTable("a");
        MapHandle second;

        using (var txn = db.Write())
        {
            second = txn.CreateMap("second");
            txn.Upsert(second, "z", "vz"u8);
            txn.Commit();
        }

        string firstKey, secondKey;
        bool usableUnbound;
        MapHandle boundMap;

        using var cursor = new Cursor();

        using (var txn = db.Read())
        {
            cursor.Bind(txn, first);
            cursor.ToFirst(out var key, out _);
            firstKey = Text(key);

            cursor.Unbind();
            usableUnbound = !Throws(() => cursor.ToFirst(out _, out _));

            cursor.Bind(txn, second);
            boundMap = cursor.Map;
            cursor.ToFirst(out key, out _);
            secondKey = Text(key);
            cursor.Unbind();
        }

        await Assert.That(firstKey).IsEqualTo("a");
        await Assert.That(usableUnbound).IsFalse();
        await Assert.That(secondKey).IsEqualTo("z");
        await Assert.That(boundMap).IsEqualTo(second);
    }

    [Test]
    public async Task ScanUntil_StopsAtMatch()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b", "c", "d");
        bool found, notFound, foundBackward, foundFrom;
        string at, atBackward, atFrom;
        var visited = 0;

        using (var txn = db.Read())
        using (var cursor = txn.OpenCursor(dbi))
        {
            found = cursor.ScanUntil((key, _) =>
            {
                visited++;
                return key.SequenceEqual("c"u8);
            });
            cursor.Current(out var current, out _);
            at = Text(current);

            notFound = cursor.FullScan((_, value) => value.SequenceEqual("missing"u8));

            foundBackward = cursor.FullScan((key, _) => key[0] < (byte)'c', backward: true);
            cursor.Current(out current, out _);
            atBackward = Text(current);

            foundFrom = cursor.ScanUntilFrom((key, _) => true, "bb"u8);
            cursor.Current(out current, out _);
            atFrom = Text(current);
        }

        await Assert.That(found).IsTrue();
        await Assert.That(visited).IsEqualTo(3);
        await Assert.That(at).IsEqualTo("c");
        await Assert.That(notFound).IsFalse();
        await Assert.That(foundBackward).IsTrue();
        await Assert.That(atBackward).IsEqualTo("b");
        await Assert.That(foundFrom).IsTrue();
        await Assert.That(atFrom).IsEqualTo("c");
    }

    [Test]
    public async Task ScanUntilFrom_Pair()
    {
        using var db = new TestDatabase();
        bool found;
        string value;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("multi", KeyMode.Usual, ValueMode.Multi);

            foreach (var v in new[] { "1", "2", "3", "4" })
            {
                txn.Upsert(map, "k", Bytes(v));
            }

            using var cursor = txn.OpenCursor(map);
            found = cursor.ScanUntilFrom((_, v) => v[0] % 2 == 0, "k"u8, "3"u8);
            cursor.Current(out _, out var current);
            value = Text(current);
        }

        await Assert.That(found).IsTrue();
        await Assert.That(value).IsEqualTo("4");
    }

    [Test]
    public void ScanUntil_RethrowsPredicateException()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b");

        using var txn = db.Read();
        using var cursor = txn.OpenCursor(dbi);
        Assert.Throws<FormatException>(() => cursor.FullScan((_, _) => throw new FormatException("from predicate")));
    }

    [Test]
    public async Task ComparePosition_OrdersCursors()
    {
        using var db = new TestDatabase();
        var dbi = db.CreateTable("a", "b", "c");
        var results = new List<bool>();

        using (var txn = db.Read())
        using (var a = txn.OpenCursor(dbi))
        using (var c = txn.OpenCursor(dbi))
        {
            a.ToFirst(out _, out _);
            c.ToLast(out _, out _);
            using var alsoA = a.Clone();

            results.Add(a.IsBefore(c));
            results.Add(c.IsAfter(a));
            results.Add(a.IsSamePosition(alsoA));
            results.Add(a.IsSameOrBefore(alsoA));
            results.Add(c.IsSameOrAfter(a));
            results.Add(a.ComparePosition(c) < 0);
        }

        await Assert.That(results.All(r => r)).IsTrue();
    }

    [Test]
    public async Task Distance_And_Scroll()
    {
        using var db = new TestDatabase();
        long between, fromFirst, toEnd;
        bool scrolled, scrolledPastEnd;
        uint keyAfterScroll;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("numbers", KeyMode.Ordinal);

            for (var i = 0u; i < 1000; i++)
            {
                txn.Upsert(map, i, new byte[100]);
            }

            using var from = txn.OpenCursor(map);
            using var to = txn.OpenCursor(map);
            from.ToKeyExact(100u, out _, out _);
            to.ToKeyExact(400u, out _, out _);

            between = from.DistanceTo(to);
            fromFirst = from.DistanceFromFirst();
            toEnd = to.DistanceToEnd();

            scrolled = from.Scroll(250);
            from.Current(out var key, out _);
            keyAfterScroll = BitConverter.ToUInt32(key);
            scrolledPastEnd = to.Scroll(10_000);
        }

        await Assert.That(between).IsEqualTo(300);
        await Assert.That(fromFirst).IsEqualTo(100);
        await Assert.That(toEnd).IsEqualTo(599); // Positions up to the last item.
        await Assert.That(scrolled).IsTrue();
        await Assert.That(keyAfterScroll).IsEqualTo(350u);
        await Assert.That(scrolledPastEnd).IsFalse();
    }

    [Test]
    public async Task Distribute_PlacesCursorsEvenly()
    {
        using var db = new TestDatabase();
        var ends = new List<uint>();
        bool enough, tooMany;

        using (var txn = db.Write())
        {
            var map = txn.CreateMap("numbers", KeyMode.Ordinal);

            for (var i = 0u; i < 1000; i++)
            {
                txn.Upsert(map, i, new byte[100]);
            }

            using var first = txn.OpenCursor(map);
            first.ToFirst(out _, out _);
            var cursors = Enumerable.Range(0, 4).Select(_ => txn.OpenCursor(map)).ToList();

            enough = Cursor.Distribute(first, null, cursors);

            foreach (var cursor in cursors)
            {
                cursor.Current(out var key, out _);
                ends.Add(BitConverter.ToUInt32(key));
            }

            using var last = txn.OpenCursor(map);
            last.ToKeyExact(2u, out _, out _);
            tooMany = Cursor.Distribute(first, last, cursors);

            cursors.ForEach(c => c.Dispose());
        }

        // Each cursor marks the end of one of the equal parts of the range.
        await Assert.That(enough).IsTrue();
        await Assert.That(string.Join(",", ends)).IsEqualTo("250,500,750,999");
        await Assert.That(tooMany).IsFalse();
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
