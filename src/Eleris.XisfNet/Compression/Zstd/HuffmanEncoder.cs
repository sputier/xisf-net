using System.Buffers.Binary;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// Compresses the literals of a Zstandard block with Huffman codes (RFC 8878, sections 3.1.1.3.1 and 4.2): a Compressed_Literals_Block
/// with its tree description and one stream (up to 1023 literals) or four.
/// </summary>
internal static class HuffmanEncoder
{
    /// <summary>The longest literals section that fits a single stream (10-bit sizes).</summary>
    private const int MaxSingleStream = 1023;

    /// <summary>
    /// Writes <paramref name="literals"/> as a Compressed_Literals_Block and returns the size of the section, or 0 when Huffman coding
    /// would not make it smaller than <paramref name="sizeToBeat"/> (or is not possible).
    /// </summary>
    /// <param name="literals">The literals, at least two different byte values.</param>
    /// <param name="destination">Room for the section: at least twice the literals plus 1 KiB.</param>
    /// <param name="sizeToBeat">The size of the other representation of the literals.</param>
    public static int TryWriteLiterals(ReadOnlySpan<byte> literals, Span<byte> destination, int sizeToBeat)
    {
        Span<int> counts = stackalloc int[256];
        foreach (byte b in literals) counts[b]++;

        Span<byte> lengths = stackalloc byte[256];
        int maxBits = BuildCodeLengths(counts, lengths);
        if (maxBits == 0) return 0;

        long payloadBits = 0;
        for (int s = 0; s < 256; s++) payloadBits += (long)counts[s] * lengths[s];
        bool fourStreams = literals.Length > MaxSingleStream;
        int headerSize = HeaderSize(fourStreams, literals.Length, literals.Length);
        if (headerSize + (payloadBits >> 3) + (fourStreams ? 6 : 0) >= sizeToBeat) return 0;

        // Weights, and the canonical codes they imply (section 4.2.1.3).
        int lastSymbol = 255;
        while (lengths[lastSymbol] == 0) lastSymbol--;
        Span<byte> weights = stackalloc byte[256];
        for (int s = 0; s <= lastSymbol; s++) weights[s] = (byte)(lengths[s] == 0 ? 0 : maxBits + 1 - lengths[s]);
        Span<ushort> codes = stackalloc ushort[256];
        int rank = 0;
        for (int weight = 1; weight <= maxBits; weight++)
        {
            for (int s = 0; s <= lastSymbol; s++)
            {
                if (weights[s] != weight) continue;
                codes[s] = (ushort)(rank >> (weight - 1));
                rank += 1 << (weight - 1);
            }
        }

        // The tree description, the jump table and the streams go after the largest header; the header is written once the size is known.
        const int maxHeader = 5;
        Span<byte> body = destination[maxHeader..];
        int descriptionSize = WriteTreeDescription(weights[..lastSymbol], body);
        if (descriptionSize == 0) return 0;

        int bodySize = descriptionSize;
        if (!fourStreams)
        {
            bodySize += WriteStream(literals, lengths, codes, body[bodySize..]);
        }
        else
        {
            int segment = (literals.Length + 3) / 4;
            Span<byte> jumpTable = body.Slice(bodySize, 6);
            bodySize += 6;
            for (int i = 0; i < 4; i++)
            {
                int start = i * segment;
                int length = i < 3 ? segment : literals.Length - 3 * segment;
                int streamSize = WriteStream(literals.Slice(start, length), lengths, codes, body[bodySize..]);
                if (i < 3)
                {
                    if (streamSize > ushort.MaxValue) return 0;
                    BinaryPrimitives.WriteUInt16LittleEndian(jumpTable[(2 * i)..], (ushort)streamSize);
                }

                bodySize += streamSize;
            }
        }

        headerSize = HeaderSize(fourStreams, literals.Length, bodySize);
        if (headerSize == 0 || headerSize + bodySize >= sizeToBeat) return 0;

        int sizeFormat = !fourStreams ? 0 : headerSize == 3 ? 1 : headerSize == 4 ? 2 : 3;
        int sizeBits = headerSize == 3 ? 10 : headerSize == 4 ? 14 : 18;
        ulong header = 2UL | ((ulong)sizeFormat << 2) | ((ulong)literals.Length << 4) | ((ulong)bodySize << (4 + sizeBits));
        body[..bodySize].CopyTo(destination[headerSize..]);
        for (int i = 0; i < headerSize; i++) destination[i] = (byte)(header >> (8 * i));
        return headerSize + bodySize;
    }

    /// <summary>The size of the literals section header for these sizes, or 0 when they do not fit any header.</summary>
    private static int HeaderSize(bool fourStreams, int regeneratedSize, int compressedSize)
    {
        int largest = Math.Max(regeneratedSize, compressedSize);
        if (!fourStreams) return largest <= MaxSingleStream ? 3 : 0;
        return largest switch { <= 1023 => 3, <= 16383 => 4, <= 262143 => 5, _ => 0 };
    }

    /// <summary>Writes one Huffman-coded stream: the literals from last to first, so that the decoder reads them in order.</summary>
    private static int WriteStream(ReadOnlySpan<byte> literals, ReadOnlySpan<byte> lengths, ReadOnlySpan<ushort> codes, Span<byte> destination)
    {
        var writer = new ForwardBitWriter(destination);
        for (int i = literals.Length - 1; i >= 0; i--)
        {
            byte symbol = literals[i];
            writer.AddBits(codes[symbol], lengths[symbol]);
        }

        return writer.Close();
    }

    /// <summary>
    /// Code lengths of at most <see cref="ZstdTables.MaxHuffmanBits"/> bits for the byte counts: a Huffman code, rebuilt from flattened
    /// counts while it is too deep. Returns the longest length, or 0 when fewer than two symbols are present.
    /// </summary>
    internal static int BuildCodeLengths(ReadOnlySpan<int> counts, Span<byte> lengths)
    {
        Span<long> weights = stackalloc long[256];
        int present = 0;
        for (int s = 0; s < 256; s++)
        {
            weights[s] = counts[s];
            if (counts[s] > 0) present++;
        }

        lengths.Clear();
        if (present < 2) return 0;

        while (true)
        {
            int maxBits = HuffmanLengths(weights, lengths);
            if (maxBits <= ZstdTables.MaxHuffmanBits) return maxBits;
            for (int s = 0; s < 256; s++)
            {
                if (weights[s] > 0) weights[s] = (weights[s] + 1) / 2;
            }
        }
    }

    /// <summary>The lengths of an optimal (unbounded) Huffman code; returns the longest.</summary>
    private static int HuffmanLengths(ReadOnlySpan<long> weights, Span<byte> lengths)
    {
        // Nodes 0 to 255 are the symbols, the following ones the internal nodes in order of creation (a parent comes after its children).
        // The two-queue construction: the leaves sorted by (weight, symbol), and the internal nodes, created in order of weight. The
        // smaller of the two fronts is merged first, the leaf on a tie: the same tree as a priority queue ordered by (weight, node).
        Span<int> parent = stackalloc int[512];
        Span<long> leaves = stackalloc long[256];
        int leafCount = 0;
        for (int s = 0; s < 256; s++)
        {
            // weight * 256 + symbol: one sortable key, weights being at most a block of literals.
            if (weights[s] > 0) leaves[leafCount++] = (weights[s] << 8) | (long)s;
        }
        leaves = leaves[..leafCount];
        leaves.Sort();

        Span<long> internalWeights = stackalloc long[256];
        int leaf = 0, first = 0, next = 256;
        while ((leafCount - leaf) + (next - 256 - first) > 1)
        {
            int a = TakeSmallest(leaves, ref leaf, internalWeights, ref first, next, out long weightA);
            int b = TakeSmallest(leaves, ref leaf, internalWeights, ref first, next, out long weightB);
            parent[a] = next;
            parent[b] = next;
            internalWeights[next - 256] = weightA + weightB;
            next++;
        }

        int root = next - 1;
        Span<byte> depth = stackalloc byte[512];
        depth[root] = 0;
        for (int node = root - 1; node >= 256; node--) depth[node] = (byte)(depth[parent[node]] + 1);

        int maxBits = 0;
        for (int s = 0; s < 256; s++)
        {
            if (weights[s] == 0)
            {
                lengths[s] = 0;
                continue;
            }

            int length = depth[parent[s]] + 1;
            lengths[s] = (byte)Math.Min(length, 255);
            maxBits = Math.Max(maxBits, length);
        }

        return maxBits;
    }

    /// <summary>The node of smallest (weight, node) at the front of the leaves or of the internal nodes; moves past it.</summary>
    private static int TakeSmallest(ReadOnlySpan<long> leaves, ref int leaf, ReadOnlySpan<long> internalWeights, ref int first, int next, out long weight)
    {
        bool hasInternal = first < next - 256;
        if (leaf < leaves.Length && (!hasInternal || (leaves[leaf] >> 8) <= internalWeights[first]))
        {
            weight = leaves[leaf] >> 8;
            return (int)(leaves[leaf++] & 0xFF);
        }
        weight = internalWeights[first];
        return 256 + first++;
    }

    /// <summary>
    /// Writes the Huffman tree description (section 4.2.1): the weights of all symbols but the last, compressed with FSE or 4 bits
    /// each, whichever is smaller. Returns 0 when neither can represent them.
    /// </summary>
    private static int WriteTreeDescription(ReadOnlySpan<byte> weights, Span<byte> destination)
    {
        int count = weights.Length;
        int directSize = count <= 128 ? 1 + (count + 1) / 2 : int.MaxValue;

        Span<byte> compressed = stackalloc byte[256];
        int compressedSize = CompressWeights(weights, compressed[1..]);
        if (compressedSize > 0 && compressedSize < 128 && 1 + compressedSize < directSize)
        {
            destination[0] = (byte)compressedSize;
            compressed.Slice(1, compressedSize).CopyTo(destination[1..]);
            return 1 + compressedSize;
        }

        if (directSize == int.MaxValue) return 0;
        destination[0] = (byte)(127 + count);
        destination.Slice(1, directSize - 1).Clear();
        for (int i = 0; i < count; i++) destination[1 + i / 2] |= (byte)((i & 1) == 0 ? weights[i] << 4 : weights[i]);
        return directSize;
    }

    /// <summary>
    /// Compresses the weights with FSE, two interleaved states sharing one table (section 4.2.1.2), and returns the size, or 0 when
    /// they do not lend themselves to it (a single weight value, or too few weights).
    /// </summary>
    private static int CompressWeights(ReadOnlySpan<byte> weights, Span<byte> destination)
    {
        int count = weights.Length;
        if (count < 2) return 0;
        Span<int> histogram = stackalloc int[ZstdTables.MaxHuffmanBits + 1];
        foreach (byte w in weights) histogram[w]++;
        int maxWeight = ZstdTables.MaxHuffmanBits;
        while (histogram[maxWeight] == 0) maxWeight--;
        int distinct = 0;
        foreach (int h in histogram)
        {
            if (h > 0) distinct++;
        }

        if (distinct < 2) return 0;

        int accuracyLog = FseEncodingTable.OptimalAccuracyLog(ZstdTables.MaxHuffmanWeightAccuracyLog, count, maxWeight);
        short[] normalized = FseEncodingTable.Normalize(histogram[..(maxWeight + 1)], count, accuracyLog);
        int size = FseEncodingTable.WriteDescription(normalized, accuracyLog, destination);
        var table = FseEncodingTable.Build(normalized, accuracyLog);

        // Encoded from the last weight to the first; the state that decodes the even weights is flushed last, so it is read first.
        Span<byte> stream = stackalloc byte[256];
        var writer = new ForwardBitWriter(stream);
        int i = count;
        uint evenState;
        uint oddState;
        if ((count & 1) != 0)
        {
            evenState = table.InitialState(weights[--i]);
            oddState = table.InitialState(weights[--i]);
            table.Encode(ref writer, ref evenState, weights[--i]);
        }
        else
        {
            oddState = table.InitialState(weights[--i]);
            evenState = table.InitialState(weights[--i]);
        }

        while (i > 0)
        {
            table.Encode(ref writer, ref oddState, weights[--i]);
            table.Encode(ref writer, ref evenState, weights[--i]);
        }

        table.Flush(ref writer, oddState);
        table.Flush(ref writer, evenState);
        int streamSize = writer.Close();
        if (size + streamSize > destination.Length) return 0;
        stream[..streamSize].CopyTo(destination[size..]);
        return size + streamSize;
    }
}
