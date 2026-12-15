using System.Numerics;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// The Huffman table of Zstandard literals (RFC 8878, section 4.2): read from a tree description, then used to decode the
/// Huffman-coded streams. Indexed by the next <see cref="MaxBits"/> bits of a stream, it gives the symbol and the length of its code.
/// </summary>
internal sealed class HuffmanDecodingTable
{
    private readonly byte[] _symbol = new byte[1 << ZstdTables.MaxHuffmanBits];
    private readonly byte[] _length = new byte[1 << ZstdTables.MaxHuffmanBits];
    private readonly FseDecodingTable _weightTable = new(ZstdTables.MaxHuffmanWeightAccuracyLog);

    /// <summary>The length of the longest code.</summary>
    public int MaxBits { get; private set; }

    /// <summary>Reads a Huffman tree description (section 4.2.1), builds the table and returns the size of the description.</summary>
    public int ReadDescription(ReadOnlySpan<byte> source, ZstdDecodeStatistics? statistics)
    {
        if (source.IsEmpty) throw ZstdErrors.Corrupt("the Huffman tree description is missing.");
        Span<byte> weights = stackalloc byte[256];
        int header = source[0];
        int weightCount;
        int size;
        if (header >= 128)
        {
            weightCount = header - 127;
            size = 1 + (weightCount + 1) / 2;
            if (size > source.Length) throw ZstdErrors.Corrupt("the Huffman tree description is truncated.");
            for (int i = 0; i < weightCount; i++)
            {
                byte pair = source[1 + i / 2];
                weights[i] = (byte)((i & 1) == 0 ? pair >> 4 : pair & 0xF);
            }

            statistics?.Count(ZstdFeature.DirectHuffmanWeights);
        }
        else
        {
            size = 1 + header;
            if (header == 0) throw ZstdErrors.Corrupt("the compressed Huffman weights have a size of zero.");
            if (size > source.Length) throw ZstdErrors.Corrupt("the Huffman tree description is truncated.");
            weightCount = DecodeWeights(source.Slice(1, header), weights);
            statistics?.Count(ZstdFeature.FseHuffmanWeights);
        }

        Build(weights[..weightCount]);
        return size;
    }

    /// <summary>
    /// Decodes the Huffman-coded stream <paramref name="stream"/> into <paramref name="output"/> (section 4.2.2): the stream must be
    /// consumed exactly.
    /// </summary>
    public void DecodeStream(ReadOnlySpan<byte> stream, Span<byte> output)
    {
        var reader = new BackwardBitReader(stream, "Huffman literals");
        int maxBits = MaxBits;
        for (int i = 0; i < output.Length; i++)
        {
            uint index = reader.PeekBits(maxBits);
            int length = _length[index];
            if (length > reader.BitsRemaining) throw ZstdErrors.Corrupt("a Huffman literals stream ends before all its literals are decoded.");
            output[i] = _symbol[index];
            reader.Skip(length);
        }

        if (reader.BitsRemaining != 0) throw ZstdErrors.Corrupt("a Huffman literals stream has bits left after its last literal.");
    }

    /// <summary>
    /// Decodes FSE-compressed weights (section 4.2.1.2): two states share one table and take turns; decoding stops when a state update
    /// needs more bits than the stream has left, after the symbol of the other state.
    /// </summary>
    private int DecodeWeights(ReadOnlySpan<byte> source, Span<byte> weights)
    {
        Span<short> normalized = stackalloc short[ZstdTables.MaxHuffmanBits + 2];
        int used = FseDecodingTable.ReadDescription(source, normalized, ZstdTables.MaxHuffmanBits + 1,
            ZstdTables.MaxHuffmanWeightAccuracyLog, out int symbolCount, out int accuracyLog, "Huffman weights");
        if (used >= source.Length) throw ZstdErrors.Corrupt("the compressed Huffman weights have no bitstream.");
        var table = _weightTable;
        table.Build(normalized[..symbolCount], accuracyLog);

        var reader = new BackwardBitReader(source[used..], "Huffman weights");
        int state1 = (int)reader.ReadBits(accuracyLog);
        int state2 = (int)reader.ReadBits(accuracyLog);
        if (reader.IsOverflowed) throw ZstdErrors.Corrupt("the Huffman weights bitstream is too short.");

        int count = 0;
        while (true)
        {
            AddWeight(weights, ref count, table.Symbol[state1]);
            state1 = table.Baseline[state1] + (int)reader.ReadBits(table.NumberOfBits[state1]);
            if (reader.IsOverflowed)
            {
                AddWeight(weights, ref count, table.Symbol[state2]);
                break;
            }

            AddWeight(weights, ref count, table.Symbol[state2]);
            state2 = table.Baseline[state2] + (int)reader.ReadBits(table.NumberOfBits[state2]);
            if (reader.IsOverflowed)
            {
                AddWeight(weights, ref count, table.Symbol[state1]);
                break;
            }
        }

        return count;
    }

    /// <summary>Appends a weight; at most 255 are described (the weight of the last symbol is implied).</summary>
    private static void AddWeight(Span<byte> weights, ref int count, byte weight)
    {
        if (count >= 255) throw ZstdErrors.Corrupt("the Huffman tree description has more than 255 weights.");
        weights[count++] = weight;
    }

    /// <summary>
    /// Completes the weights with the implied weight of the last symbol and fills the table (section 4.2.1.3): codes are given in
    /// order of increasing weight, symbols of the same weight in their natural order.
    /// </summary>
    private void Build(ReadOnlySpan<byte> weights)
    {
        uint total = 0;
        foreach (byte weight in weights)
        {
            if (weight > ZstdTables.MaxHuffmanBits)
                throw ZstdErrors.Corrupt($"a Huffman weight of {weight} is more than the maximum of {ZstdTables.MaxHuffmanBits}.");
            if (weight > 0) total += 1u << (weight - 1);
        }

        if (total == 0) throw ZstdErrors.Corrupt("all the Huffman weights are zero.");
        int maxBits = BitOperations.Log2(total) + 1;
        if (maxBits > ZstdTables.MaxHuffmanBits)
            throw ZstdErrors.Corrupt($"the Huffman codes are longer than {ZstdTables.MaxHuffmanBits} bits.");
        uint rest = (1u << maxBits) - total;
        if (!BitOperations.IsPow2(rest)) throw ZstdErrors.Corrupt("the Huffman weights do not describe a complete prefix code.");

        int symbolCount = weights.Length + 1;
        Span<byte> all = stackalloc byte[symbolCount];
        weights.CopyTo(all);
        all[^1] = (byte)(BitOperations.Log2(rest) + 1);

        int weightOne = 0;
        foreach (byte weight in all)
        {
            if (weight == 1) weightOne++;
        }

        if (weightOne < 2 || (weightOne & 1) != 0)
            throw ZstdErrors.Corrupt("the Huffman weights do not describe a valid prefix code (the longest codes must come in pairs).");

        int position = 0;
        for (int weight = 1; weight <= maxBits; weight++)
        {
            int length = maxBits + 1 - weight;
            int span = 1 << (weight - 1);
            for (int symbol = 0; symbol < symbolCount; symbol++)
            {
                if (all[symbol] != weight) continue;
                _symbol.AsSpan(position, span).Fill((byte)symbol);
                _length.AsSpan(position, span).Fill((byte)length);
                position += span;
            }
        }

        MaxBits = maxBits;
    }
}
