using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace nmdbx;

/// <summary>A fixed-capacity table for keys that are already hashes.</summary>
/// <remarks>
/// The first native word of the key (or the whole key if shorter) selects a bucket directly.
/// Collisions form a chain of entries in the same buffer. Removed slots are reused.
/// Equality compares every byte, including padding, so use keys with a stable byte representation.
/// Dispose the table when done. Keep borrowed storage alive and exclusively available to the table
/// until disposal. Synchronize concurrent access if any caller writes or disposes the table.
/// </remarks>
public sealed unsafe class NativeHashTable<TKey, TValue> : IDisposable
    where TKey : unmanaged
    where TValue : unmanaged
{
    private readonly NativeBuffer? native;
    private Memory<byte> memory;
    private bool removing;
    private static nuint HeaderSize => 2 * (nuint)IntPtr.Size;
    private static int EntrySize => Unsafe.SizeOf<TKey>() + Unsafe.SizeOf<TValue>();
    private static nuint IndexSize(nuint capacity) => capacity <= uint.MaxValue ? (nuint)sizeof(uint) : sizeof(ulong);

    /// <summary>Bytes needed for the given number of entries, including bucket heads and chain links.</summary>
    public static nuint GetByteCount(nuint capacity)
        => checked(HeaderSize + capacity * ((nuint)EntrySize + 2 * IndexSize(capacity)));

    /// <summary>Allocates a native buffer for the given number of buckets. The table owns it.</summary>
    public NativeHashTable(nuint capacity)
    {
        ArgumentOutOfRangeException.ThrowIfZero(capacity);
        this.Capacity = capacity;
        this.native = new NativeBuffer(GetByteCount(capacity));
        this.Clear();
    }

    /// <summary>Initializes an empty table in borrowed memory without pinning it between operations.</summary>
    public NativeHashTable(Memory<byte> storage)
    {
        this.Capacity = GetCapacity((nuint)storage.Length);
        this.memory = storage;
        this.Clear();
    }

    /// <summary>Initializes an empty table in a writable native buffer, which can exceed 2 GB.</summary>
    /// <param name="ownsBuffer">Transfer ownership only for allocations that can be freed by
    /// <see cref="NativeMemory.Free"/>. By default the caller retains ownership.</param>
    public NativeHashTable(void* storage, nuint byteLength, bool ownsBuffer = false)
    {
        ArgumentNullException.ThrowIfNull(storage);
        this.Capacity = GetCapacity(byteLength);
        this.native = new NativeBuffer(storage, ownsBuffer);
        this.Clear();
    }

    private static nuint GetCapacity(nuint byteLength)
    {
        if (byteLength < GetByteCount(1))
        {
            throw new ArgumentOutOfRangeException(nameof(byteLength), "The buffer must fit at least one entry.");
        }

        var bytes = byteLength - HeaderSize;
        var capacity = bytes / (nuint)(EntrySize + 2 * sizeof(uint));
        if (capacity <= uint.MaxValue)
        {
            return capacity;
        }

        // Between the two layouts, the maximum 32-bit table may still fit more entries.
        return nuint.Max(uint.MaxValue, bytes / (nuint)(EntrySize + 2 * sizeof(ulong)));
    }

    /// <summary>Releases owned native memory and drops the reference to any borrowed memory.</summary>
    public void Dispose()
    {
        this.ThrowIfRemoving();
        this.native?.Dispose();
        this.memory = default;
    }

    public nuint Capacity { get; }

    public nuint Count
    {
        get
        {
            using var buffer = new Buffer(this);
            return buffer.Count;
        }
    }

    /// <summary>Removes all entries without erasing the key and value bytes.</summary>
    public void Clear()
    {
        this.ThrowIfRemoving();
        using var buffer = new Buffer(this);
        buffer.Clear();
    }

    public bool TryGetValue(in TKey key, out TValue value)
    {
        using var buffer = new Buffer(this);
        var bytes = IntegerKey.AsBytes(in key);
        var index = buffer.Find(this.Bucket(bytes), bytes, out _);
        if (index != 0)
        {
            value = buffer.Value(index);
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Returns false if the key already exists or the table is full.</summary>
    public bool TryAdd(in TKey key, in TValue value)
        => this.Put(in key, in value, overwrite: false);

    /// <summary>Adds or replaces a value. Returns false only for a new key in a full table.</summary>
    public bool TryUpsert(in TKey key, in TValue value)
        => this.Put(in key, in value, overwrite: true);

    private bool Put(in TKey key, in TValue value, bool overwrite)
    {
        this.ThrowIfRemoving();
        using var buffer = new Buffer(this);
        var bytes = IntegerKey.AsBytes(in key);
        var index = buffer.Find(this.Bucket(bytes), bytes, out var link);
        if (index == 0)
        {
            if (buffer.Count == this.Capacity)
            {
                return false;
            }

            index = buffer.Insert(link);
            bytes.CopyTo(buffer.Entry(index));
        }
        else if (!overwrite)
        {
            return false;
        }

        MemoryMarshal.Write(buffer.Entry(index)[Unsafe.SizeOf<TKey>()..], in value);
        return true;
    }

    /// <summary>Removes the key if present, keeping colliding keys reachable.</summary>
    public bool Remove(in TKey key)
    {
        this.ThrowIfRemoving();
        using var buffer = new Buffer(this);
        var bytes = IntegerKey.AsBytes(in key);
        var index = buffer.Find(this.Bucket(bytes), bytes, out var link);
        if (index == 0)
        {
            return false;
        }

        buffer.Remove(link, index);
        return true;
    }

    /// <summary>Removes entries whose values match the predicate and returns the number of slots reclaimed.</summary>
    /// <remarks>
    /// Scans the table once. The predicate may read the table but must not change or dispose it.
    /// If the predicate throws, entries already removed stay removed.
    /// </remarks>
    public nuint RemoveWhere(Predicate<TValue> match) => this.RemoveWhere(match, 0, this.Capacity);

    /// <summary>Scans a range of buckets so a large table can be pruned in batches.</summary>
    /// <remarks>Visits every entry in each selected bucket, including collisions.</remarks>
    public nuint RemoveWhere(Predicate<TValue> match, nuint startBucket, nuint bucketCount)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(startBucket, this.Capacity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bucketCount, this.Capacity - startBucket);
        this.ThrowIfRemoving();
        using var buffer = new Buffer(this);
        this.removing = true;
        try
        {
            return buffer.RemoveWhere(match, startBucket, bucketCount);
        }
        finally
        {
            this.removing = false;
        }
    }

    private void ThrowIfRemoving()
    {
        if (this.removing)
        {
            throw new InvalidOperationException("Cannot modify or dispose the table from a removal predicate.");
        }
    }

    private nuint Bucket(ReadOnlySpan<byte> key)
    {
        if (key.Length >= IntPtr.Size)
        {
            return MemoryMarshal.Read<nuint>(key) % this.Capacity;
        }

        nuint hash = 0;
        key.CopyTo(MemoryMarshal.AsBytes(new Span<nuint>(ref hash)));
        return hash % this.Capacity;
    }

    private sealed class NativeBuffer : SafeHandle
    {
        private readonly long allocatedBytes;

        public NativeBuffer(nuint size) : base(0, true)
        {
            long bytes = checked((long)size);
            this.SetHandle((nint)NativeMemory.Alloc(size));
            GC.AddMemoryPressure(bytes);
            this.allocatedBytes = bytes;
        }

        public NativeBuffer(void* storage, bool ownsBuffer) : base(0, ownsBuffer)
        {
            this.SetHandle((nint)storage);
        }

        public override bool IsInvalid => this.handle == 0;

        protected override bool ReleaseHandle()
        {
            NativeMemory.Free((void*)this.handle);
            if (this.allocatedBytes != 0)
            {
                GC.RemoveMemoryPressure(this.allocatedBytes);
            }

            return true;
        }
    }

    // Scope the byref and the SafeHandle reference to one operation.
    private readonly ref struct Buffer
    {
        private readonly ref byte storage;
        private readonly NativeBuffer? native;
        private readonly nuint capacity;
        private readonly nuint indexSize;
        private readonly nuint entriesOffset;

        public Buffer(NativeHashTable<TKey, TValue> table)
        {
            this.capacity = table.Capacity;
            this.indexSize = IndexSize(this.capacity);
            this.entriesOffset = HeaderSize + this.capacity * this.indexSize;
            this.native = table.native;
            if (this.native != null)
            {
                bool acquired = false;
                this.native.DangerousAddRef(ref acquired);
                this.storage = ref Unsafe.AsRef<byte>((void*)this.native.DangerousGetHandle());
            }
            else
            {
                var memory = table.memory;
                ObjectDisposedException.ThrowIf(memory.IsEmpty, table);
                this.storage = ref MemoryMarshal.GetReference(memory.Span);
            }
        }

        public void Dispose() => this.native?.DangerousRelease();

        // [count, free list head] [bucket heads] [next, key, value] ...
        // All links are one-based slot numbers. Zero terminates either kind of chain.
        public nuint Count
        {
            get => Unsafe.ReadUnaligned<nuint>(ref this.storage);
            private set => Unsafe.WriteUnaligned(ref this.storage, value);
        }

        private nuint FreeHead
        {
            get => Unsafe.ReadUnaligned<nuint>(ref Unsafe.Add(ref this.storage, IntPtr.Size));
            set => Unsafe.WriteUnaligned(ref Unsafe.Add(ref this.storage, IntPtr.Size), value);
        }

        public void Clear()
        {
            fixed (byte* start = &this.storage)
            {
                NativeMemory.Clear(start, this.entriesOffset);
            }
        }

        // Return the byte offset of the link to the matching slot, or the terminal
        // link on a miss. Insert and remove can then splice it without a second walk.
        public nuint Find(nuint bucket, ReadOnlySpan<byte> key, out nuint link)
        {
            link = HeaderSize + bucket * this.indexSize;
            var index = this.ReadIndex(link);
            for (nuint visited = 0; index != 0; visited++)
            {
                if (visited == this.capacity)
                {
                    throw new InvalidOperationException("Cycle in hash table chain.");
                }

                if (key.SequenceEqual(this.Entry(index)[..Unsafe.SizeOf<TKey>()]))
                {
                    break;
                }

                link = this.SlotOffset(index);
                index = this.ReadIndex(link);
            }

            return index;
        }

        public nuint Insert(nuint link)
        {
            var index = this.FreeHead;
            if (index == 0)
            {
                // No holes remain, so the first Count slots have all been allocated.
                index = this.Count + 1;
            }
            else
            {
                this.FreeHead = this.ReadIndex(this.SlotOffset(index));
            }

            this.WriteIndex(this.SlotOffset(index), 0);
            this.WriteIndex(link, index);
            this.Count++;
            return index;
        }

        public void Remove(nuint link, nuint index)
        {
            var slot = this.SlotOffset(index);
            this.WriteIndex(link, this.ReadIndex(slot));
            this.WriteIndex(slot, this.FreeHead);
            this.FreeHead = index;
            this.Count--;
        }

        public nuint RemoveWhere(Predicate<TValue> match, nuint startBucket, nuint bucketCount)
        {
            var initial = this.Count;
            nuint visited = 0;
            for (var bucket = startBucket; bucket < startBucket + bucketCount && visited < initial; bucket++)
            {
                var link = HeaderSize + bucket * this.indexSize;
                var index = this.ReadIndex(link);
                while (index != 0)
                {
                    if (++visited > initial)
                    {
                        throw new InvalidOperationException("Cycle in hash table chain.");
                    }

                    if (match(this.Value(index)))
                    {
                        // Removal redirects this same link to the next entry.
                        this.Remove(link, index);
                    }
                    else
                    {
                        link = this.SlotOffset(index);
                    }

                    index = this.ReadIndex(link);
                }
            }

            return initial - this.Count;
        }

        private nuint ReadIndex(nuint offset)
        {
            ref var start = ref Unsafe.AddByteOffset(ref this.storage, offset);
            return this.indexSize == sizeof(uint)
                ? Unsafe.ReadUnaligned<uint>(ref start)
                : Unsafe.ReadUnaligned<nuint>(ref start);
        }

        private void WriteIndex(nuint offset, nuint index)
        {
            ref var start = ref Unsafe.AddByteOffset(ref this.storage, offset);
            if (this.indexSize == sizeof(uint))
            {
                Unsafe.WriteUnaligned(ref start, (uint)index);
            }
            else
            {
                Unsafe.WriteUnaligned(ref start, index);
            }
        }

        private nuint SlotOffset(nuint index)
        {
            // Indexes come from potentially caller-supplied storage. Validate before dereferencing.
            if (index == 0 || index > this.capacity)
            {
                throw new InvalidOperationException("Invalid hash table slot.");
            }

            return this.entriesOffset + (index - 1) * ((nuint)EntrySize + this.indexSize);
        }

        public Span<byte> Entry(nuint index)
        {
            var offset = this.SlotOffset(index) + this.indexSize;
            return MemoryMarshal.CreateSpan(ref Unsafe.AddByteOffset(ref this.storage, offset), EntrySize);
        }

        public TValue Value(nuint index) => MemoryMarshal.Read<TValue>(this.Entry(index)[Unsafe.SizeOf<TKey>()..]);
    }
}
