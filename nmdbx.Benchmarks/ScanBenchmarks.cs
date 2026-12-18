using BenchmarkDotNet.Attributes;
using nmdbx.Orm;

namespace nmdbx.Benchmarks;

/// <summary>Full scans of a map, reported per record.</summary>
[MemoryDiagnoser]
public class ScanBenchmarks
{
    private const int Records = BenchmarkDatabase.Count;

    private BenchmarkDatabase db = null!;
    private Txn txn = null!;
    private Cursor cursor = null!;

    [GlobalSetup]
    public void Setup()
    {
        this.db = new BenchmarkDatabase();
        this.txn = this.db.Read();
        this.cursor = this.txn.OpenCursor(this.db.BytesMap);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        this.cursor.Dispose();
        this.txn.Dispose();
        this.db.Dispose();
    }

    /// <summary>One native call per record.</summary>
    [Benchmark(OperationsPerInvoke = Records)]
    public long CursorNext()
    {
        long total = 0;
        for (var found = this.cursor.ToFirst(out var key, out var value); found;
            found = this.cursor.ToNext(out key, out value))
        {
            total += key.Length + value.Length;
        }

        return total;
    }

    /// <summary>One native call per batch of up to 128 records.</summary>
    [Benchmark(OperationsPerInvoke = Records)]
    public long CursorGetBatch()
    {
        Span<MDBX_val> items = stackalloc MDBX_val[256];
        long total = 0;
        var operation = MoveOperation.First;
        while (true)
        {
            var pairs = this.cursor.GetBatch(items, operation, out var isLast);
            for (var i = 0; i < 2 * pairs; i++)
            {
                total += (long)items[i].iov_len;
            }

            if (isLast || pairs == 0)
            {
                return total;
            }

            operation = MoveOperation.Next;
        }
    }

    /// <summary>Deserializes a new entity per record.</summary>
    [Benchmark(OperationsPerInvoke = Records)]
    public long OrmAll()
    {
        long total = 0;
        foreach (var item in this.txn.Table<Item>().All())
        {
            total += item.Value;
        }

        return total;
    }

    /// <summary>Deserializes every record into the same entity.</summary>
    [Benchmark(OperationsPerInvoke = Records)]
    public long OrmAllReusing()
    {
        long total = 0;
        foreach (var item in this.txn.Table<Item>().All().Reusing())
        {
            total += item.Value;
        }

        return total;
    }

    /// <summary>Walks an index and reads each entity by its key: a lookup in the entity map per record.</summary>
    [Benchmark(OperationsPerInvoke = Records)]
    public long OrmIndexRange()
    {
        long total = 0;
        foreach (var person in this.txn.Table<Person>().ByAge.Range(0, 100))
        {
            total += person.Id;
        }

        return total;
    }
}
