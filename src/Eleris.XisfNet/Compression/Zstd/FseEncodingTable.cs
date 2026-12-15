using System.Numerics;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// An FSE encoding table: the mirror of <see cref="FseDecodingTable"/> for the same normalized distribution. Symbols are encoded in
/// the reverse order of decoding; each one writes the bits the decoder reads to go from its state to the state of the next symbol.
/// </summary>
internal sealed class FseEncodingTable
{
    private readonly ushort[] _stateTable;
    private readonly int[] _deltaFindState;
    private readonly uint[] _deltaNumberOfBits;

    private FseEncodingTable(int accuracyLog, int symbolCount)
    {
        AccuracyLog = accuracyLog;
        _stateTable = new ushort[1 << accuracyLog];
        _deltaFindState = new int[symbolCount];
        _deltaNumberOfBits = new uint[symbolCount];
    }

    /// <summary>The accuracy log of the table.</summary>
    public int AccuracyLog { get; }

    /// <summary>Builds the table of a normalized distribution (probabilities adding up to <c>1 &lt;&lt; accuracyLog</c>, -1 for "less than 1").</summary>
    public static FseEncodingTable Build(ReadOnlySpan<short> normalized, int accuracyLog)
    {
        int size = 1 << accuracyLog;
        var table = new FseEncodingTable(accuracyLog, normalized.Length);
        Span<byte> cellSymbol = stackalloc byte[size];
        Span<int> cumulative = stackalloc int[normalized.Length + 1];
        int highThreshold = size - 1;
        for (int s = 0; s < normalized.Length; s++)
        {
            if (normalized[s] == -1)
            {
                cumulative[s + 1] = cumulative[s] + 1;
                cellSymbol[highThreshold--] = (byte)s;
            }
            else
            {
                cumulative[s + 1] = cumulative[s] + normalized[s];
            }
        }

        int step = (size >> 1) + (size >> 3) + 3;
        int mask = size - 1;
        int position = 0;
        for (int s = 0; s < normalized.Length; s++)
        {
            for (int i = 0; i < normalized[s]; i++)
            {
                cellSymbol[position] = (byte)s;
                do position = (position + step) & mask;
                while (position > highThreshold);
            }
        }

        for (int cell = 0; cell < size; cell++) table._stateTable[cumulative[cellSymbol[cell]]++] = (ushort)(size + cell);

        int total = 0;
        for (int s = 0; s < normalized.Length; s++)
        {
            int count = normalized[s];
            switch (count)
            {
                case 0:
                    table._deltaNumberOfBits[s] = (uint)(((accuracyLog + 1) << 16) - size);
                    break;
                case -1:
                case 1:
                    table._deltaNumberOfBits[s] = (uint)((accuracyLog << 16) - size);
                    table._deltaFindState[s] = total - 1;
                    total++;
                    break;
                default:
                    int maxBitsOut = accuracyLog - BitOperations.Log2((uint)(count - 1));
                    int minStatePlus = count << maxBitsOut;
                    table._deltaNumberOfBits[s] = (uint)((maxBitsOut << 16) - minStatePlus);
                    table._deltaFindState[s] = total - count;
                    total += count;
                    break;
            }
        }

        return table;
    }

    /// <summary>The first state, for the last symbol to encode (it writes no bits).</summary>
    public uint InitialState(int symbol)
    {
        uint delta = _deltaNumberOfBits[symbol];
        int bits = (int)((delta + (1u << 15)) >> 16);
        uint value = ((uint)bits << 16) - delta;
        return _stateTable[(int)(value >> bits) + _deltaFindState[symbol]];
    }

    /// <summary>Encodes <paramref name="symbol"/>: writes the bits of the current state and moves to the state of the symbol.</summary>
    public void Encode(ref ForwardBitWriter writer, ref uint state, int symbol)
    {
        int bits = (int)((state + _deltaNumberOfBits[symbol]) >> 16);
        writer.AddBits(state, bits);
        state = _stateTable[(int)(state >> bits) + _deltaFindState[symbol]];
    }

    /// <summary>Writes the final state, which the decoder reads first.</summary>
    public void Flush(ref ForwardBitWriter writer, uint state) => writer.AddBits(state, AccuracyLog);

    /// <summary>
    /// The accuracy log for <paramref name="total"/> symbols whose largest value is <paramref name="maxSymbol"/>: small inputs get small
    /// tables, but every present symbol must still have a cell.
    /// </summary>
    public static int OptimalAccuracyLog(int maxAccuracyLog, int total, int maxSymbol)
    {
        int maxBitsSource = BitOperations.Log2((uint)Math.Max(total - 1, 1)) - 2;
        int minBits = Math.Min(BitOperations.Log2((uint)total) + 1, BitOperations.Log2((uint)Math.Max(maxSymbol, 1)) + 2);
        int log = maxAccuracyLog;
        if (maxBitsSource < log) log = maxBitsSource;
        if (minBits > log) log = minBits;
        return Math.Clamp(log, 5, maxAccuracyLog);
    }

    /// <summary>
    /// Scales the counts of <paramref name="counts"/> to probabilities adding up to <c>1 &lt;&lt; accuracyLog</c>, every present symbol
    /// keeping at least 1.
    /// </summary>
    public static short[] Normalize(ReadOnlySpan<int> counts, int total, int accuracyLog)
    {
        int size = 1 << accuracyLog;
        var normalized = new short[counts.Length];
        int sum = 0;
        int largest = 0;
        for (int s = 0; s < counts.Length; s++)
        {
            if (counts[s] == 0) continue;
            int n = (int)Math.Max(1, ((long)counts[s] * size + total / 2) / total);
            normalized[s] = (short)n;
            sum += n;
            if (counts[s] > counts[largest]) largest = s;
        }

        if (sum < size)
        {
            normalized[largest] += (short)(size - sum);
            return normalized;
        }

        while (sum > size)
        {
            int biggest = 0;
            for (int s = 1; s < normalized.Length; s++)
            {
                if (normalized[s] > normalized[biggest]) biggest = s;
            }

            int take = Math.Min(sum - size, normalized[biggest] - 1);
            normalized[biggest] -= (short)take;
            sum -= take;
        }

        return normalized;
    }

    /// <summary>Writes the table description of a normalized distribution (section 4.1.1) and returns its size in bytes.</summary>
    public static int WriteDescription(ReadOnlySpan<short> normalized, int accuracyLog, Span<byte> destination)
    {
        int symbolCount = normalized.Length;
        while (symbolCount > 0 && normalized[symbolCount - 1] == 0) symbolCount--;

        var writer = new ForwardBitWriter(destination);
        writer.AddBits((ulong)(accuracyLog - 5), 4);
        int remaining = (1 << accuracyLog) + 1;
        int threshold = 1 << accuracyLog;
        int bitCount = accuracyLog + 1;
        int symbol = 0;
        bool previousWasZero = false;
        while (symbol < symbolCount && remaining > 1)
        {
            if (previousWasZero)
            {
                int start = symbol;
                while (normalized[symbol] == 0) symbol++;
                while (symbol >= start + 3)
                {
                    start += 3;
                    writer.AddBits(3, 2);
                }

                writer.AddBits((ulong)(symbol - start), 2);
            }

            int count = normalized[symbol++];
            int max = (2 * threshold - 1) - remaining;
            remaining -= count < 0 ? -count : count;
            count++;
            if (count >= threshold) count += max;
            writer.AddBits((ulong)count, bitCount - (count < max ? 1 : 0));
            previousWasZero = count == 1;
            while (remaining < threshold)
            {
                bitCount--;
                threshold >>= 1;
            }
        }

        return writer.FlushPadded();
    }
}
