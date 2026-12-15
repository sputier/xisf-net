namespace Eleris.XisfNet.Compression;

/// <summary>
/// The three repeat offsets of the Zstandard format (RFC 8878, section 3.1.1.5), as the decoder will see them: the encoder updates
/// them exactly like the decoder does, so that it can choose the repeat codes.
/// </summary>
internal struct RepeatOffsets
{
    public int Offset1;
    public int Offset2;
    public int Offset3;

    /// <summary>The starting values of a frame.</summary>
    public static RepeatOffsets Initial => new() { Offset1 = 1, Offset2 = 4, Offset3 = 8 };

    /// <summary>
    /// The offset value (1 to 3 for a repeat offset, offset + 3 otherwise) that makes the decoder use <paramref name="offset"/> for a
    /// sequence with <paramref name="literalLength"/> literals, and the update of the repeat offsets that goes with it.
    /// </summary>
    public uint Encode(int literalLength, int offset)
    {
        if (literalLength > 0)
        {
            if (offset == Offset1) return 1;
            if (offset == Offset2)
            {
                (Offset1, Offset2) = (Offset2, Offset1);
                return 2;
            }

            if (offset == Offset3)
            {
                (Offset1, Offset2, Offset3) = (Offset3, Offset1, Offset2);
                return 3;
            }
        }
        else
        {
            if (offset == Offset2)
            {
                (Offset1, Offset2) = (Offset2, Offset1);
                return 1;
            }

            if (offset == Offset3)
            {
                (Offset1, Offset2, Offset3) = (Offset3, Offset1, Offset2);
                return 2;
            }

            if (offset == Offset1 - 1)
            {
                (Offset1, Offset2, Offset3) = (offset, Offset1, Offset2);
                return 3;
            }
        }

        (Offset1, Offset2, Offset3) = (offset, Offset1, Offset2);
        return (uint)offset + 3;
    }
}

/// <summary>The sequences and literals of one block, as found by <see cref="ZstdMatchFinder"/>.</summary>
internal sealed class ZstdSequences
{
    /// <summary>Room for the sequences and literals of blocks of up to <paramref name="maxBlockSize"/> bytes.</summary>
    public ZstdSequences(int maxBlockSize)
    {
        int maxSequences = maxBlockSize / ZstdMatchFinder.MinMatch + 1;
        LiteralLengths = new int[maxSequences];
        MatchLengths = new int[maxSequences];
        OffsetValues = new uint[maxSequences];
        Literals = new byte[maxBlockSize];
    }

    /// <summary>The literals that precede each match.</summary>
    public readonly int[] LiteralLengths;

    /// <summary>The length of each match.</summary>
    public readonly int[] MatchLengths;

    /// <summary>The offset value of each match (repeat code or offset + 3).</summary>
    public readonly uint[] OffsetValues;

    /// <summary>All the literals of the block, in order, the last literals (after the last match) included.</summary>
    public readonly byte[] Literals;

    /// <summary>The number of sequences.</summary>
    public int Count;

    /// <summary>The number of literals.</summary>
    public int LiteralCount;

    public void Clear()
    {
        Count = 0;
        LiteralCount = 0;
    }

    public void Add(ReadOnlySpan<byte> literals, int matchLength, uint offsetValue)
    {
        AddLiterals(literals);
        LiteralLengths[Count] = literals.Length;
        MatchLengths[Count] = matchLength;
        OffsetValues[Count] = offsetValue;
        Count++;
    }

    public void AddLiterals(ReadOnlySpan<byte> literals)
    {
        literals.CopyTo(Literals.AsSpan(LiteralCount));
        LiteralCount += literals.Length;
    }
}
