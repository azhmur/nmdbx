using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;

namespace nmdbx.Benchmarks;

/// <summary>Keep the working set constant and vary the capacity of the native table.</summary>
[MemoryDiagnoser]
public class NativeHashTableBenchmarks
{
    private readonly record struct Hash(ulong A, ulong B, ulong C, ulong D);

    private const int Count = 1_000_000;
    private readonly Hash[] hits = new Hash[Count];
    private readonly Hash[] misses = new Hash[Count];
    private NativeHashTable<Hash, ulong> table = null!;
    private int position;

    [Params(75, 95, 99, 100)]
    public int LoadPercent { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(42);
        random.NextBytes(MemoryMarshal.AsBytes(this.hits.AsSpan()));
        random.NextBytes(MemoryMarshal.AsBytes(this.misses.AsSpan()));
        var capacity = (Count * 100 + this.LoadPercent - 1) / this.LoadPercent;
        this.table = new NativeHashTable<Hash, ulong>((nuint)capacity);
        for (int i = 0; i < Count; i++)
        {
            if (!this.table.TryAdd(this.hits[i], (ulong)i))
            {
                throw new InvalidOperationException("Failed to populate the table.");
            }
        }

        random.Shuffle(this.hits);
    }

    [GlobalCleanup]
    public void Cleanup() => this.table.Dispose();

    [Benchmark]
    public bool Hit() => this.table.TryGetValue(this.hits[this.Next()], out _);

    [Benchmark]
    public bool Miss() => this.table.TryGetValue(this.misses[this.Next()], out _);

    [Benchmark]
    public bool RemoveAndReinsert()
    {
        ref readonly var key = ref this.hits[this.Next()];
        return this.table.Remove(in key) && this.table.TryAdd(in key, 1);
    }

    private int Next() => this.position = this.position + 1 == Count ? 0 : this.position + 1;
}
