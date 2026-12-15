using System.Buffers.Binary;

namespace Eleris.XisfNet.Blocks;

/// <summary>
/// The XISF data blocks file (<c>.xisb</c>) of a distributed unit: a file header, a block index, and the blocks.
/// <para>
/// The layout of section 9.4 of the XISF 1.0 specification, all integers little-endian:
/// </para>
/// <list type="bullet">
/// <item>File header, 16 bytes: the signature <c>XISB0100</c>, then 8 reserved bytes (written as zeros, ignored on read).</item>
/// <item>Block index: a linked list of nodes, the first right after the file header. A node is a header of 16 bytes (the number of its
/// elements, uint32; 4 reserved bytes; the position of the next node from the start of the file, uint64, 0 for the last node), then
/// its elements.</item>
/// <item>Element, 40 bytes: the unique id of the block (uint64), its position from the start of the file (uint64), its length (uint64),
/// its uncompressed length (uint64, 0 when not compressed), 8 reserved bytes. An element whose position is 0 is free: it describes no block,
/// and its length and uncompressed length are 0.</item>
/// </list>
/// <para>
/// A file is untrusted: the number of nodes and elements is bounded by <see cref="XisfReadOptions.MaxBlockIndexElements"/>, a node
/// list that loops is refused, and every position and length is checked against the size of the file without overflow.
/// </para>
/// </summary>
internal static class BlocksFile
{
    /// <summary>The signature of an XISF 1.0 data blocks file.</summary>
    public static ReadOnlySpan<byte> Signature => "XISB0100"u8;

    public const int HeaderSize = 16;
    public const int NodeHeaderSize = 16;
    public const int ElementSize = 40;

    /// <summary>The place of a block, as its index element says; checked against the file when it is looked up.</summary>
    internal readonly record struct Entry(ulong Position, ulong Length, ulong UncompressedLength);

    /// <summary>The block index of a file: its blocks by unique id; ids found more than once cannot be used.</summary>
    internal sealed class Index(Dictionary<ulong, Entry> entries, HashSet<ulong> duplicates)
    {
        public int Count => entries.Count;

        /// <summary>
        /// The block of an id, checked against the size of the file. <paramref name="legacy"/>, when given, is looked up when <paramref name="id"/>
        /// is not in the index (an id written by an earlier version of this library, see <see cref="XisfDataBlock.LegacyBlockIndexId"/>).
        /// </summary>
        public Entry Find(ulong id, ulong? legacy, long fileLength, string context, string name)
        {
            if (legacy is { } old && !entries.ContainsKey(id) && !duplicates.Contains(id) && (entries.ContainsKey(old) || duplicates.Contains(old))) id = old;
            if (duplicates.Contains(id))
                throw new XisfException($"{context}: the block index of '{name}' has several elements with the id {id:x}: the block is ambiguous.");
            if (!entries.TryGetValue(id, out var entry))
                throw new XisfException($"{context}: the block index of '{name}' has no element with the id {id:x}.");
            ulong length = (ulong)fileLength;
            if (entry.Position > length || entry.Length > length - entry.Position)
                throw new XisfException(
                    $"{context}: the block {id:x} of '{name}' at {entry.Position} of {entry.Length} bytes goes beyond the end of the file ({fileLength} bytes).");
            if (entry.Position < HeaderSize && entry.Length > 0)
                throw new XisfException($"{context}: the block {id:x} of '{name}' at {entry.Position} starts inside the file header.");
            return entry;
        }
    }

    /// <summary>Reads the block index of a data blocks file.</summary>
    public static Index ReadIndex(ByteSource source, int maxElements, string name, CancellationToken cancellationToken)
    {
        var task = ReadIndexCore(source, maxElements, name, sync: true, cancellationToken);
        return task.IsCompleted ? task.Result : task.AsTask().GetAwaiter().GetResult();
    }

    /// <summary>The asynchronous version of <see cref="ReadIndex"/>.</summary>
    public static ValueTask<Index> ReadIndexAsync(ByteSource source, int maxElements, string name, CancellationToken cancellationToken) =>
        ReadIndexCore(source, maxElements, name, sync: false, cancellationToken);

    private static async ValueTask<Index> ReadIndexCore(ByteSource source, int maxElements, string name, bool sync, CancellationToken cancellationToken)
    {
        if (source.Length < HeaderSize + NodeHeaderSize)
            throw new XisfException($"'{name}' holds {source.Length} bytes: too short to be an XISF data blocks file, which starts with a header and a block index.");
        var header = new byte[HeaderSize];
        await Read(source, 0, header, sync, cancellationToken).ConfigureAwait(false);
        if (!header.AsSpan(0, 8).SequenceEqual(Signature))
            throw new XisfException($"'{name}' does not start with the signature XISB0100: it is not an XISF 1.0 data blocks file.");

        var entries = new Dictionary<ulong, Entry>();
        var duplicates = new HashSet<ulong>();
        var visited = new HashSet<long>();
        var nodeHeader = new byte[NodeHeaderSize];
        long position = HeaderSize;
        long elements = 0;
        while (position != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!visited.Add(position))
                throw new XisfException($"The block index of '{name}' loops: the node at {position} is reached twice.");
            if (visited.Count > maxElements)
                throw new XisfLimitExceededException($"The block index of '{name}' has more than MaxBlockIndexElements ({maxElements}) nodes.",
                    nameof(XisfReadOptions.MaxBlockIndexElements));
            if (position < HeaderSize || position > source.Length - NodeHeaderSize)
                throw new XisfException($"The block index of '{name}' has a node at {position}, outside the file ({source.Length} bytes): it is damaged or truncated.");
            await Read(source, position, nodeHeader, sync, cancellationToken).ConfigureAwait(false);
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(nodeHeader);
            ulong next = BinaryPrimitives.ReadUInt64LittleEndian(nodeHeader.AsSpan(8));

            long room = (source.Length - position - NodeHeaderSize) / ElementSize;
            if (count > room)
                throw new XisfException($"The block index node of '{name}' at {position} announces {count} elements, but the file ends after {room}: it is truncated.");
            elements += count;
            if (elements > maxElements)
                throw new XisfLimitExceededException($"The block index of '{name}' has more than MaxBlockIndexElements ({maxElements}) elements.",
                    nameof(XisfReadOptions.MaxBlockIndexElements));

            // Bounded by MaxBlockIndexElements and by the size of the file, checked above.
            long size = count * (long)ElementSize;
            if (size > Array.MaxLength)
                throw new XisfLimitExceededException($"The block index node of '{name}' at {position} is larger than an array.", nameof(XisfReadOptions.MaxBlockIndexElements));
            var bytes = new byte[size];
            await Read(source, position + NodeHeaderSize, bytes, sync, cancellationToken).ConfigureAwait(false);
            for (int i = 0; i < bytes.Length; i += ElementSize)
            {
                var element = bytes.AsSpan(i, ElementSize);
                ulong id = BinaryPrimitives.ReadUInt64LittleEndian(element);
                var entry = new Entry(
                    BinaryPrimitives.ReadUInt64LittleEndian(element[8..]),
                    BinaryPrimitives.ReadUInt64LittleEndian(element[16..]),
                    BinaryPrimitives.ReadUInt64LittleEndian(element[24..]));
                // Section 9.4: a free element has a position of 0. Its id is a placeholder: it does not count as a duplicate.
                if (entry.Position == 0) continue;
                if (!entries.TryAdd(id, entry)) duplicates.Add(id);
            }

            if (next > (ulong)long.MaxValue)
                throw new XisfException($"The block index node of '{name}' at {position} points to a next node at {next}, outside the file.");
            position = (long)next;
        }
        return new Index(entries, duplicates);
    }

    private static ValueTask Read(ByteSource source, long position, byte[] buffer, bool sync, CancellationToken cancellationToken)
    {
        if (!sync) return source.ReadExactlyAsync(position, buffer, cancellationToken);
        source.ReadExactly(position, buffer);
        return ValueTask.CompletedTask;
    }

    /// <summary>The file header and a block index of one node, for blocks given as (id, position, length, uncompressed length).</summary>
    public static byte[] Header(IReadOnlyList<(ulong Id, long Position, long Length, long UncompressedLength)> blocks)
    {
        var bytes = new byte[IndexEnd(blocks.Count)];
        Signature.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(HeaderSize), (uint)blocks.Count);
        // The next node: none.
        for (int i = 0; i < blocks.Count; i++)
        {
            var element = bytes.AsSpan(HeaderSize + NodeHeaderSize + i * ElementSize, ElementSize);
            var (id, position, length, uncompressed) = blocks[i];
            BinaryPrimitives.WriteUInt64LittleEndian(element, id);
            BinaryPrimitives.WriteUInt64LittleEndian(element[8..], (ulong)position);
            BinaryPrimitives.WriteUInt64LittleEndian(element[16..], (ulong)length);
            BinaryPrimitives.WriteUInt64LittleEndian(element[24..], (ulong)uncompressed);
        }
        return bytes;
    }

    /// <summary>The position right after a block index of one node of <paramref name="count"/> elements.</summary>
    public static long IndexEnd(int count) => HeaderSize + NodeHeaderSize + (long)count * ElementSize;
}
