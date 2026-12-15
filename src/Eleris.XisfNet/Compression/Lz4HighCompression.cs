using System.Buffers.Binary;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// The LZ4HC encoder: hash chains link the earlier positions that share a 4-byte prefix, and a deeper search finds longer matches.
/// The output is a plain LZ4 block, decodable by any LZ4 block decoder.
/// </summary>
internal static class Lz4HighCompression
{
    /// <summary>The fastest level.</summary>
    public const int MinLevel = 1;

    /// <summary>The level that searches the deepest.</summary>
    public const int MaxLevel = 12;

    /// <summary>The level used when none is chosen.</summary>
    public const int DefaultLevel = 9;

    private const int HashBits = 15;
    private const int WindowSize = 1 << 16;

    /// <summary>Compresses <paramref name="source"/>; the arguments were validated by <see cref="Lz4Codec"/>.</summary>
    public static int Compress(ReadOnlySpan<byte> source, Span<byte> destination, int level)
    {
        int length = source.Length;
        // Too short to hold a match: only the last literals, without paying for the hash tables.
        if (length <= Lz4Sequences.MatchFindLimit) return Lz4Sequences.WriteLastLiterals(destination, 0, source);
        var matcher = new Matcher(source, level);
        int matchLimit = length - Lz4Sequences.MatchFindLimit;
        bool lazy = level >= 4;

        int anchor = 0;
        int written = 0;
        int ip = 0;
        while (ip <= matchLimit)
        {
            if (!matcher.Find(ip, out int matchLength, out int offset))
            {
                ip++;
                continue;
            }
            // Lazy matching: a longer match starting one byte later is worth one more literal.
            while (lazy && ip + 1 <= matchLimit && matcher.Find(ip + 1, out int nextLength, out int nextOffset) && nextLength > matchLength)
            {
                ip++;
                matchLength = nextLength;
                offset = nextOffset;
            }
            written = Lz4Sequences.WriteSequence(destination, written, source[anchor..ip], offset, matchLength);
            ip += matchLength;
            anchor = ip;
        }
        return Lz4Sequences.WriteLastLiterals(destination, written, source[anchor..]);
    }

    private ref struct Matcher
    {
        private readonly ReadOnlySpan<byte> _source;
        private readonly int[] _heads;
        private readonly ushort[] _chain;
        private readonly int _maxAttempts;
        private readonly int _niceLength;
        private int _nextToInsert;

        public Matcher(ReadOnlySpan<byte> source, int level)
        {
            _source = source;
            _heads = new int[1 << HashBits];
            Array.Fill(_heads, -1);
            _chain = new ushort[WindowSize];
            _maxAttempts = 1 << (level + 1);
            _niceLength = level >= 10 ? 256 : 64;
            _nextToInsert = 0;
        }

        /// <summary>Finds the longest match for the position, looking at the chain of earlier positions with the same prefix.</summary>
        public bool Find(int position, out int length, out int offset)
        {
            Insert(position);
            length = 0;
            offset = 0;
            // A match ends at least 5 bytes before the end of the block.
            int limit = _source.Length - Lz4Sequences.LastLiterals;
            var current = _source[position..limit];
            uint sequence = LzMatch.ReadUInt32(_source, position);
            int candidate = _heads[Hash(sequence)];
            int attempts = _maxAttempts;
            while (candidate >= 0 && position - candidate <= Lz4Sequences.MaxOffset && attempts-- > 0)
            {
                // Only a candidate that beats the best so far can win, so test the byte just past it first.
                // A candidate wins only by being longer than the best so far and at least 4 bytes long: test the byte just past the
                // best and the first 4 bytes before counting. current.Length >= 7 since position <= length - 12.
                if (length < current.Length && _source[candidate + length] == current[length] && LzMatch.ReadUInt32(_source, candidate) == sequence)
                {
                    int found = Lz4Sequences.MinMatch + LzMatch.Count(_source, position + Lz4Sequences.MinMatch, candidate + Lz4Sequences.MinMatch, current.Length - Lz4Sequences.MinMatch);
                    if (found > length)
                    {
                        length = found;
                        offset = position - candidate;
                        if (found >= _niceLength || found == current.Length) break;
                    }
                }
                int step = _chain[candidate & (WindowSize - 1)];
                if (step == 0) break;
                candidate -= step;
            }
            if (length < Lz4Sequences.MinMatch)
            {
                length = 0;
                offset = 0;
                return false;
            }
            return true;
        }

        /// <summary>Adds every position before <paramref name="upTo"/> that is not yet in the hash chains.</summary>
        private void Insert(int upTo)
        {
            for (; _nextToInsert < upTo; _nextToInsert++)
            {
                int slot = Hash(LzMatch.ReadUInt32(_source, _nextToInsert));
                int previous = _heads[slot];
                // A distance that does not fit the window ends the chain (0 means "no previous position").
                int distance = previous < 0 ? 0 : _nextToInsert - previous;
                _chain[_nextToInsert & (WindowSize - 1)] = distance is > 0 and < WindowSize ? (ushort)distance : (ushort)0;
                _heads[slot] = _nextToInsert;
            }
        }

        private static int Hash(uint sequence) => (int)((sequence * 2654435761u) >> (32 - HashBits));
    }
}
