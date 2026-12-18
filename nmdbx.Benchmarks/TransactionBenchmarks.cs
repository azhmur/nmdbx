using BenchmarkDotNet.Attributes;
using nmdbx.Orm;

namespace nmdbx.Benchmarks;

/// <summary>
/// Short read transactions which read one record, the pattern of a request handler. Compares the raw API with the
/// ORM, whose table opens its maps again in each new transaction.
/// </summary>
[MemoryDiagnoser]
public class TransactionBenchmarks
{
    private BenchmarkDatabase db = null!;
    private int[] order = null!;
    private byte[][] byteKeys = null!;
    private string[] emails = null!;
    private int position;

    [GlobalSetup]
    public void Setup()
    {
        this.db = new BenchmarkDatabase();
        this.order = BenchmarkDatabase.ShuffledIndexes();
        this.byteKeys = this.order.Select(i => BenchmarkDatabase.Utf8(BenchmarkDatabase.StringKey(i))).ToArray();
        this.emails = this.order.Select(i => BenchmarkDatabase.NewPerson(i).Email!).ToArray();
    }

    [GlobalCleanup]
    public void Cleanup() => this.db.Dispose();

    [Benchmark]
    public void BeginEnd()
    {
        using var txn = this.db.Read();
    }

    [Benchmark]
    public int GetOne()
    {
        using var txn = this.db.Read();
        txn.TryGet(this.db.BytesMap, this.byteKeys[this.Next()], out var value);
        return value.Length;
    }

    /// <summary>Only takes the table, which opens its map and checks its flags.</summary>
    [Benchmark]
    public bool OrmTable()
    {
        using var txn = this.db.Read();
        return txn.Table<Item>().Exists;
    }

    [Benchmark]
    public int OrmTryGet()
    {
        using var txn = this.db.Read();
        txn.Table<Item>().TryGet((long)this.order[this.Next()], out var item);
        return item!.Value;
    }

    /// <summary>Opens the entity map and the index map, then reads the index and the entity.</summary>
    [Benchmark]
    public int OrmUniqueIndexTryGet()
    {
        using var txn = this.db.Read();
        txn.Table<Person>().ByEmail.TryGet(this.emails[this.Next()], out var person);
        return person!.Id;
    }

    private int Next() => this.position = (this.position + 1) & (BenchmarkDatabase.Count - 1);
}
