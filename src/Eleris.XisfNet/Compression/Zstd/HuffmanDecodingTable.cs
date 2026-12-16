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
        CheckTable();
        var reader = new BackwardBitReader(stream, "Huffman literals");
        int i = DecodeFast(stream, output, reader.BitsRemaining, MaxBits, out long consumed);
        Finish(ref reader, consumed, output, i);
    }

    /// <summary>
    /// Decodes the four streams of a literals section (section 3.1.1.3.1.6), each exactly consumed. The streams are decoded together
    /// while they all have 64 bits left: the four decoders are independent, so the processor overlaps their work.
    /// </summary>
    public void DecodeFourStreams(ReadOnlySpan<byte> stream0, ReadOnlySpan<byte> stream1, ReadOnlySpan<byte> stream2, ReadOnlySpan<byte> stream3,
        Span<byte> output0, Span<byte> output1, Span<byte> output2, Span<byte> output3)
    {
        CheckTable();
        var reader0 = new BackwardBitReader(stream0, "Huffman literals");
        var reader1 = new BackwardBitReader(stream1, "Huffman literals");
        var reader2 = new BackwardBitReader(stream2, "Huffman literals");
        var reader3 = new BackwardBitReader(stream3, "Huffman literals");
        long start0 = reader0.BitsRemaining, start1 = reader1.BitsRemaining, start2 = reader2.BitsRemaining, start3 = reader3.BitsRemaining;
        long position0 = start0, position1 = start1, position2 = start2, position3 = start3;
        int count = Math.Min(Math.Min(output0.Length, output1.Length), Math.Min(output2.Length, output3.Length));
        ref ushort entries = ref MemoryMarshal.GetArrayDataReference(_entries);
        ref byte data0 = ref MemoryMarshal.GetReference(stream0);
        ref byte data1 = ref MemoryMarshal.GetReference(stream1);
        ref byte data2 = ref MemoryMarshal.GetReference(stream2);
        ref byte data3 = ref MemoryMarshal.GetReference(stream3);
        int shift = 64 - MaxBits;
        int i = 0;
        // As in DecodeFast: with 64 bits left in each stream, one load gives at least 57 bits, enough for 5 codes of at most 11 bits.
        while (position0 >= 64 && position1 >= 64 && position2 >= 64 && position3 >= 64 && count - i >= PerLoad)
        {
            ulong bits0 = Window(ref data0, position0), bits1 = Window(ref data1, position1);
            ulong bits2 = Window(ref data2, position2), bits3 = Window(ref data3, position3);
            for (int k = 0; k < PerLoad; k++)
            {
                // Each index has MaxBits bits: inside the table of 1 << MaxHuffmanBits entries.
                int entry0 = Unsafe.Add(ref entries, (nint)(bits0 >> shift));
                int entry1 = Unsafe.Add(ref entries, (nint)(bits1 >> shift));
                int entry2 = Unsafe.Add(ref entries, (nint)(bits2 >> shift));
                int entry3 = Unsafe.Add(ref entries, (nint)(bits3 >> shift));
                output0[i + k] = (byte)entry0;
                output1[i + k] = (byte)entry1;
                output2[i + k] = (byte)entry2;
                output3[i + k] = (byte)entry3;
                bits0 <<= entry0 >> 8;
                bits1 <<= entry1 >> 8;
                bits2 <<= entry2 >> 8;
                bits3 <<= entry3 >> 8;
                position0 -= entry0 >> 8;
                position1 -= entry1 >> 8;
                position2 -= entry2 >> 8;
                position3 -= entry3 >> 8;
            }
            i += PerLoad;
        }

        // Each stream goes on alone, then ends with the checks.
        int done0 = i + DecodeFast(stream0, output0[i..], position0, MaxBits, out long more0);
        int done1 = i + DecodeFast(stream1, output1[i..], position1, MaxBits, out long more1);
        int done2 = i + DecodeFast(stream2, output2[i..], position2, MaxBits, out long more2);
        int done3 = i + DecodeFast(stream3, output3[i..], position3, MaxBits, out long more3);
        Finish(ref reader0, start0 - position0 + more0, output0, done0);
        Finish(ref reader1, start1 - position1 + more1, output1, done1);
        Finish(ref reader2, start2 - position2 + more2, output2, done2);
        Finish(ref reader3, start3 - position3 + more3, output3, done3);
    }

    /// <summary>
    /// Decodes the literals <c>[start, output.Length)</c> of a stream whose first <paramref name="consumed"/> bits were read by a fast
    /// loop, checking that the stream holds them, and checks that the stream is consumed exactly.
    /// </summary>
    private void Finish(ref BackwardBitReader reader, long consumed, Span<byte> output, int start)
    {
        reader.Skip((int)consumed);
        int maxBits = MaxBits;
        for (int i = start; i < output.Length; i++)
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
    /// The fast loops index the table with the next <see cref="MaxBits"/> bits without a bounds check: a table must have been built
    /// (1 to 11 bits). The decoder never decodes without one; this guards the unsafe indexing against a future caller that would.
    /// </summary>
    private void CheckTable()
    {
        if ((uint)(MaxBits - 1) >= ZstdTables.MaxHuffmanBits) throw ZstdErrors.Corrupt("Huffman literals are decoded without a Huffman table.");
    }

    /// <summary>The literals decoded per load of 8 bytes by the fast loops.</summary>
    private const int PerLoad = 5;

    /// <summary>
    /// The bits not read yet below <paramref name="position"/>, at the top of a 64-bit word (57 to 64 of them are valid). The 8 bytes at
    /// q = ceil(position / 8) - 8 hold bits [8q, 8q + 64) of the stream: q is not negative since position is at least 64,
    /// and q + 8 does not exceed the length since position is below 8 * length (the invariants of the callers).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Window(ref byte data, long position)
    {
        int q = (int)((position + 7) >> 3) - 8;
        ulong word = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref data, q));
        if (!BitConverter.IsLittleEndian) word = BinaryPrimitives.ReverseEndianness(word);
        return word << (int)(64 - (position - 8L * q));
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
        long start = position;
        int i = 0;
        ref ushort entries = ref MemoryMarshal.GetArrayDataReference(_entries);
        ref byte data = ref MemoryMarshal.GetReference(stream);
        int shift = 64 - maxBits;
        while (position >= 64 && output.Length - i >= PerLoad)
        {
            ulong bits = Window(ref data, position);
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
