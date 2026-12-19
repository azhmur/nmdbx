using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using LZ4.Managed;

namespace nmdbx.Orm;

/// <summary>
/// The LZ4 compression of the values of the entity types with <see cref="NmdbxEntityAttribute.Compressed"/>: the format
/// of a compressed value, and the dictionaries, which a map of their own keeps.
/// </summary>
/// <remarks>
/// <para>
/// A compressed value is the byte 0xC1, which MessagePack never uses, so no serialized value starts with it; the length
/// of the serialized value, as a varint; the ID of the dictionary, 4 bytes big-endian, 0 for none; then the LZ4 block.
/// So a map can hold compressed and serialized values, e.g. ones written before the entity type was compressed.
/// </para>
/// <para>
/// The ID of a dictionary is made from its content, so a dictionary has the same ID in every database, and the
/// dictionaries the process loaded are cached by their IDs alone.
/// </para>
/// </remarks>
internal static class EntityCompression
{
    /// <summary>The map of the dictionaries: the map name of the entity, a 0 byte and the ID, to the creation time and the content.</summary>
    public const string DictionariesMapName = "nmdbx.dictionaries";

    /// <summary>The samples a dictionary of an entity type is built from, every <see cref="SampleInterval"/>th value it writes.</summary>
    public const int SampleCount = 256;

    public const int SampleInterval = 8;

    private const byte Marker = 0xC1;
    private const int MaxHeaderLength = 1 + 5 + 4;

    // LZ4 refers to at most the last 64 KB of a dictionary; a sample is cut to its first 2 KB, the structure and the
    // text values share, rather than what's particular to each, e.g. keys and signatures.
    private const int DictionarySize = 64 * 1024;
    private const int SampleSize = 2048;

    private static readonly ConcurrentDictionary<uint, Dictionary> Loaded = new();

    public static bool IsCompressed(ReadOnlySpan<byte> value) => !value.IsEmpty && value[0] == Marker;

    /// <summary>Compresses a serialized value, with the dictionary, if any.</summary>
    /// <param name="rented">An array of the pool, which the caller returns once it stored the value.</param>
    /// <returns>The compressed value, in the rented array, or the serialized value if compressing doesn't make it smaller.</returns>
    public static ReadOnlySpan<byte> Compress(ReadOnlySpan<byte> serialized, Dictionary? dictionary, out byte[] rented)
    {
        rented = ArrayPool<byte>.Shared.Rent(MaxHeaderLength + LZ4Codec.CompressBound(serialized.Length));
        var buffer = rented.AsSpan();
        buffer[0] = Marker;
        var position = 1 + WriteVarint(buffer[1..], (uint)serialized.Length);
        BinaryPrimitives.WriteUInt32BigEndian(buffer[position..], dictionary?.Id ?? 0);
        position += 4;
        position += dictionary is null
            ? LZ4Codec.Compress(serialized, buffer[position..], 1)
            : LZ4Codec.Compress(serialized, buffer[position..], dictionary.Digest, 1);
        return position < serialized.Length ? buffer[..position] : serialized;
    }

    /// <summary>Decompresses a value which <see cref="IsCompressed"/>.</summary>
    /// <param name="mapName">The map of the value, whose dictionaries it refers to.</param>
    /// <param name="rented">An array of the pool, which the caller returns once it deserialized the value.</param>
    /// <returns>The serialized value, in the rented array.</returns>
    /// <exception cref="InvalidDataException">The value is malformed, or its dictionary isn't stored.</exception>
    public static ReadOnlySpan<byte> Decompress(Txn txn, string mapName, ReadOnlySpan<byte> value, out byte[] rented)
    {
        var position = 1;
        var length = ReadVarint(value, ref position, mapName);
        if (position + 4 > value.Length)
        {
            throw Malformed(mapName);
        }

        var id = BinaryPrimitives.ReadUInt32BigEndian(value[position..]);
        position += 4;
        var dictionary = id == 0 ? null : Get(txn, mapName, id);
        rented = ArrayPool<byte>.Shared.Rent(length);
        var serialized = rented.AsSpan(0, length);
        var written = dictionary is null
            ? LZ4Codec.Decompress(value[position..], serialized)
            : LZ4Codec.Decompress(value[position..], serialized, dictionary.Content);
        if (written != length)
        {
            ArrayPool<byte>.Shared.Return(rented);
            throw Malformed(mapName);
        }

        return serialized;
    }

    /// <summary>The dictionary of the content, of samples of serialized values: the latest samples last, up to 64 KB.</summary>
    public static Dictionary Build(IReadOnlyList<byte[]> samples)
    {
        var content = new List<byte>(DictionarySize);
        for (var i = samples.Count - 1; i >= 0 && content.Count < DictionarySize; i--)
        {
            content.InsertRange(0, samples[i].AsSpan(0, Math.Min(SampleSize, samples[i].Length)).ToArray());
        }

        var bytes = content.Count > DictionarySize ? content.GetRange(content.Count - DictionarySize, DictionarySize).ToArray() : content.ToArray();
        return Loaded.GetOrAdd(IdOf(bytes), id => new Dictionary(id, bytes));
    }

    /// <summary>Stores the dictionary of the entity map in the database of the read-write transaction, unless it's stored.</summary>
    /// <returns>false if another dictionary of the map has the same ID, which can't be used then.</returns>
    public static bool Store(Txn txn, string mapName, Dictionary dictionary)
    {
        EntityMaps.Open(txn, DictionariesMapName, KeyMode.Usual, ValueMode.Single, typeof(EntityCompression), out var map, out _);
        var key = Key(mapName, dictionary.Id);
        if (txn.TryGet(map, key, out var stored))
        {
            return stored[8..].SequenceEqual(dictionary.Content);
        }

        var value = new byte[8 + dictionary.Content.Length];
        BinaryPrimitives.WriteInt64BigEndian(value, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        dictionary.Content.CopyTo(value, 8);
        txn.Insert(map, key, value);
        return true;
    }

    /// <summary>The dictionary of the entity map stored last in the database, or null if it has none.</summary>
    public static Dictionary? Latest(Txn txn, string mapName)
    {
        if (!EntityMaps.Open(txn, DictionariesMapName, KeyMode.Usual, ValueMode.Single, typeof(EntityCompression), out var map, out _))
        {
            return null;
        }

        var prefix = Key(mapName, 0).AsSpan(..^4);
        using var cursor = txn.OpenCursor(map);
        (uint Id, long CreatedAt)? latest = null;
        var found = cursor.Move(MoveOperation.KeyLowerbound, prefix, default, out var key, out var value, out _);
        while (found && key.Length == prefix.Length + 4 && key.StartsWith(prefix))
        {
            var createdAt = BinaryPrimitives.ReadInt64BigEndian(value);
            if (latest is null || createdAt >= latest.Value.CreatedAt)
            {
                latest = (BinaryPrimitives.ReadUInt32BigEndian(key[prefix.Length..]), createdAt);
            }

            found = cursor.Move(MoveOperation.Next, out key, out value);
        }

        return latest is { } last ? Get(txn, mapName, last.Id) : null;
    }

    /// <summary>The dictionary with the ID, which the process loaded, or which the database stores for the entity map.</summary>
    /// <exception cref="InvalidDataException">The dictionary isn't stored.</exception>
    private static Dictionary Get(Txn txn, string mapName, uint id)
    {
        if (Loaded.TryGetValue(id, out var dictionary))
        {
            return dictionary;
        }

        if (!EntityMaps.Open(txn, DictionariesMapName, KeyMode.Usual, ValueMode.Single, typeof(EntityCompression), out var map, out _)
            || !txn.TryGet(map, Key(mapName, id), out var stored) || stored.Length < 8 || IdOf(stored[8..]) != id)
        {
            throw new InvalidDataException(
                $"A value of \"{mapName}\" is compressed with the dictionary {id}, which \"{DictionariesMapName}\" doesn't have.");
        }

        return Loaded.GetOrAdd(id, new Dictionary(id, stored[8..].ToArray()));
    }

    private static uint IdOf(ReadOnlySpan<byte> content)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(content, hash);
        return Math.Max(1, BinaryPrimitives.ReadUInt32BigEndian(hash));
    }

    private static byte[] Key(string mapName, uint id)
    {
        var length = Encoding.UTF8.GetByteCount(mapName);
        var key = new byte[length + 1 + 4];
        Encoding.UTF8.GetBytes(mapName, key);
        BinaryPrimitives.WriteUInt32BigEndian(key.AsSpan(length + 1), id);
        return key;
    }

    private static int WriteVarint(Span<byte> destination, uint value)
    {
        var position = 0;
        for (; value >= 0x80; value >>= 7)
        {
            destination[position++] = (byte)(value | 0x80);
        }

        destination[position++] = (byte)value;
        return position;
    }

    private static int ReadVarint(ReadOnlySpan<byte> value, ref int position, string mapName)
    {
        uint result = 0;
        for (var shift = 0; shift < 35; shift += 7)
        {
            if (position >= value.Length)
            {
                break;
            }

            var current = value[position++];
            result |= (uint)(current & 0x7F) << shift;
            if (current < 0x80)
            {
                return result <= int.MaxValue ? (int)result : throw Malformed(mapName);
            }
        }

        throw Malformed(mapName);
    }

    private static InvalidDataException Malformed(string mapName) => new($"A compressed value of \"{mapName}\" is malformed.");

    /// <summary>A dictionary: its ID, its content, which decompresses, and its digest, which compresses.</summary>
    internal sealed class Dictionary(uint id, byte[] content)
    {
        private LZ4Dictionary? digest;

        public uint Id => id;

        public byte[] Content => content;

        // Made once it compresses: a database which is only read doesn't need it.
        public LZ4Dictionary Digest => this.digest ??= new LZ4Dictionary(content);
    }
}

/// <summary>
/// The dictionary an entity type compresses its values with: built from samples of its first values, or the latest
/// one a database stores for it, and stored in the database of each transaction which uses it.
/// </summary>
/// <remarks>
/// The process has one dictionary of an entity type for all the databases it opens, as its ID is made from its content:
/// a database gets a copy of it with the first value compressed with it.
/// </remarks>
internal static class EntityCompression<TEntity>
    where TEntity : INmdbxEntity<TEntity>
{
    private static readonly Lock Gate = new();
    private static List<byte[]>? samples = [];
    private static long written;
    private static bool lookedUp;
    private static EntityCompression.Dictionary? active;

    // The transaction which stored the active dictionary last, or found it stored, on this thread.
    [ThreadStatic]
    private static Txn? storedIn;

    [ThreadStatic]
    private static ulong storedInId;

    [ThreadStatic]
    private static EntityCompression.Dictionary? stored;

    /// <summary>
    /// The dictionary to compress the serialized value with, which is stored in the database of the read-write
    /// transaction; null while there isn't one, which the value may be a sample for.
    /// </summary>
    public static EntityCompression.Dictionary? Prepare(Txn txn, ReadOnlySpan<byte> serialized)
    {
        var dictionary = Volatile.Read(ref active) ?? Sample(txn, serialized);
        if (dictionary is null)
        {
            return null;
        }

        // Once for each transaction: one which stored it may have been aborted since.
        var id = txn.Id;
        if (!ReferenceEquals(storedIn, txn) || storedInId != id || !ReferenceEquals(stored, dictionary))
        {
            if (!EntityCompression.Store(txn, TEntity.MapName, dictionary))
            {
                return null;
            }

            (storedIn, storedInId, stored) = (txn, id, dictionary);
        }

        return dictionary;
    }

    private static EntityCompression.Dictionary? Sample(Txn txn, ReadOnlySpan<byte> serialized)
    {
        lock (Gate)
        {
            if (active is not null)
            {
                return active;
            }

            // The dictionary the database has, from an earlier run.
            if (!lookedUp)
            {
                lookedUp = true;
                if (EntityCompression.Latest(txn, TEntity.MapName) is { } latest)
                {
                    Volatile.Write(ref active, latest);
                    return latest;
                }
            }

            if (samples is null || ++written % EntityCompression.SampleInterval != 0)
            {
                return null;
            }

            samples.Add(serialized.ToArray());
            if (samples.Count < EntityCompression.SampleCount)
            {
                return null;
            }

            var built = EntityCompression.Build(samples);
            samples = null;
            Volatile.Write(ref active, built);
            return built;
        }
    }
}
