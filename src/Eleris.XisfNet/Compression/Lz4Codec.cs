using System.Buffers.Binary;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// The LZ4 block format as stored by XISF: raw blocks without a frame, whose uncompressed size is known from the XISF header.
/// Blocks written here can be read by any LZ4 block decoder.
/// </summary>
internal static class Lz4Codec
{
    private const int HashBits = 12;

    /// <summary>The step of the search grows by one byte every <c>1 &lt;&lt; SkipTrigger</c> failed searches.</summary>
    private const int SkipTrigger = 6;

    /// <summary>The largest compressed size a block of <paramref name="inputLength"/> bytes can reach, whatever the data.</summary>
    /// <param name="inputLength">The uncompressed size in bytes.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="inputLength"/> is negative or too large to be compressed.</exception>
    public static int MaxCompressedLength(int inputLength)
    {
        if (inputLength < 0 || inputLength > 0x7E000000)
            throw new ArgumentOutOfRangeException(nameof(inputLength), inputLength, "The input length must be between 0 and 2,113,929,216 bytes.");
        return inputLength + inputLength / 255 + 16;
    }

    /// <summary>Decodes an LZ4 block whose uncompressed size is known.</summary>
    /// <param name="source">The compressed block.</param>
    /// <param name="destination">Receives the uncompressed bytes; its length must be exactly the uncompressed size.</param>
    /// <returns>The number of bytes written, which is always <c>destination.Length</c>.</returns>
    /// <exception cref="XisfCompressionException">The block is malformed or does not decode to exactly <c>destination.Length</c> bytes.</exception>
    /// <exception cref="ArgumentException">The buffers overlap.</exception>
    public static int Decompress(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (source.Overlaps(destination)) throw new ArgumentException("The source and the destination must not overlap.", nameof(destination));
        int read = 0;
        int written = 0;
        if (source.Length == 0) throw new XisfCompressionException("The LZ4 block is empty; even an empty input needs a final token.");
        while (true)
        {
            int token = source[read++];

            int literalLength = token >> 4;
            // Fast path, without the checks below: at most 14 literals with 16 bytes left to read and to write are inside both buffers,
            // and LzCopy copies them in one chunk.
            if (literalLength == 15 || source.Length - read < 16 || destination.Length - written < 16)
            {
                if (literalLength == 15) literalLength = ReadLength(source, ref read, literalLength, destination.Length - written, "literal");
                if (literalLength > source.Length - read) throw new XisfCompressionException($"The LZ4 block is truncated: {literalLength} literal bytes announced at offset {read}, {source.Length - read} left.");
                if (literalLength > destination.Length - written) throw new XisfCompressionException($"The LZ4 block decodes to more than the expected {destination.Length} bytes (literals).");
            }
            LzCopy.Literals(source, read, destination, written, literalLength);
            read += literalLength;
            written += literalLength;

            // The last sequence holds only literals: the block ends right after them.
            if (read == source.Length) break;

            if (source.Length - read < 2) throw new XisfCompressionException("The LZ4 block is truncated in a match offset.");
            int offset = source[read] | (source[read + 1] << 8);
            read += 2;
            if (offset == 0) throw new XisfCompressionException($"Invalid LZ4 match offset 0 at input offset {read - 2}.");
            if (offset > written) throw new XisfCompressionException($"Invalid LZ4 match offset {offset}: it points {offset - written} bytes before the start of the output.");

            int matchLength = token & 15;
            if (matchLength == 15) matchLength = ReadLength(source, ref read, matchLength, destination.Length - written, "match");
            matchLength += Lz4Sequences.MinMatch;
            if (matchLength > destination.Length - written) throw new XisfCompressionException($"The LZ4 block decodes to more than the expected {destination.Length} bytes (match).");
            LzCopy.Match(destination, written, offset, matchLength);
            written += matchLength;
            // Lenient: a block that ends right after a match is accepted when it fills the output.
            if (read == source.Length) break;
        }
        if (written != destination.Length) throw new XisfCompressionException($"The LZ4 block decodes to {written} bytes, {destination.Length} expected.");
        return written;
    }

    /// <summary>Reads the extra length bytes of a literal or match length field.</summary>
    /// <param name="source">The compressed block.</param>
    /// <param name="read">The read position, moved past the length bytes.</param>
    /// <param name="length">The value of the 4-bit field.</param>
    /// <param name="room">The output room left; a length beyond it is rejected right away, which also prevents any overflow.</param>
    /// <param name="kind">What the length is for, used in messages.</param>
    private static int ReadLength(ReadOnlySpan<byte> source, ref int read, int length, int room, string kind)
    {
        long total = length;
        byte value;
        do
        {
            if (read >= source.Length) throw new XisfCompressionException($"The LZ4 block is truncated in a {kind} length.");
            value = source[read++];
            total += value;
            // A match length is at least 4 more than its field, so the room check is conservative by at most 4 bytes: the caller checks exactly.
            if (total > room + (long)Lz4Sequences.MinMatch) throw new XisfCompressionException($"The LZ4 block decodes to more than the expected size ({kind} length {total}).");
        }
        while (value == 255);
        return (int)total;
    }

    /// <summary>Compresses a block with a fast single-probe hash search.</summary>
    /// <param name="source">The bytes to compress.</param>
    /// <param name="destination">Receives the block; it must hold at least <see cref="MaxCompressedLength"/> bytes.</param>
    /// <returns>The size of the compressed block.</returns>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is too small or overlaps <paramref name="source"/>.</exception>
    public static int Compress(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        CheckBuffers(source, destination);
        int length = source.Length;
        int matchLimit = length - Lz4Sequences.MatchFindLimit;
        int extendLimit = length - Lz4Sequences.LastLiterals;
        Span<int> table = stackalloc int[1 << HashBits];
        table.Fill(-1);

        int anchor = 0;
        int written = 0;
        int ip = 0;
        int searches = 1 << SkipTrigger;
        while (ip <= matchLimit)
        {
            // ip <= length - 12, so 4 bytes are readable at ip; a candidate is an earlier position, readable as well.
            uint sequence = LzMatch.ReadUInt32(source, ip);
            int slot = Hash(sequence);
            int candidate = table[slot];
            table[slot] = ip;
            if (candidate < 0 || ip - candidate > Lz4Sequences.MaxOffset || LzMatch.ReadUInt32(source, candidate) != sequence)
            {
                // Accelerate through data that does not compress, as the reference encoder does: one more byte of step every
                // 64 failed searches since the last match.
                ip += searches++ >> SkipTrigger;
                continue;
            }
            searches = 1 << SkipTrigger;
            int start = ip;
            while (start > anchor && candidate > 0 && source[start - 1] == source[candidate - 1])
            {
                start--;
                candidate--;
            }
            int matchLength = Lz4Sequences.MinMatch + (ip - start)
                + LzMatch.Count(source, ip + Lz4Sequences.MinMatch, candidate + (ip - start) + Lz4Sequences.MinMatch, extendLimit - ip - Lz4Sequences.MinMatch);
            written = Lz4Sequences.WriteSequence(destination, written, source[anchor..start], start - candidate, matchLength);
            ip = start + matchLength;
            anchor = ip;
            if (ip - 2 >= 0 && ip - 2 <= matchLimit) table[Hash(LzMatch.ReadUInt32(source, ip - 2))] = ip - 2;
        }
        return Lz4Sequences.WriteLastLiterals(destination, written, source[anchor..]);
    }

    /// <summary>Compresses a block with the high compression encoder.</summary>
    /// <param name="source">The bytes to compress.</param>
    /// <param name="destination">Receives the block; it must hold at least <see cref="MaxCompressedLength"/> bytes.</param>
    /// <param name="level">The level, <see cref="Lz4HighCompression.MinLevel"/> (fastest) to <see cref="Lz4HighCompression.MaxLevel"/> (smallest).</param>
    /// <returns>The size of the compressed block.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is out of range.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is too small or overlaps <paramref name="source"/>.</exception>
    public static int CompressHighCompression(ReadOnlySpan<byte> source, Span<byte> destination, int level)
    {
        if (level < Lz4HighCompression.MinLevel || level > Lz4HighCompression.MaxLevel)
            throw new ArgumentOutOfRangeException(nameof(level), level, $"The LZ4HC level must be between {Lz4HighCompression.MinLevel} and {Lz4HighCompression.MaxLevel}.");
        CheckBuffers(source, destination);
        return Lz4HighCompression.Compress(source, destination, level);
    }

    private static void CheckBuffers(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        int required = MaxCompressedLength(source.Length);
        if (destination.Length < required)
            throw new ArgumentException($"The destination must hold at least {required} bytes (the worst case for {source.Length} input bytes), not {destination.Length}.", nameof(destination));
        if (source.Overlaps(destination)) throw new ArgumentException("The source and the destination must not overlap.", nameof(destination));
    }

    private static int Hash(uint sequence) => (int)((sequence * 2654435761u) >> (32 - HashBits));
}
