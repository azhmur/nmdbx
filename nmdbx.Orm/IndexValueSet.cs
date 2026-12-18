using System.Buffers;

namespace nmdbx.Orm;

/// <summary>
/// Encoded index values in buffers rented from <see cref="ArrayPool{T}"/>, which <see cref="SortDistinct"/> orders
/// byte by byte without duplicates, so <see cref="Contains"/> can search them. Dispose it to return the buffers.
/// </summary>
/// <remarks>A mutable struct: use it through a variable or a reference, never through a copy.</remarks>
internal struct IndexValueSet : IDisposable
{
    private byte[]? data;
    private Entry[]? entries;
    private int length;

    public int Count { get; private set; }

    public readonly ReadOnlySpan<byte> this[int index]
    {
        get
        {
            var entry = this.entries![index];
            return this.data.AsSpan(entry.Start, entry.Length);
        }
    }

    public void Add(ReadOnlySpan<byte> value)
    {
        if (this.data is null || this.length + value.Length > this.data.Length)
        {
            this.data = Grow(this.data, this.length, this.length + value.Length, minimum: 256);
        }

        if (this.entries is null || this.Count == this.entries.Length)
        {
            this.entries = Grow(this.entries, this.Count, this.Count + 1, minimum: 16);
        }

        value.CopyTo(this.data.AsSpan(this.length));
        this.entries[this.Count++] = new Entry(this.length, value.Length);
        this.length += value.Length;
    }

    /// <summary>Orders the values byte by byte, and removes the duplicates.</summary>
    public void SortDistinct()
    {
        if (this.Count < 2)
        {
            return;
        }

        var entries = this.entries.AsSpan(0, this.Count);
        Sort(entries, this.data!);

        var kept = 1;
        for (var i = 1; i < entries.Length; i++)
        {
            if (!this.Slice(entries[i]).SequenceEqual(this.Slice(entries[kept - 1])))
            {
                entries[kept++] = entries[i];
            }
        }

        this.Count = kept;
    }

    /// <summary>Whether the set has the value. Call <see cref="SortDistinct"/> first.</summary>
    public readonly bool Contains(ReadOnlySpan<byte> value)
    {
        var (low, high) = (0, this.Count - 1);
        while (low <= high)
        {
            var middle = low + ((high - low) >> 1);
            var comparison = this[middle].SequenceCompareTo(value);
            if (comparison == 0)
            {
                return true;
            }

            (low, high) = comparison < 0 ? (middle + 1, high) : (low, middle - 1);
        }

        return false;
    }

    /// <summary>Removes the values, keeping the buffers.</summary>
    public void Clear() => (this.Count, this.length) = (0, 0);

    public void Dispose()
    {
        if (this.data is not null)
        {
            ArrayPool<byte>.Shared.Return(this.data);
        }

        if (this.entries is not null)
        {
            ArrayPool<Entry>.Shared.Return(this.entries);
        }

        this = default;
    }

    private readonly ReadOnlySpan<byte> Slice(Entry entry) => this.data.AsSpan(entry.Start, entry.Length);

    private static T[] Grow<T>(T[]? array, int used, int needed, int minimum)
    {
        var grown = ArrayPool<T>.Shared.Rent(Math.Max(minimum, Math.Max(needed, (array?.Length ?? 0) * 2)));
        if (array is not null)
        {
            array.AsSpan(0, used).CopyTo(grown);
            ArrayPool<T>.Shared.Return(array);
        }

        return grown;
    }

    // Span.Sort with a comparer boxes it into a delegate, so the entries are sorted here: by insertion for the few
    // elements of most collections, and by heapsort for more, both in place.
    private static void Sort(Span<Entry> entries, byte[] data)
    {
        if (entries.Length <= 16)
        {
            for (var i = 1; i < entries.Length; i++)
            {
                var entry = entries[i];
                var j = i - 1;
                for (; j >= 0 && Compare(data, entries[j], entry) > 0; j--)
                {
                    entries[j + 1] = entries[j];
                }

                entries[j + 1] = entry;
            }

            return;
        }

        for (var i = (entries.Length / 2) - 1; i >= 0; i--)
        {
            SiftDown(entries, data, i, entries.Length);
        }

        for (var end = entries.Length - 1; end > 0; end--)
        {
            (entries[0], entries[end]) = (entries[end], entries[0]);
            SiftDown(entries, data, 0, end);
        }
    }

    private static void SiftDown(Span<Entry> entries, byte[] data, int root, int count)
    {
        while (true)
        {
            var largest = root;
            var (left, right) = ((2 * root) + 1, (2 * root) + 2);
            if (left < count && Compare(data, entries[left], entries[largest]) > 0)
            {
                largest = left;
            }

            if (right < count && Compare(data, entries[right], entries[largest]) > 0)
            {
                largest = right;
            }

            if (largest == root)
            {
                return;
            }

            (entries[root], entries[largest]) = (entries[largest], entries[root]);
            root = largest;
        }
    }

    private static int Compare(byte[] data, Entry x, Entry y)
        => data.AsSpan(x.Start, x.Length).SequenceCompareTo(data.AsSpan(y.Start, y.Length));

    private readonly record struct Entry(int Start, int Length);
}
