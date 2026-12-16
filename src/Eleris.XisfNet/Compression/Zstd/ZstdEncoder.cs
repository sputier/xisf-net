using System.Buffers.Binary;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// Compresses data to a single Zstandard frame (RFC 8878) that any conformant decoder reads: the frame header gives the content
/// size, blocks are compressed with matches found in hash tables (fast levels) or hash chains, sequences coded with FSE (predefined or custom tables) and
/// literals with Huffman codes when that is smaller; a block that does not shrink is stored raw (or RLE when it is one byte repeated).
/// </summary>
/// <remarks>
/// Levels go from <see cref="MinLevel"/> (fastest) to <see cref="MaxLevel"/> (smallest output); they set the window, the strategy and the depth of the
/// match search, lazy matching and the use of custom FSE tables. No dictionary is used.
/// </remarks>
internal static class ZstdEncoder
{
    /// <summary>The fastest level.</summary>
    public const int MinLevel = 1;

    /// <summary>The level that compresses most.</summary>
    public const int MaxLevel = 9;

    /// <summary>The level used when none is given.</summary>
    public const int DefaultLevel = 3;

    private const int FrameHeaderMaxSize = 4 + 1 + 1 + 8;
    private const int BlockHeaderSize = 3;

    /// <param name="WindowLog">The window is <c>1 &lt;&lt; WindowLog</c> bytes; smaller inputs are written as a single segment.</param>
    /// <param name="Matches">How the match finder searches, and the sizes of its tables.</param>
    /// <param name="CustomTables">Whether sequences may use FSE tables fitted to the block (otherwise predefined or RLE only).</param>
    private readonly record struct LevelParameters(int WindowLog, ZstdMatchParameters Matches, bool CustomTables);

    // The strategies of libzstd for each level (lib/compress/clevels.h), with smaller tables at the higher levels: tables that stay in
    // the processor caches make the search several times faster, for less than 1 % of compression.
    private static readonly LevelParameters[] Levels =
    [
        new(19, new(ZstdStrategy.Fast, HashLog: 13, ChainLog: 12, SearchDepth: 1, HashLength: 6, LazyDepth: 0), false),
        new(20, new(ZstdStrategy.Fast, HashLog: 16, ChainLog: 15, SearchDepth: 1, HashLength: 4, LazyDepth: 0), true),
        new(21, new(ZstdStrategy.DoubleFast, HashLog: 17, ChainLog: 16, SearchDepth: 1, HashLength: 5, LazyDepth: 0), true),
        new(21, new(ZstdStrategy.DoubleFast, HashLog: 18, ChainLog: 17, SearchDepth: 1, HashLength: 5, LazyDepth: 0), true),
        new(21, new(ZstdStrategy.Lazy, HashLog: 17, ChainLog: 17, SearchDepth: 8, HashLength: 5, LazyDepth: 0), true),
        new(21, new(ZstdStrategy.Lazy, HashLog: 17, ChainLog: 17, SearchDepth: 8, HashLength: 5, LazyDepth: 1), true),
        new(21, new(ZstdStrategy.Lazy, HashLog: 17, ChainLog: 17, SearchDepth: 16, HashLength: 5, LazyDepth: 1), true),
        new(21, new(ZstdStrategy.Lazy, HashLog: 17, ChainLog: 17, SearchDepth: 16, HashLength: 5, LazyDepth: 2), true),
        new(22, new(ZstdStrategy.Lazy, HashLog: 18, ChainLog: 18, SearchDepth: 32, HashLength: 5, LazyDepth: 2), true),
    ];
    private static readonly FseEncodingTable PredefinedLiteralsLength =
        FseEncodingTable.Build(ZstdTables.PredefinedLiteralsLength, ZstdTables.PredefinedLiteralsLengthLog);
    private static readonly FseEncodingTable PredefinedMatchLength =
        FseEncodingTable.Build(ZstdTables.PredefinedMatchLength, ZstdTables.PredefinedMatchLengthLog);
    private static readonly FseEncodingTable PredefinedOffset =
        FseEncodingTable.Build(ZstdTables.PredefinedOffset, ZstdTables.PredefinedOffsetLog);

    /// <summary>The largest frame <see cref="Compress(ReadOnlySpan{byte}, Span{byte}, int, bool)"/> can write for an input of this size.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sourceLength"/> is negative or the bound does not fit an <see cref="int"/>.</exception>
    public static int GetMaxCompressedLength(int sourceLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sourceLength);
        long blocks = Math.Max(1, ((long)sourceLength + ZstdTables.MaxBlockSize - 1) / ZstdTables.MaxBlockSize);
        long bound = FrameHeaderMaxSize + blocks * BlockHeaderSize + sourceLength + 4;
        if (bound > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(sourceLength), sourceLength, "The input is too large for a compressed buffer of at most 2 GiB.");
        return (int)bound;
    }

    /// <summary>Compresses <paramref name="source"/> to a new array holding one Zstandard frame.</summary>
    /// <param name="source">The data to compress.</param>
    /// <param name="level">The level, <see cref="MinLevel"/> to <see cref="MaxLevel"/>.</param>
    /// <param name="checksum">Whether to end the frame with a content checksum.</param>
    public static byte[] Compress(ReadOnlySpan<byte> source, int level = DefaultLevel, bool checksum = false)
    {
        // Not cleared: only the part the encoder writes is copied out.
        var buffer = GC.AllocateUninitializedArray<byte>(GetMaxCompressedLength(source.Length));
        int size = Compress(source, buffer, level, checksum);
        return buffer.AsSpan(0, size).ToArray();
    }

    /// <summary>Compresses <paramref name="source"/> to one Zstandard frame and returns its size.</summary>
    /// <param name="source">The data to compress.</param>
    /// <param name="destination">Receives the frame; <see cref="GetMaxCompressedLength"/> bytes are always enough.</param>
    /// <param name="level">The level, <see cref="MinLevel"/> to <see cref="MaxLevel"/>.</param>
    /// <param name="checksum">Whether to end the frame with a content checksum.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not a valid level.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is too small for the frame.</exception>
    public static int Compress(ReadOnlySpan<byte> source, Span<byte> destination, int level = DefaultLevel, bool checksum = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, MinLevel);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, MaxLevel);
        var parameters = Levels[level - 1];

        var output = new Output(destination);
        int windowSize = 1 << parameters.WindowLog;
        bool singleSegment = source.Length <= windowSize;
        WriteFrameHeader(ref output, source.Length, singleSegment, parameters.WindowLog, checksum);

        if (source.IsEmpty)
        {
            output.WriteBlockHeader(last: true, type: 0, size: 0);
        }
        else
        {
            var compressor = new BlockCompressor(source.Length, singleSegment ? source.Length : windowSize, parameters);
            for (int start = 0; start < source.Length; start += ZstdTables.MaxBlockSize)
            {
                int end = (int)Math.Min((long)start + ZstdTables.MaxBlockSize, source.Length);
                compressor.WriteBlock(source, start, end, end == source.Length, ref output);
            }
        }

        if (checksum)
        {
            Span<byte> value = output.Take(4);
            BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)XxHash64.Hash(source));
        }

        return output.Position;
    }

    private static void WriteFrameHeader(ref Output output, int contentSize, bool singleSegment, int windowLog, bool checksum)
    {
        // The content size takes the smallest field that holds it; 1 byte is only allowed for single-segment frames.
        int sizeFlag = singleSegment && contentSize <= 255 ? 0 : contentSize is >= 256 and <= 65791 ? 1 : 2;
        int descriptor = (sizeFlag << 6) | (singleSegment ? 0x20 : 0) | (checksum ? 0x04 : 0);
        BinaryPrimitives.WriteUInt32LittleEndian(output.Take(4), ZstdTables.FrameMagic);
        output.Take(1)[0] = (byte)descriptor;
        if (!singleSegment) output.Take(1)[0] = (byte)((windowLog - 10) << 3);
        switch (sizeFlag)
        {
            case 0:
                output.Take(1)[0] = (byte)contentSize;
                break;
            case 1:
                BinaryPrimitives.WriteUInt16LittleEndian(output.Take(2), (ushort)(contentSize - 256));
                break;
            default:
                BinaryPrimitives.WriteUInt32LittleEndian(output.Take(4), (uint)contentSize);
                break;
        }
    }

    /// <summary>The frame being written: a position in the destination, with a clear error when it is full.</summary>
    private ref struct Output
    {
        private readonly Span<byte> _destination;

        public Output(Span<byte> destination) => _destination = destination;

        public int Position { get; private set; }

        /// <summary>The next <paramref name="count"/> bytes, to be written by the caller.</summary>
        public Span<byte> Take(int count)
        {
            if (_destination.Length - Position < count)
                throw new ArgumentException(
                    $"The destination buffer of {_destination.Length} bytes is too small for the compressed data; ZstdEncoder.GetMaxCompressedLength gives a size that is always enough.",
                    "destination");
            var span = _destination.Slice(Position, count);
            Position += count;
            return span;
        }

        public void WriteBlockHeader(bool last, int type, int size)
        {
            int header = (last ? 1 : 0) | (type << 1) | (size << 3);
            var span = Take(BlockHeaderSize);
            span[0] = (byte)header;
            span[1] = (byte)(header >> 8);
            span[2] = (byte)(header >> 16);
        }
    }

    /// <summary>Writes the blocks of a frame, keeping the state that goes from block to block (match finder, repeat offsets).</summary>
    private sealed class BlockCompressor
    {
        private readonly ZstdMatchFinder _finder;
        private readonly ZstdSequences _sequences;
        private readonly bool _customTables;
        private readonly byte[] _body;
        private readonly byte[] _literalScratch;
        private readonly byte[] _llCodes;
        private readonly byte[] _mlCodes;
        private readonly byte[] _ofCodes;
        private RepeatOffsets _repeats = RepeatOffsets.Initial;

        /// <summary>Buffers sized for the largest block of the input, so that small inputs stay cheap.</summary>
        public BlockCompressor(int inputLength, int windowSize, LevelParameters parameters)
        {
            _finder = new ZstdMatchFinder(inputLength, windowSize, parameters.Matches);
            _customTables = parameters.CustomTables;
            int maxBlock = Math.Min(inputLength, ZstdTables.MaxBlockSize);
            int maxSequences = maxBlock / ZstdMatchFinder.MinMatch + 1;
            _sequences = new ZstdSequences(maxBlock);
            _body = new byte[4 * maxBlock + 4096];
            _literalScratch = new byte[2 * maxBlock + 1024];
            _llCodes = new byte[maxSequences];
            _mlCodes = new byte[maxSequences];
            _ofCodes = new byte[maxSequences];
        }

        /// <summary>Writes the block <c>[start, end)</c> of <paramref name="input"/>: RLE, compressed or raw, whichever is smallest.</summary>
        public void WriteBlock(ReadOnlySpan<byte> input, int start, int end, bool last, ref Output output)
        {
            ReadOnlySpan<byte> block = input[start..end];
            if (block.Length > 1 && !block.ContainsAnyExcept(block[0]))
            {
                output.WriteBlockHeader(last, type: 1, size: block.Length);
                output.Take(1)[0] = block[0];
                return;
            }

            var saved = _repeats;
            _finder.FindSequences(input, start, end, _sequences, ref _repeats);
            int size = WriteBody(_body);
            if (size < block.Length)
            {
                output.WriteBlockHeader(last, type: 2, size: size);
                _body.AsSpan(0, size).CopyTo(output.Take(size));
                return;
            }

            // A raw block leaves the repeat offsets of the decoder as they were.
            _repeats = saved;
            output.WriteBlockHeader(last, type: 0, size: block.Length);
            block.CopyTo(output.Take(block.Length));
        }

        /// <summary>Writes the literals section and the sequences section of a compressed block; returns their size.</summary>
        private int WriteBody(Span<byte> destination)
        {
            int size = WriteLiterals(_sequences.Literals.AsSpan(0, _sequences.LiteralCount), destination);
            return size + WriteSequences(destination[size..]);
        }

        private int WriteLiterals(ReadOnlySpan<byte> literals, Span<byte> destination)
        {
            if (literals.Length > 1 && !literals.ContainsAnyExcept(literals[0]))
            {
                int header = WriteRawHeader(1, literals.Length, destination);
                destination[header] = literals[0];
                return header + 1;
            }

            if (literals.Length >= 32)
            {
                int rawSize = RawHeaderSize(literals.Length) + literals.Length;
                int size = HuffmanEncoder.TryWriteLiterals(literals, _literalScratch, rawSize);
                if (size > 0)
                {
                    _literalScratch.AsSpan(0, size).CopyTo(destination);
                    return size;
                }
            }

            int headerSize = WriteRawHeader(0, literals.Length, destination);
            literals.CopyTo(destination[headerSize..]);
            return headerSize + literals.Length;
        }

        private static int RawHeaderSize(int size) => size <= 31 ? 1 : size <= 4095 ? 2 : 3;

        /// <summary>The header of a Raw_Literals_Block (type 0) or RLE_Literals_Block (type 1).</summary>
        private static int WriteRawHeader(int type, int size, Span<byte> destination)
        {
            switch (RawHeaderSize(size))
            {
                case 1:
                    destination[0] = (byte)(type | (size << 3));
                    return 1;
                case 2:
                    destination[0] = (byte)(type | (1 << 2) | ((size & 0xF) << 4));
                    destination[1] = (byte)(size >> 4);
                    return 2;
                default:
                    destination[0] = (byte)(type | (3 << 2) | ((size & 0xF) << 4));
                    destination[1] = (byte)(size >> 4);
                    destination[2] = (byte)(size >> 12);
                    return 3;
            }
        }

        /// <summary>Writes the sequences section (section 3.1.1.3.2) and returns its size.</summary>
        private int WriteSequences(Span<byte> destination)
        {
            int count = _sequences.Count;
            int position;
            if (count < 128)
            {
                destination[0] = (byte)count;
                position = 1;
            }
            else if (count < 0x7F00)
            {
                destination[0] = (byte)((count >> 8) + 128);
                destination[1] = (byte)count;
                position = 2;
            }
            else
            {
                destination[0] = 255;
                BinaryPrimitives.WriteUInt16LittleEndian(destination[1..], (ushort)(count - 0x7F00));
                position = 3;
            }

            if (count == 0) return position;

            for (int i = 0; i < count; i++)
            {
                _llCodes[i] = (byte)ZstdTables.LiteralsLengthCode(_sequences.LiteralLengths[i]);
                _mlCodes[i] = (byte)ZstdTables.MatchLengthCode(_sequences.MatchLengths[i]);
                _ofCodes[i] = (byte)System.Numerics.BitOperations.Log2(_sequences.OffsetValues[i]);
            }

            int modesPosition = position++;
            var ll = ChooseTable(_llCodes.AsSpan(0, count), ZstdTables.MaxLiteralsLengthCode, ZstdTables.MaxLengthAccuracyLog,
                ZstdTables.PredefinedLiteralsLength, ZstdTables.PredefinedLiteralsLengthLog, PredefinedLiteralsLength, destination, ref position);
            var of = ChooseTable(_ofCodes.AsSpan(0, count), ZstdTables.MaxOffsetCode, ZstdTables.MaxOffsetAccuracyLog,
                ZstdTables.PredefinedOffset, ZstdTables.PredefinedOffsetLog, PredefinedOffset, destination, ref position);
            var ml = ChooseTable(_mlCodes.AsSpan(0, count), ZstdTables.MaxMatchLengthCode, ZstdTables.MaxLengthAccuracyLog,
                ZstdTables.PredefinedMatchLength, ZstdTables.PredefinedMatchLengthLog, PredefinedMatchLength, destination, ref position);
            destination[modesPosition] = (byte)((ll.Mode << 6) | (of.Mode << 4) | (ml.Mode << 2));

            // Sequences are encoded from the last to the first; the decoder reads the states of the first one first.
            var writer = new ForwardBitWriter(destination[position..]);
            int lastIndex = count - 1;
            uint mlState = ml.Table?.InitialState(_mlCodes[lastIndex]) ?? 0;
            uint ofState = of.Table?.InitialState(_ofCodes[lastIndex]) ?? 0;
            uint llState = ll.Table?.InitialState(_llCodes[lastIndex]) ?? 0;
            WriteExtraBits(ref writer, lastIndex);
            for (int i = count - 2; i >= 0; i--)
            {
                of.Table?.Encode(ref writer, ref ofState, _ofCodes[i]);
                ml.Table?.Encode(ref writer, ref mlState, _mlCodes[i]);
                ll.Table?.Encode(ref writer, ref llState, _llCodes[i]);
                WriteExtraBits(ref writer, i);
            }

            ml.Table?.Flush(ref writer, mlState);
            of.Table?.Flush(ref writer, ofState);
            ll.Table?.Flush(ref writer, llState);
            return position + writer.Close();
        }

        /// <summary>The additional bits of a sequence, in the order that makes the decoder read offset, match length, literals length.</summary>
        private void WriteExtraBits(ref ForwardBitWriter writer, int index)
        {
            int llCode = _llCodes[index];
            int mlCode = _mlCodes[index];
            int ofCode = _ofCodes[index];
            writer.AddBits((ulong)(_sequences.LiteralLengths[index] - ZstdTables.LiteralsLengthBaseline[llCode]), ZstdTables.LiteralsLengthBits[llCode]);
            writer.AddBits((ulong)(_sequences.MatchLengths[index] - ZstdTables.MatchLengthBaseline[mlCode]), ZstdTables.MatchLengthBits[mlCode]);
            writer.AddBits(_sequences.OffsetValues[index] - (1u << ofCode), ofCode);
        }

        /// <param name="Mode">The compression mode: 0 predefined, 1 RLE, 2 FSE compressed.</param>
        /// <param name="Table">The table to encode with, null in RLE mode (no state, no bits).</param>
        private readonly record struct TableChoice(int Mode, FseEncodingTable? Table);

        /// <summary>
        /// Chooses the cheapest way to code one symbol type of the block (RLE, predefined table or a table fitted to the block, header
        /// included), writes its description at <paramref name="position"/> and moves past it.
        /// </summary>
        private TableChoice ChooseTable(ReadOnlySpan<byte> codes, int maxSymbol, int maxAccuracyLog, ReadOnlySpan<short> predefined,
            int predefinedLog, FseEncodingTable predefinedTable, Span<byte> destination, ref int position)
        {
            Span<int> histogram = stackalloc int[maxSymbol + 1];
            foreach (byte code in codes) histogram[code]++;
            int largest = maxSymbol;
            while (histogram[largest] == 0) largest--;
            int distinct = 0;
            foreach (int h in histogram)
            {
                if (h > 0) distinct++;
            }

            // A single symbol is always RLE (FSE_Compressed_Mode needs two symbols): one byte against its bits in the predefined table.
            double predefinedCost = Cost(histogram, predefined, predefinedLog);
            if (distinct == 1)
            {
                if (predefinedCost <= 8) return new TableChoice(0, predefinedTable);
                destination[position++] = (byte)largest;
                return new TableChoice(1, null);
            }

            // A table fitted to the block, when the level allows it or when the predefined table cannot code every symbol.
            if (!_customTables && !double.IsPositiveInfinity(predefinedCost)) return new TableChoice(0, predefinedTable);
            int customLog = FseEncodingTable.OptimalAccuracyLog(maxAccuracyLog, codes.Length, largest);
            short[] normalized = FseEncodingTable.Normalize(histogram[..(largest + 1)], codes.Length, customLog);
            Span<byte> description = stackalloc byte[512];
            int descriptionSize = FseEncodingTable.WriteDescription(normalized, customLog, description);
            double customCost = 8.0 * descriptionSize + Cost(histogram, normalized, customLog);
            if (predefinedCost <= customCost) return new TableChoice(0, predefinedTable);

            description[..descriptionSize].CopyTo(destination[position..]);
            position += descriptionSize;
            return new TableChoice(2, FseEncodingTable.Build(normalized, customLog));
        }

        /// <summary>The bits the symbols of <paramref name="histogram"/> cost with a distribution (infinite if one has no probability).</summary>
        private static double Cost(ReadOnlySpan<int> histogram, ReadOnlySpan<short> normalized, int accuracyLog)
        {
            double bits = 0;
            for (int s = 0; s < histogram.Length; s++)
            {
                if (histogram[s] == 0) continue;
                if (s >= normalized.Length || normalized[s] == 0) return double.PositiveInfinity;
                bits += histogram[s] * (normalized[s] < 0 ? accuracyLog : accuracyLog - Math.Log2(normalized[s]));
            }

            return bits;
        }
    }
}
