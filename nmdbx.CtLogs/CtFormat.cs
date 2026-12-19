using System.Buffers.Binary;
using System.Security.Cryptography;
using MessagePack;
using nmdbx.CtLogs.Entities;
using nmdbx.Orm;
using SerializerFoundation;

namespace nmdbx.CtLogs;

/// <summary>
/// A SHA-256 fingerprint of a certificate, as a value which can be a dictionary key, a primary key or an indexed value
/// of an entity, in the order of its bytes, and a member of one, as MessagePack binary of 32 bytes.
/// </summary>
[MessagePackFormatter(typeof(FingerprintFormatter<,>))]
public readonly record struct Fingerprint(ulong A, ulong B, ulong C, ulong D) : INmdbxKey<Fingerprint>
{
    public const int Size = 32;

    public static Fingerprint Read(ReadOnlySpan<byte> bytes)
        => new(BinaryPrimitives.ReadUInt64BigEndian(bytes), BinaryPrimitives.ReadUInt64BigEndian(bytes[8..]),
            BinaryPrimitives.ReadUInt64BigEndian(bytes[16..]), BinaryPrimitives.ReadUInt64BigEndian(bytes[24..]));

    public static Fingerprint Of(ReadOnlySpan<byte> certificate)
    {
        Span<byte> hash = stackalloc byte[Size];
        SHA256.HashData(certificate, hash);
        return Read(hash);
    }

    public void Write(Span<byte> destination)
    {
        BinaryPrimitives.WriteUInt64BigEndian(destination, this.A);
        BinaryPrimitives.WriteUInt64BigEndian(destination[8..], this.B);
        BinaryPrimitives.WriteUInt64BigEndian(destination[16..], this.C);
        BinaryPrimitives.WriteUInt64BigEndian(destination[24..], this.D);
    }

    /// <summary>The lowercase hex, as in the issuer URLs of tiled logs.</summary>
    public override string ToString()
    {
        Span<byte> bytes = stackalloc byte[Size];
        this.Write(bytes);
        return Convert.ToHexStringLower(bytes);
    }

    public int EncodeKey(Span<byte> buffer)
    {
        this.Write(buffer);
        return Size;
    }

    public static Fingerprint DecodeKey(ReadOnlySpan<byte> key)
        => key.Length == Size ? Read(key) : throw new InvalidOperationException($"A fingerprint key has {key.Length} bytes, not {Size}.");
}

/// <summary>Serializes a fingerprint as MessagePack binary of its 32 bytes, rather than as an array of 4 numbers.</summary>
public sealed class FingerprintFormatter<TWriteBuffer, TReadBuffer> : IMessagePackFormatter<TWriteBuffer, TReadBuffer, Fingerprint>
    where TWriteBuffer : struct, IWriteBuffer, allows ref struct
    where TReadBuffer : struct, IReadBuffer, allows ref struct
{
    public void Initialize(MessagePackFormatterResolver resolver)
    {
    }

    public void Serialize(ref TWriteBuffer buffer, ref SerializeState state, Fingerprint value)
    {
        Span<byte> bytes = stackalloc byte[Fingerprint.Size];
        value.Write(bytes);
        buffer.WriteBinary(bytes);
    }

    public void Deserialize(ref TReadBuffer buffer, ref DeserializeState state, ref Fingerprint value)
    {
        var length = buffer.ReadBinHeader();
        if (length != Fingerprint.Size)
        {
            throw new MessagePackSerializationException($"A fingerprint has {length} bytes, not {Fingerprint.Size}.");
        }

        // CopyTo reads without consuming.
        Span<byte> bytes = stackalloc byte[Fingerprint.Size];
        buffer.CopyTo(bytes);
        buffer.Advance(Fingerprint.Size);
        value = Fingerprint.Read(bytes);
    }
}

/// <summary>
/// An entry as the parts this tool stores: the leaf (an RFC 6962 MerkleTreeLeaf), the precertificate of a
/// precertificate entry, and the chain, by fingerprints and with the certificates when they're at hand.
/// </summary>
/// <param name="Tail">The precertificate, or the whole extra data of a <see cref="EntryFormat.Raw"/> entry.</param>
/// <param name="ChainCertificates">The DER of the chain certificates, by index in <paramref name="Chain"/>; empty for tiled logs.</param>
public readonly record struct EntryParts(
    EntryFormat Format,
    long Timestamp,
    ReadOnlyMemory<byte> Leaf,
    ReadOnlyMemory<byte> Tail,
    Fingerprint[] Chain,
    ReadOnlyMemory<byte>[] ChainCertificates);

/// <summary>Reads and writes the TLS structures of RFC 6962 and the static CT API.</summary>
public static class CtFormat
{
    private const ushort X509Entry = 0;
    private const ushort PrecertEntry = 1;

    // The smallest TileLeaf: a timestamp, an entry type, an empty certificate, extensions and chain, with their lengths.
    private const int MinTileLeaf = 8 + 2 + 3 + 2 + 2;

    /// <summary>
    /// Splits an entry of <c>get-entries</c>: the leaf, and the extra data, which is the chain of an X.509 entry, or the
    /// precertificate and its chain. Extra data which can't be parsed is kept whole, as a <see cref="EntryFormat.Raw"/>
    /// entry.
    /// </summary>
    /// <exception cref="FormatException">The leaf is not a timestamped entry of version 1.</exception>
    public static EntryParts ParseRfc6962(ReadOnlyMemory<byte> leaf, ReadOnlyMemory<byte> extraData)
    {
        var (timestamp, entryType) = ReadLeafHeader(leaf.Span);
        var chainRanges = new List<Range>();
        var precertificate = default(Range);
        var parsed = entryType switch
        {
            X509Entry => TryReadCertificateList(extraData.Span, 0, chainRanges, out var end) && end == extraData.Length,
            PrecertEntry => TryReadPrecertChain(extraData.Span, chainRanges, out precertificate),
            _ => false,
        };

        if (!parsed)
        {
            return new EntryParts(EntryFormat.Raw, timestamp, leaf, extraData, [], []);
        }

        var chain = new Fingerprint[chainRanges.Count];
        var certificates = new ReadOnlyMemory<byte>[chainRanges.Count];
        for (var i = 0; i < chain.Length; i++)
        {
            certificates[i] = extraData[chainRanges[i]];
            chain[i] = Fingerprint.Of(certificates[i].Span);
        }

        return entryType == X509Entry
            ? new EntryParts(EntryFormat.X509, timestamp, leaf, ReadOnlyMemory<byte>.Empty, chain, certificates)
            : new EntryParts(EntryFormat.Precert, timestamp, leaf, extraData[precertificate], chain, certificates);
    }

    /// <summary>
    /// Reads the TileLeaf structures of a data tile of the static CT API. The leaf of each is the MerkleTreeLeaf of
    /// RFC 6962: version 1, a timestamped entry, followed by the timestamped entry of the tile. The precertificates are
    /// slices of <paramref name="tile"/>, and the leaves of an array of their own.
    /// </summary>
    /// <exception cref="FormatException">The tile is malformed.</exception>
    public static List<EntryParts> ParseTile(ReadOnlyMemory<byte> tile)
        => ParseTile(tile, new byte[TileLeavesSize(tile.Length)]);

    /// <summary>The bytes the leaves of a tile take at most, with the 2 bytes each adds to its timestamped entry.</summary>
    public static int TileLeavesSize(int tileLength) => tileLength + (2 * ((tileLength / MinTileLeaf) + 1));

    /// <summary>
    /// Reads the TileLeaf structures of a data tile, as <see cref="ParseTile(ReadOnlyMemory{byte})"/> does, with the
    /// leaves written one after the other to <paramref name="leaves"/>, of <see cref="TileLeavesSize"/> bytes at least.
    /// </summary>
    /// <exception cref="FormatException">The tile is malformed.</exception>
    public static List<EntryParts> ParseTile(ReadOnlyMemory<byte> tile, Memory<byte> leaves)
    {
        if (leaves.Length < TileLeavesSize(tile.Length))
        {
            throw new ArgumentException($"The leaves need {TileLeavesSize(tile.Length)} bytes.", nameof(leaves));
        }

        var entries = new List<EntryParts>(256);
        var data = tile.Span;
        var position = 0;
        var written = 0;
        while (position < data.Length)
        {
            var start = position;
            var timestamp = (long)ReadUInt64(data, ref position);
            var entryType = ReadUInt16(data, ref position);
            if (entryType == X509Entry)
            {
                Skip(data, ref position, ReadUInt24(data, ref position));
            }
            else if (entryType == PrecertEntry)
            {
                Skip(data, ref position, 32);
                Skip(data, ref position, ReadUInt24(data, ref position));
            }
            else
            {
                throw new FormatException($"Unknown entry type {entryType} in a tile.");
            }

            Skip(data, ref position, ReadUInt16(data, ref position));
            var timestampedEntry = data[start..position];

            var precertificate = ReadOnlyMemory<byte>.Empty;
            if (entryType == PrecertEntry)
            {
                var length = ReadUInt24(data, ref position);
                Need(data, position, length);
                precertificate = tile.Slice(position, length);
                position += length;
            }

            var chainLength = ReadUInt16(data, ref position);
            if (chainLength % Fingerprint.Size != 0)
            {
                throw new FormatException("The chain of a tile leaf isn't a list of fingerprints.");
            }

            var chain = new Fingerprint[chainLength / Fingerprint.Size];
            for (var i = 0; i < chain.Length; i++)
            {
                chain[i] = Fingerprint.Read(data[(position + (i * Fingerprint.Size))..]);
            }

            Skip(data, ref position, chainLength);

            // version v1 (0) and leaf type timestamped_entry (0), then the timestamped entry.
            var leaf = leaves.Slice(written, 2 + timestampedEntry.Length);
            leaf.Span[0] = 0;
            leaf.Span[1] = 0;
            timestampedEntry.CopyTo(leaf.Span[2..]);
            written += leaf.Length;
            entries.Add(new EntryParts(entryType == X509Entry ? EntryFormat.X509 : EntryFormat.Precert, timestamp, leaf,
                precertificate, chain, []));
        }

        return entries;
    }

    /// <summary>The timestamp and the entry type of a MerkleTreeLeaf.</summary>
    /// <exception cref="FormatException">The leaf is not a timestamped entry of version 1.</exception>
    public static (long Timestamp, ushort EntryType) ReadLeafHeader(ReadOnlySpan<byte> leaf)
    {
        if (leaf.Length < 12 || leaf[0] != 0 || leaf[1] != 0)
        {
            throw new FormatException("The leaf is not a timestamped entry of version 1.");
        }

        return ((long)BinaryPrimitives.ReadUInt64BigEndian(leaf[2..]), BinaryPrimitives.ReadUInt16BigEndian(leaf[10..]));
    }

    /// <summary>
    /// Where the signed entry of a MerkleTreeLeaf is, which is the same in all the logs which logged its certificate or
    /// precertificate: the certificate with its length, or the issuer key hash and the TBSCertificate with its length;
    /// and where the extensions after it are, without their length.
    /// </summary>
    /// <exception cref="FormatException">The leaf is malformed, or not of the format.</exception>
    public static (Range SignedEntry, Range Extensions) SplitLeaf(ReadOnlySpan<byte> leaf, EntryFormat format)
    {
        var entryType = ReadLeafHeader(leaf).EntryType;
        if (entryType != (format == EntryFormat.X509 ? X509Entry : format == EntryFormat.Precert ? PrecertEntry : -1))
        {
            throw new FormatException($"The leaf is of entry type {entryType}, not {format}.");
        }

        var position = 12;
        if (entryType == PrecertEntry)
        {
            Skip(leaf, ref position, 32);
        }

        Skip(leaf, ref position, ReadUInt24(leaf, ref position));
        var signedEntry = new Range(12, position);
        var length = ReadUInt16(leaf, ref position);
        Skip(leaf, ref position, length);
        if (position != leaf.Length)
        {
            throw new FormatException("The leaf has bytes after its extensions.");
        }

        return (signedEntry, new Range(position - length, position));
    }

    /// <summary>Joins the parts of a MerkleTreeLeaf, as <see cref="SplitLeaf"/> splits it.</summary>
    public static byte[] JoinLeaf(EntryFormat format, long timestamp, ReadOnlySpan<byte> signedEntry, ReadOnlySpan<byte> extensions)
    {
        // version v1 (0) and leaf type timestamped_entry (0), then the timestamped entry.
        var leaf = new byte[12 + signedEntry.Length + 2 + extensions.Length];
        BinaryPrimitives.WriteUInt64BigEndian(leaf.AsSpan(2), (ulong)timestamp);
        BinaryPrimitives.WriteUInt16BigEndian(leaf.AsSpan(10), format == EntryFormat.X509 ? X509Entry : PrecertEntry);
        signedEntry.CopyTo(leaf.AsSpan(12));
        BinaryPrimitives.WriteUInt16BigEndian(leaf.AsSpan(12 + signedEntry.Length), (ushort)extensions.Length);
        extensions.CopyTo(leaf.AsSpan(14 + signedEntry.Length));
        return leaf;
    }

    /// <summary>The certificate of an X.509 leaf, or null for a precertificate leaf, whose certificate is apart.</summary>
    public static ReadOnlyMemory<byte>? LeafCertificate(ReadOnlyMemory<byte> leaf)
    {
        if (ReadLeafHeader(leaf.Span).EntryType != X509Entry)
        {
            return null;
        }

        var position = 12;
        var length = ReadUInt24(leaf.Span, ref position);
        return leaf.Slice(position, length);
    }

    /// <summary>Writes the extra data of <c>get-entries</c> back, as the log served it.</summary>
    public static byte[] WriteExtraData(EntryFormat format, ReadOnlySpan<byte> tail, IReadOnlyList<byte[]> chain)
    {
        if (format == EntryFormat.Raw)
        {
            return tail.ToArray();
        }

        var chainLength = chain.Sum(certificate => 3 + certificate.Length);
        var extra = new byte[(format == EntryFormat.Precert ? 3 + tail.Length : 0) + 3 + chainLength];
        var position = 0;
        if (format == EntryFormat.Precert)
        {
            WriteUInt24(extra, ref position, tail.Length);
            tail.CopyTo(extra.AsSpan(position));
            position += tail.Length;
        }

        WriteUInt24(extra, ref position, chainLength);
        foreach (var certificate in chain)
        {
            WriteUInt24(extra, ref position, certificate.Length);
            certificate.CopyTo(extra, position);
            position += certificate.Length;
        }

        return extra;
    }

    // PrecertChainEntry: the precertificate, then the list of the chain certificates.
    private static bool TryReadPrecertChain(ReadOnlySpan<byte> extra, List<Range> chain, out Range precertificate)
    {
        precertificate = default;
        if (extra.Length < 3)
        {
            return false;
        }

        var position = 0;
        var length = ReadUInt24(extra, ref position);
        if (length == 0 || position + length > extra.Length)
        {
            return false;
        }

        precertificate = new Range(position, position + length);
        return TryReadCertificateList(extra, position + length, chain, out var end) && end == extra.Length;
    }

    // ASN.1Cert<0..2^24-1>: a 24-bit length, then certificates, each with a 24-bit length.
    private static bool TryReadCertificateList(ReadOnlySpan<byte> data, int start, List<Range> certificates, out int end)
    {
        end = start;
        if (start + 3 > data.Length)
        {
            return false;
        }

        var position = start;
        var listEnd = position + 3 + ReadUInt24(data, ref position);
        if (listEnd > data.Length)
        {
            return false;
        }

        while (position < listEnd)
        {
            if (position + 3 > listEnd)
            {
                return false;
            }

            var length = ReadUInt24(data, ref position);
            if (length == 0 || position + length > listEnd)
            {
                return false;
            }

            certificates.Add(new Range(position, position + length));
            position += length;
        }

        end = listEnd;
        return true;
    }

    private static ulong ReadUInt64(ReadOnlySpan<byte> data, ref int position)
    {
        Need(data, position, 8);
        var value = BinaryPrimitives.ReadUInt64BigEndian(data[position..]);
        position += 8;
        return value;
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> data, ref int position)
    {
        Need(data, position, 2);
        var value = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
        position += 2;
        return value;
    }

    private static int ReadUInt24(ReadOnlySpan<byte> data, ref int position)
    {
        Need(data, position, 3);
        var value = (data[position] << 16) | (data[position + 1] << 8) | data[position + 2];
        position += 3;
        return value;
    }

    private static void WriteUInt24(Span<byte> data, ref int position, int value)
    {
        data[position] = (byte)(value >> 16);
        data[position + 1] = (byte)(value >> 8);
        data[position + 2] = (byte)value;
        position += 3;
    }

    private static void Skip(ReadOnlySpan<byte> data, ref int position, int count)
    {
        Need(data, position, count);
        position += count;
    }

    private static void Need(ReadOnlySpan<byte> data, int position, int count)
    {
        if (position + count > data.Length)
        {
            throw new FormatException("The structure ends early.");
        }
    }
}
