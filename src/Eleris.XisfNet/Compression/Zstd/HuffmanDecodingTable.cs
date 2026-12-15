using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// The Huffman table of Zstandard literals (RFC 8878, section 4.2): read from a tree description, then used to decode the
/// Huffman-coded streams. Indexed by the next <see cref="MaxBits"/> bits of a stream, it gives the symbol and the length of its code.
/// </summary>
internal sealed class HuffmanDecodingTable
{
    /// <summary>The symbol (low byte) and the length of its code (high byte) for each value of the next <see cref="MaxBits"/> bits.</summary>
    private readonly ushort[] _entries = new ushort[1 << ZstdTables.MaxHuffmanBits];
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
        int i = DecodeFast(stream, output, reader.BitsRemaining, maxBits, out long consumed);
        reader.Skip((int)consumed);
        for (; i < output.Length; i++)
        {
            uint index = reader.PeekBits(maxBits);
            int entry = _entries[index];
            int length = entry >> 8;
            if (length > reader.BitsRemaining) throw ZstdErrors.Corrupt("a Huffman literals stream ends before all its literals are decoded.");
            output[i] = (byte)entry;
            reader.Skip(length);
        }

        if (reader.BitsRemaining != 0) throw ZstdErrors.Corrupt("a Huffman literals stream has bits left after its last literal.");
    }

    /// <summary>
    /// Decodes the literals of a stream while at least 64 of its bits are left: one load of 8 bytes gives the next 57 bits at least,
    /// enough for 5 codes of at most 11 bits, so the loop needs no check per literal. Returns the number of literals decoded and
    /// the number of bits they took; <see cref="DecodeStream"/> decodes the rest with the checks.
    /// </summary>
    /// <param name="stream">The stream.</param>
    /// <param name="output">The literals to decode.</param>
    /// <param name="position">The bits not read yet: bits <c>[0, position)</c> of the stream, at most <c>8 * stream.Length - 1</c>.</param>
    /// <param name="maxBits">The length of the longest code, 1 to 11.</param>
    /// <param name="consumed">The number of bits read.</param>
    private int DecodeFast(ReadOnlySpan<byte> stream, Span<byte> output, long position, int maxBits, out long consumed)
    {
        const int PerLoad = 5;
        long start = position;
        int i = 0;
        ref ushort entries = ref MemoryMarshal.GetArrayDataReference(_entries);
        ref byte data = ref MemoryMarshal.GetReference(stream);
        int shift = 64 - maxBits;
        while (position >= 64 && output.Length - i >= PerLoad)
        {
            // The 8 bytes at q hold bits [8q, 8q + 64) of the stream. q >= 0 since position >= 64, and q + 8 <= stream.Length since
            // position < 8 * stream.Length. The bits not read below position number position - 8q, 57 to 64 of them.
            int q = (int)((position + 7) >> 3) - 8;
            ulong word = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref data, q));
            if (!BitConverter.IsLittleEndian) word = BinaryPrimitives.ReverseEndianness(word);
            ulong bits = word << (int)(64 - (position - 8L * q));
            for (int k = 0; k < PerLoad; k++)
            {
                // The index has maxBits bits: it is inside the table of 1 << MaxHuffmanBits entries.
                int entry = Unsafe.Add(ref entries, (nint)(bits >> shift));
                int length = entry >> 8;
                output[i + k] = (byte)entry;
                bits <<= length;
                position -= length;
            }
            i += PerLoad;
        }
        consumed = start - position;
        return i;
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
                _entries.AsSpan(position, span).Fill((ushort)(symbol | (length << 8)));
                position += span;
            }
        }

        MaxBits = maxBits;
    }
}
