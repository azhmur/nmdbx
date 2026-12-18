using BenchmarkDotNet.Attributes;
using nmdbx.Orm;

namespace nmdbx.Benchmarks;

/// <summary>
/// Writes of existing records in a write transaction which is aborted, so the numbers have no commit or disk sync in
/// them. Reported per record, with the transaction amortized over <see cref="Batch"/> writes.
/// </summary>
[MemoryDiagnoser]
public class WriteBenchmarks
{
    private const int Batch = 1000;

    private BenchmarkDatabase db = null!;
    private byte[][] byteKeys = null!;
    private byte[] value = null!;
    private Item[] items = null!;
    private Person[] unchangedPeople = null!;
    private Person[] movedPeople = null!;
    private int offset;

    [GlobalSetup]
    public void Setup()
    {
        this.db = new BenchmarkDatabase();
        var order = BenchmarkDatabase.ShuffledIndexes();
        this.byteKeys = order.Select(i => BenchmarkDatabase.Utf8(BenchmarkDatabase.StringKey(i))).ToArray();
        this.value = new byte[BenchmarkDatabase.ValueSize];
        this.items = order.Select(i => BenchmarkDatabase.NewItem(i)).Select(item => { item.Value++; return item; }).ToArray();
        this.unchangedPeople = order.Select(BenchmarkDatabase.NewPerson).ToArray();

        // A new city and age, with the same email: two of the three indexes change.
        this.movedPeople = order.Select(BenchmarkDatabase.NewPerson).Select(person =>
        {
            person.City = "elsewhere";
            person.Age++;
            return person;
        }).ToArray();
    }

    [GlobalCleanup]
    public void Cleanup() => this.db.Dispose();

    [Benchmark(OperationsPerInvoke = Batch)]
    public void Put()
    {
        using var txn = this.db.Write();
        var start = this.NextBatch();
        for (var i = start; i < start + Batch; i++)
        {
            txn.Put(this.db.BytesMap, this.byteKeys[i], this.value);
        }
    }

    /// <summary>Serializes and writes an entity without indexes.</summary>
    [Benchmark(OperationsPerInvoke = Batch)]
    public void OrmUpsert()
    {
        using var txn = this.db.Write();
        var table = txn.Table<Item>();
        var start = this.NextBatch();
        for (var i = start; i < start + Batch; i++)
        {
            table.Upsert(this.items[i]);
        }
    }

    /// <summary>Reads and deserializes the old entity, then updates two of its three indexes.</summary>
    [Benchmark(OperationsPerInvoke = Batch)]
    public void OrmUpsertIndexed()
    {
        using var txn = this.db.Write();
        var table = txn.Table<Person>();
        var start = this.NextBatch();
        for (var i = start; i < start + Batch; i++)
        {
            table.Upsert(this.movedPeople[i]);
        }
    }

    /// <summary>The same bytes as stored, which the ORM detects and skips.</summary>
    [Benchmark(OperationsPerInvoke = Batch)]
    public void OrmUpsertIndexedUnchanged()
    {
        using var txn = this.db.Write();
        var table = txn.Table<Person>();
        var start = this.NextBatch();
        for (var i = start; i < start + Batch; i++)
        {
            table.Upsert(this.unchangedPeople[i]);
        }
    }

    // Each invocation writes the next records, so it doesn't measure the same few pages over and over.
    private int NextBatch()
    {
        var start = this.offset;
        this.offset = (this.offset + Batch) % (BenchmarkDatabase.Count - Batch);
        return start;
    }
}
