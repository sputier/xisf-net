namespace Eleris.XisfNet.Compression;

/// <summary>Writes the sequences of an LZ4 block, shared by the fast and the high compression encoders.</summary>
internal static class Lz4Sequences
{
    /// <summary>The shortest match the format can express.</summary>
    public const int MinMatch = 4;

    /// <summary>The last bytes of a block are always literals.</summary>
    public const int LastLiterals = 5;

    /// <summary>The last match must start at least this many bytes before the end of the block.</summary>
    public const int MatchFindLimit = 12;

    /// <summary>The farthest back a match can point.</summary>
    public const int MaxOffset = 65535;

    /// <summary>Writes a sequence: literals followed by a match. Returns the new write position.</summary>
    public static int WriteSequence(Span<byte> destination, int position, ReadOnlySpan<byte> literals, int offset, int matchLength)
    {
        int tokenPosition = position++;
        int matchField = matchLength - MinMatch;
        destination[tokenPosition] = (byte)((Math.Min(literals.Length, 15) << 4) | Math.Min(matchField, 15));
        if (literals.Length >= 15) position = WriteLength(destination, position, literals.Length - 15);
        literals.CopyTo(destination[position..]);
        position += literals.Length;
        destination[position++] = (byte)offset;
        destination[position++] = (byte)(offset >> 8);
        if (matchField >= 15) position = WriteLength(destination, position, matchField - 15);
        return position;
    }

    /// <summary>Writes the last sequence, which holds only literals. Returns the new write position.</summary>
    public static int WriteLastLiterals(Span<byte> destination, int position, ReadOnlySpan<byte> literals)
    {
        destination[position++] = (byte)(Math.Min(literals.Length, 15) << 4);
        if (literals.Length >= 15) position = WriteLength(destination, position, literals.Length - 15);
        literals.CopyTo(destination[position..]);
        return position + literals.Length;
    }

    private static int WriteLength(Span<byte> destination, int position, int remaining)
    {
        while (remaining >= 255)
        {
            destination[position++] = 255;
            remaining -= 255;
        }
        destination[position++] = (byte)remaining;
        return position;
    }
}
