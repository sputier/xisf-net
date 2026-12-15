using System.Buffers.Binary;
using System.Numerics;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// Finds matches with hash chains: a hash of the next four bytes leads to the latest position with the same hash, and a chain links
/// each position to the previous one. The repeat offsets are tried first, the chain is followed up to a depth set by the level, and
/// lazy matching looks one or two bytes ahead for a better match.
/// </summary>
internal sealed class ZstdMatchFinder
{
    /// <summary>The shortest match the finder emits (the hash covers four bytes).</summary>
    public const int MinMatch = 4;

    /// <summary>The step of the search grows by one byte every <c>1 &lt;&lt; SearchStrength</c> bytes without a match.</summary>
    private const int SearchStrength = 8;

    private readonly int[] _head;
    private readonly int[] _chain;
    private readonly int _chainMask;
    private readonly int _hashShift;
    private readonly int _searchDepth;
    private readonly int _lazyDepth;
    private readonly int _windowSize;
    private int _nextToInsert;

    /// <summary>Prepares a finder for an input of <paramref name="inputLength"/> bytes.</summary>
    /// <param name="inputLength">The size of the whole input.</param>
    /// <param name="windowSize">Matches stay strictly closer than this distance.</param>
    /// <param name="hashLog">The number of bits of the hash.</param>
    /// <param name="searchDepth">The number of chain candidates tried per position.</param>
    /// <param name="lazyDepth">How many positions ahead are tried for a better match (0, 1 or 2).</param>
    public ZstdMatchFinder(int inputLength, int windowSize, int hashLog, int searchDepth, int lazyDepth)
    {
        _head = new int[1 << hashLog];
        _head.AsSpan().Fill(-1);
        int chainSize = (int)Math.Min(BitOperations.RoundUpToPowerOf2((uint)Math.Max(inputLength, 1)), (uint)BitOperations.RoundUpToPowerOf2((uint)windowSize));
        _chain = new int[chainSize];
        _chainMask = chainSize - 1;
        _hashShift = 32 - hashLog;
        _searchDepth = searchDepth;
        _lazyDepth = lazyDepth;
        _windowSize = windowSize;
    }

    private readonly record struct Match(int Length, int Offset, int Gain);

    /// <summary>
    /// Fills <paramref name="sequences"/> with the sequences of the block <c>[blockStart, blockEnd)</c> of <paramref name="input"/>;
    /// matches may reach back into earlier blocks, within the window. <paramref name="repeats"/> follows the offset values chosen.
    /// </summary>
    public void FindSequences(ReadOnlySpan<byte> input, int blockStart, int blockEnd, ZstdSequences sequences, ref RepeatOffsets repeats)
    {
        sequences.Clear();
        int anchor = blockStart;
        int position = blockStart;
        int lastStart = blockEnd - MinMatch;
        while (position <= lastStart)
        {
            var match = Search(input, position, blockEnd, repeats);
            if (match.Length == 0)
            {
                // Accelerate through data that does not compress, as the reference encoder does: one more byte of step for every
                // 256 bytes since the last match. The positions skipped are still inserted in the chains.
                position += 1 + ((position - anchor) >> SearchStrength);
                continue;
            }

            for (int step = 0; step < _lazyDepth && position + 1 <= lastStart; step++)
            {
                var next = Search(input, position + 1, blockEnd, repeats);
                if (next.Length == 0 || next.Gain <= match.Gain + (step == 0 ? 4 : 7)) break;
                position++;
                match = next;
            }

            // Extend the match backwards over the literals that also match.
            int length = match.Length;
            int offset = match.Offset;
            while (position > anchor && position - offset > 0 && input[position - 1] == input[position - 1 - offset])
            {
                position--;
                length++;
            }

            uint offsetValue = repeats.Encode(position - anchor, offset);
            sequences.Add(input[anchor..position], length, offsetValue);
            position += length;
            anchor = position;
        }

        sequences.AddLiterals(input[anchor..blockEnd]);
    }

    /// <summary>The best match at <paramref name="position"/>, ending at <paramref name="end"/> at the latest (length 0 if none).</summary>
    private Match Search(ReadOnlySpan<byte> input, int position, int end, RepeatOffsets repeats)
    {
        Match best = default;
        // position <= end - MinMatch (FindSequences), so the 4 bytes at position are inside the block, and every candidate is an
        // earlier position whose maxLength bytes end before end.
        int maxLength = end - position;
        uint head = LzMatch.ReadUInt32(input, position);

        foreach (int offset in (ReadOnlySpan<int>)[repeats.Offset1, repeats.Offset2, repeats.Offset3])
        {
            if (offset > position || offset >= _windowSize) continue;
            // A match shorter than 4 bytes is not taken: compare the first 4 bytes at once before counting.
            if (LzMatch.ReadUInt32(input, position - offset) != head) continue;
            int length = MinMatch + LzMatch.Count(input, position + MinMatch, position - offset + MinMatch, maxLength - MinMatch);
            int gain = 4 * length - 1;
            if (gain > best.Gain || best.Length == 0) best = new Match(length, offset, gain);
        }

        if (best.Length == maxLength) return best;
        InsertUpTo(input, position);
        int candidate = _head[Hash(input, position)];
        for (int attempts = _searchDepth; candidate >= 0 && attempts > 0; attempts--)
        {
            int distance = position - candidate;
            if (distance >= _windowSize) break;

            // Farther candidates only win by being longer: skip those that differ at the byte that would make them so, and those
            // whose first 4 bytes differ.
            if ((best.Length == 0 || input[candidate + best.Length] == input[position + best.Length])
                && LzMatch.ReadUInt32(input, candidate) == head)
            {
                int length = MinMatch + LzMatch.Count(input, position + MinMatch, candidate + MinMatch, maxLength - MinMatch);
                int gain = 4 * length - BitOperations.Log2((uint)distance + 3);
                if (best.Length == 0 || gain > best.Gain) best = new Match(length, distance, gain);
                if (length == maxLength) break;
            }

            int previous = _chain[candidate & _chainMask];
            if (previous >= candidate) break;
            candidate = previous;
        }

        return best;
    }

    /// <summary>Adds the positions before <paramref name="position"/> that are not in the hash chains yet.</summary>
    private void InsertUpTo(ReadOnlySpan<byte> input, int position)
    {
        int lastHashable = input.Length - 4;
        for (; _nextToInsert < position; _nextToInsert++)
        {
            if (_nextToInsert > lastHashable) continue;
            int hash = Hash(input, _nextToInsert);
            _chain[_nextToInsert & _chainMask] = _head[hash];
            _head[hash] = _nextToInsert;
        }
    }

    private int Hash(ReadOnlySpan<byte> input, int position) => (int)((LzMatch.ReadUInt32(input, position) * 2654435761u) >> _hashShift);
}
