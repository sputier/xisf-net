using System.Numerics;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// An FSE decoding table (RFC 8878, section 4.1): for each state, the symbol it decodes and how to reach the next state (read
/// <see cref="NumberOfBits"/> bits and add them to <see cref="Baseline"/>).
/// </summary>
internal sealed class FseDecodingTable
{
    /// <summary>The symbol of each state.</summary>
    public readonly byte[] Symbol;

    /// <summary>The number of bits to read to reach the next state.</summary>
    public readonly byte[] NumberOfBits;

    /// <summary>The value the read bits are added to, to get the next state.</summary>
    public readonly ushort[] Baseline;

    /// <summary>Creates a table that can hold up to <c>1 &lt;&lt; maxAccuracyLog</c> states.</summary>
    public FseDecodingTable(int maxAccuracyLog)
    {
        int size = 1 << maxAccuracyLog;
        Symbol = new byte[size];
        NumberOfBits = new byte[size];
        Baseline = new ushort[size];
    }

    /// <summary>The accuracy log of the table now held (0 for a single symbol repeated, see <see cref="BuildRle"/>).</summary>
    public int AccuracyLog { get; private set; }

    /// <summary>Creates a table from a predefined distribution.</summary>
    public static FseDecodingTable FromDistribution(ReadOnlySpan<short> normalized, int accuracyLog)
    {
        var table = new FseDecodingTable(accuracyLog);
        table.Build(normalized, accuracyLog);
        return table;
    }

    /// <summary>A table whose only state decodes <paramref name="symbol"/> and reads no bit (RLE mode).</summary>
    public void BuildRle(byte symbol)
    {
        AccuracyLog = 0;
        Symbol[0] = symbol;
        NumberOfBits[0] = 0;
        Baseline[0] = 0;
    }

    /// <summary>
    /// Builds the table of a normalized distribution (section 4.1.1): "less than 1" symbols (-1) take the last cells, the others are
    /// spread over the table, then each state gets its number of bits and baseline.
    /// </summary>
    public void Build(ReadOnlySpan<short> normalized, int accuracyLog)
    {
        int size = 1 << accuracyLog;
        int total = 0;
        foreach (short count in normalized) total += count < 0 ? 1 : count;
        if (total != size) throw ZstdErrors.Corrupt("the probabilities of an FSE table do not add up to its size.");

        Span<ushort> next = stackalloc ushort[256];
        int highThreshold = size - 1;
        for (int s = 0; s < normalized.Length; s++)
        {
            if (normalized[s] == -1)
            {
                Symbol[highThreshold--] = (byte)s;
                next[s] = 1;
            }
            else
            {
                next[s] = (ushort)normalized[s];
            }
        }

        int step = (size >> 1) + (size >> 3) + 3;
        int mask = size - 1;
        int position = 0;
        for (int s = 0; s < normalized.Length; s++)
        {
            for (int i = 0; i < normalized[s]; i++)
            {
                Symbol[position] = (byte)s;
                do position = (position + step) & mask;
                while (position > highThreshold);
            }
        }

        if (position != 0) throw ZstdErrors.Corrupt("the cells of an FSE table could not be spread.");

        for (int state = 0; state < size; state++)
        {
            int nextState = next[Symbol[state]]++;
            int bits = accuracyLog - BitOperations.Log2((uint)nextState);
            NumberOfBits[state] = (byte)bits;
            Baseline[state] = (ushort)((nextState << bits) - size);
        }

        AccuracyLog = accuracyLog;
    }

    /// <summary>
    /// Reads an FSE table description (section 4.1.1) into <paramref name="normalized"/> and returns its size in bytes.
    /// </summary>
    /// <param name="source">The description, possibly followed by other data.</param>
    /// <param name="normalized">Receives the probability of each symbol; at least <paramref name="maxSymbol"/> + 1 values.</param>
    /// <param name="maxSymbol">The largest symbol of the context.</param>
    /// <param name="maxAccuracyLog">The largest accuracy log of the context.</param>
    /// <param name="symbolCount">The number of symbols described (the last one has a probability other than zero).</param>
    /// <param name="accuracyLog">The accuracy log of the table.</param>
    /// <param name="what">The name of the table, for the error messages.</param>
    public static int ReadDescription(ReadOnlySpan<byte> source, Span<short> normalized, int maxSymbol, int maxAccuracyLog,
        out int symbolCount, out int accuracyLog, string what)
    {
        if (source.IsEmpty) throw ZstdErrors.Corrupt($"the {what} table description is missing.");
        long totalBits = 8L * source.Length;
        accuracyLog = (source[0] & 0xF) + 5;
        if (accuracyLog > maxAccuracyLog)
            throw ZstdErrors.Corrupt($"the {what} table has an accuracy log of {accuracyLog}, more than the maximum of {maxAccuracyLog}.");

        long position = 4;
        int remaining = (1 << accuracyLog) + 1;
        int threshold = 1 << accuracyLog;
        int bitCount = accuracyLog + 1;
        int symbol = 0;
        bool previousWasZero = false;
        while (remaining > 1 && symbol <= maxSymbol)
        {
            if (previousWasZero)
            {
                int zeroRunEnd = symbol;
                while (true)
                {
                    uint flag = Peek(source, position) & 3;
                    position += 2;
                    zeroRunEnd += (int)flag;
                    if (flag != 3) break;
                    if (zeroRunEnd > maxSymbol || position > totalBits) break;
                }

                if (zeroRunEnd > maxSymbol)
                    throw ZstdErrors.Corrupt($"the {what} table describes symbols beyond the largest one ({maxSymbol}).");
                while (symbol < zeroRunEnd) normalized[symbol++] = 0;
            }

            uint bits = Peek(source, position);
            int max = (2 * threshold - 1) - remaining;
            int count;
            if ((bits & (uint)(threshold - 1)) < (uint)max)
            {
                count = (int)(bits & (uint)(threshold - 1));
                position += bitCount - 1;
            }
            else
            {
                count = (int)(bits & (uint)(2 * threshold - 1));
                if (count >= threshold) count -= max;
                position += bitCount;
            }

            count--;   // the value 0 stands for the probability "less than 1" (-1)
            remaining -= count < 0 ? -count : count;
            normalized[symbol++] = (short)count;
            previousWasZero = count == 0;
            while (remaining < threshold)
            {
                bitCount--;
                threshold >>= 1;
            }

            if (position > totalBits) throw ZstdErrors.Corrupt($"the {what} table description is truncated.");
        }

        if (remaining != 1) throw ZstdErrors.Corrupt($"the probabilities of the {what} table do not add up to {1 << accuracyLog}.");
        symbolCount = symbol;
        return (int)((position + 7) >> 3);
    }

    /// <summary>32 bits from bit <paramref name="position"/>, little-endian, the bits past the end being zero.</summary>
    private static uint Peek(ReadOnlySpan<byte> source, long position)
    {
        int index = (int)(position >> 3);
        ulong value = 0;
        for (int i = Math.Min(index + 4, source.Length - 1); i >= index; i--) value = (value << 8) | source[i];
        return (uint)(value >> (int)(position & 7));
    }
}
