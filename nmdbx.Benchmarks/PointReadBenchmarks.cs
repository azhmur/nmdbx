using BenchmarkDotNet.Attributes;

namespace nmdbx.Benchmarks;

/// <summary>
/// Single reads and cursor seeks in one long read transaction, over keys in random order, so each operation pays the
/// per-call costs of the binding (the GC transition, the SafeHandle reference counting, key encoding) on top of a
/// libmdbx lookup in cached pages.
/// </summary>
[MemoryDiagnoser]
public class PointReadBenchmarks
{
    private BenchmarkDatabase db = null!;
    private Txn txn = null!;
    private Cursor cursor = null!;
    private Cursor integerCursor = null!;
    private byte[][] byteKeys = null!;
    private string[] stringKeys = null!;
    private ulong[] integerKeys = null!;
    private int position;

    [GlobalSetup]
    public void Setup()
    {
        this.db = new BenchmarkDatabase();
        var order = BenchmarkDatabase.ShuffledIndexes();
        this.stringKeys = order.Select(BenchmarkDatabase.StringKey).ToArray();
        this.byteKeys = this.stringKeys.Select(BenchmarkDatabase.Utf8).ToArray();
        this.integerKeys = order.Select(BenchmarkDatabase.IntegerKey).ToArray();

        this.txn = this.db.Read();
        this.cursor = this.txn.OpenCursor(this.db.BytesMap);
        this.integerCursor = this.txn.OpenCursor(this.db.IntegerMap);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        this.integerCursor.Dispose();
        this.cursor.Dispose();
        this.txn.Dispose();
        this.db.Dispose();
    }

    [Benchmark]
    public int GetBytesKey()
    {
        this.txn.TryGet(this.db.BytesMap, this.byteKeys[this.Next()], out var value);
        return value.Length;
    }

    /// <summary>Encodes the key to UTF-8 on the stack first.</summary>
    [Benchmark]
    public int GetStringKey()
    {
        this.txn.TryGet(this.db.BytesMap, this.stringKeys[this.Next()].AsSpan(), out var value);
        return value.Length;
    }

    [Benchmark]
    public int GetIntegerKey()
    {
        this.txn.TryGet(this.db.IntegerMap, this.integerKeys[this.Next()], out var value);
        return value.Length;
    }

    [Benchmark]
    public int SeekBytesKey()
    {
        this.cursor.ToKeyGreaterOrEqual(this.byteKeys[this.Next()], out _, out var value);
        return value.Length;
    }

    /// <summary>Encodes the key into a new array on each call.</summary>
    [Benchmark]
    public int SeekStringKey()
    {
        this.cursor.ToKeyGreaterOrEqual(this.stringKeys[this.Next()].AsSpan(), out _, out var value);
        return value.Length;
    }

    /// <summary>Encodes the key into a new array on each call, which the found key may refer to.</summary>
    [Benchmark]
    public int SeekExactStringKey()
    {
        this.cursor.ToKeyExact(this.stringKeys[this.Next()].AsSpan(), out var key, out _);
        return key.Length;
    }

    [Benchmark]
    public ulong SeekIntegerKey()
    {
        this.integerCursor.ToKeyGreaterOrEqual(this.integerKeys[this.Next()], out var key, out _);
        return key;
    }

    /// <summary>A trivial native call, with a GC transition: the overhead of the binding alone.</summary>
    [Benchmark]
    public bool CursorEof() => this.cursor.Eof;

    /// <summary>A trivial native call marked with SuppressGCTransition, for comparison with <see cref="CursorEof"/>.</summary>
    [Benchmark]
    public ulong TxnId() => this.txn.Id;

    private int Next() => this.position = (this.position + 1) & (BenchmarkDatabase.Count - 1);
}
