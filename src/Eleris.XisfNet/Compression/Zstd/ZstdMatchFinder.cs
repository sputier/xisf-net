using System.Numerics;

namespace Eleris.XisfNet.Compression;

/// <summary>How a <see cref="ZstdMatchFinder"/> looks for matches, from the fastest to the most thorough (the strategies of libzstd).</summary>
internal enum ZstdStrategy
{
    /// <summary>One hash table, one candidate per position; only some positions inside matches are hashed.</summary>
    Fast,

    /// <summary>Two hash tables, of 8-byte and of short sequences: two candidates per position.</summary>
    DoubleFast,

    /// <summary>Hash chains of every position, searched to a given depth, with optional lazy matching.</summary>
    Lazy,
}

/// <summary>The parameters of a <see cref="ZstdMatchFinder"/>.</summary>
/// <param name="Strategy">How candidates are found.</param>
/// <param name="HashLog">The number of bits of the main hash table (the table of 8-byte sequences for <see cref="ZstdStrategy.DoubleFast"/>).</param>
/// <param name="ChainLog">The number of bits of the chain table (<see cref="ZstdStrategy.Lazy"/>) or of the short hash table (<see cref="ZstdStrategy.DoubleFast"/>).</param>
/// <param name="SearchDepth">The number of chain candidates tried per position (<see cref="ZstdStrategy.Lazy"/>).</param>
/// <param name="HashLength">The number of bytes hashed, 4 to 8: longer hashes give fewer false candidates in noisy data.</param>
/// <param name="LazyDepth">How many positions ahead are tried for a better match (0, 1 or 2; <see cref="ZstdStrategy.Lazy"/> only).</param>
internal readonly record struct ZstdMatchParameters(ZstdStrategy Strategy, int HashLog, int ChainLog, int SearchDepth, int HashLength, int LazyDepth);

/// <summary>
/// Finds the matches of the Zstandard encoder. The repeat offsets are tried first at every position, then the candidates of the
/// strategy: the latest position with the same hash (<see cref="ZstdStrategy.Fast"/>), the latest with the same 8 bytes and the
/// latest with the same short prefix (<see cref="ZstdStrategy.DoubleFast"/>), or a hash chain followed up to a depth
/// (<see cref="ZstdStrategy.Lazy"/>), where lazy matching also looks one or two bytes ahead for a better match.
/// </summary>
/// <remarks>
/// The tables are sized by the level, not by the input: small tables stay in the processor caches, which matters more for speed than
/// their reach. In data that does not compress, the search step grows by one byte every 256 bytes without a match.
/// </remarks>
internal sealed class ZstdMatchFinder
{
    /// <summary>The shortest match the finder emits.</summary>
    public const int MinMatch = 4;

    /// <summary>The step of the search grows by one byte every <c>1 &lt;&lt; SearchStrength</c> bytes without a match.</summary>
    private const int SearchStrength = 8;

    private const ulong Prime5Bytes = 889523592379UL;
    private const ulong Prime6Bytes = 227718039650203UL;
    private const ulong Prime7Bytes = 58295818150454627UL;
    private const ulong Prime8Bytes = 0xCF1BBCDCB7A56463UL;

    private readonly ZstdStrategy _strategy;
    private readonly int[] _head;
    private readonly int[] _longHead;
    private readonly int[] _chain;
    private readonly int _chainMask;
    private readonly int _hashLog;
    private readonly int _shortHashLog;
    private readonly int _hashLength;
    private readonly int _searchDepth;
    private readonly int _lazyDepth;
    private readonly int _windowSize;
    private int _nextToInsert;

    /// <summary>Prepares a finder for an input of <paramref name="inputLength"/> bytes.</summary>
    /// <param name="inputLength">The size of the whole input.</param>
    /// <param name="windowSize">Matches stay strictly closer than this distance.</param>
    /// <param name="parameters">The strategy and the sizes of the tables.</param>
    public ZstdMatchFinder(int inputLength, int windowSize, ZstdMatchParameters parameters)
    {
        // A table much larger than the input only costs memory: keep it a little above the number of positions.
        int inputLog = BitOperations.Log2((uint)Math.Max(inputLength, 1)) + 2;
        _strategy = parameters.Strategy;
        _hashLog = Math.Clamp(inputLog, 8, parameters.HashLog);
        _hashLength = Math.Clamp(parameters.HashLength, 4, 8);
        _searchDepth = Math.Max(1, parameters.SearchDepth);
        _lazyDepth = parameters.Strategy == ZstdStrategy.Lazy ? parameters.LazyDepth : 0;
        _windowSize = windowSize;
        _head = NewTable(_hashLog);
        _longHead = [];
        _chain = [];
        switch (parameters.Strategy)
        {
            case ZstdStrategy.DoubleFast:
                // The main table holds 8-byte sequences (long matches), the second one short sequences.
                _shortHashLog = Math.Clamp(inputLog, 8, parameters.ChainLog);
                _longHead = _head;
                _head = NewTable(_shortHashLog);
                break;
            case ZstdStrategy.Lazy:
                int chainLog = Math.Clamp(inputLog, 8, parameters.ChainLog);
                _chain = new int[1 << chainLog];
                _chainMask = (1 << chainLog) - 1;
                break;
        }
    }

    private static int[] NewTable(int log)
    {
        var table = new int[1 << log];
        table.AsSpan().Fill(-1);
        return table;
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
                // Accelerate through data that does not compress, as the reference encoder does.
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
            int matchStart = position;
            position += length;
            anchor = position;

            // The fast strategies hash only a few positions of a match, as the reference encoder does.
            if (_strategy != ZstdStrategy.Lazy)
            {
                Insert(input, matchStart + 2);
                Insert(input, position - 2);
            }
        }

        sequences.AddLiterals(input[anchor..blockEnd]);
    }

    /// <summary>The best match at <paramref name="position"/>, ending at <paramref name="end"/> at the latest (length 0 if none).</summary>
    private Match Search(ReadOnlySpan<byte> input, int position, int end, RepeatOffsets repeats)
    {
        Match best = default;
        // position <= end - MinMatch (FindSequences): the 4 bytes at position are inside the block, and so are the maxLength bytes of
        // every earlier position.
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
        // The hashes read 8 bytes: the last 7 positions of the input are not hashed (only the repeat offsets are tried there).
        if (position > input.Length - 8) return best;

        switch (_strategy)
        {
            case ZstdStrategy.Fast:
            {
                int slot = Hash(input, position, _hashLength, _hashLog);
                int candidate = _head[slot];
                _head[slot] = position;
                Consider(input, position, maxLength, head, candidate, ref best);
                break;
            }
            case ZstdStrategy.DoubleFast:
            {
                int longSlot = Hash(input, position, 8, _hashLog);
                int longCandidate = _longHead[longSlot];
                _longHead[longSlot] = position;
                int slot = Hash(input, position, _hashLength, _shortHashLog);
                int candidate = _head[slot];
                _head[slot] = position;
                Consider(input, position, maxLength, head, longCandidate, ref best);
                if (best.Length < maxLength && candidate != longCandidate) Consider(input, position, maxLength, head, candidate, ref best);
                break;
            }
            default:
            {
                InsertUpTo(input, position);
                int candidate = _head[Hash(input, position, _hashLength, _hashLog)];
                // The chain table holds the last 1 << chainLog positions: older entries were overwritten by newer positions.
                int chainLow = position - _chain.Length;
                for (int attempts = _searchDepth; candidate >= 0 && attempts > 0; attempts--)
                {
                    if (!Consider(input, position, maxLength, head, candidate, ref best) || best.Length == maxLength || candidate <= chainLow) break;
                    int previous = _chain[candidate & _chainMask];
                    if (previous >= candidate) break;
                    candidate = previous;
                }
                break;
            }
        }

        return best;
    }

    /// <summary>
    /// Tries <paramref name="candidate"/> (an earlier position, or -1) as the match of <paramref name="position"/> and keeps it in
    /// <paramref name="best"/> when it gains more. Returns false when the candidate is beyond the window, which ends a chain.
    /// </summary>
    private bool Consider(ReadOnlySpan<byte> input, int position, int maxLength, uint head, int candidate, ref Match best)
    {
        if (candidate < 0) return true;
        int distance = position - candidate;
        if (distance <= 0 || distance >= _windowSize) return false;
        // Farther candidates only win by being longer: skip those that differ at the byte that would make them so, and those whose
        // first 4 bytes differ. best.Length < maxLength here, so the byte read is inside the block.
        if ((best.Length != 0 && input[candidate + best.Length] != input[position + best.Length])
            || LzMatch.ReadUInt32(input, candidate) != head)
            return true;
        int length = MinMatch + LzMatch.Count(input, position + MinMatch, candidate + MinMatch, maxLength - MinMatch);
        // A candidate found by its hash must match at least the hashed length: shorter matches are mostly chance in noisy data, and
        // taking them would keep the search from accelerating there (repeat offsets are cheaper and kept from 4 bytes).
        if (length < _hashLength) return true;
        int gain = 4 * length - BitOperations.Log2((uint)distance + 3);
        if (best.Length == 0 || gain > best.Gain) best = new Match(length, distance, gain);
        return true;
    }

    /// <summary>Hashes one position in the tables of the fast strategies (positions too close to the end are skipped).</summary>
    private void Insert(ReadOnlySpan<byte> input, int position)
    {
        if (position < 0 || position > input.Length - 8) return;
        _head[Hash(input, position, _hashLength, _strategy == ZstdStrategy.DoubleFast ? _shortHashLog : _hashLog)] = position;
        if (_strategy == ZstdStrategy.DoubleFast) _longHead[Hash(input, position, 8, _hashLog)] = position;
    }

    /// <summary>Adds the positions before <paramref name="position"/> that are not in the hash chains yet.</summary>
    private void InsertUpTo(ReadOnlySpan<byte> input, int position)
    {
        int lastHashable = input.Length - 8;
        for (; _nextToInsert < position; _nextToInsert++)
        {
            if (_nextToInsert > lastHashable) continue;
            int hash = Hash(input, _nextToInsert, _hashLength, _hashLog);
            _chain[_nextToInsert & _chainMask] = _head[hash];
            _head[hash] = _nextToInsert;
        }
    }

    /// <summary>The hash of the <paramref name="length"/> bytes at <paramref name="position"/>, on <paramref name="log"/> bits.</summary>
    private static int Hash(ReadOnlySpan<byte> input, int position, int length, int log)
    {
        if (length == 4) return (int)((LzMatch.ReadUInt32(input, position) * 2654435761u) >> (32 - log));
        ulong prime = length switch { 5 => Prime5Bytes, 6 => Prime6Bytes, 7 => Prime7Bytes, _ => Prime8Bytes };
        return (int)(((LzMatch.ReadUInt64(input, position) << (64 - 8 * length)) * prime) >> (64 - log));
    }
}
