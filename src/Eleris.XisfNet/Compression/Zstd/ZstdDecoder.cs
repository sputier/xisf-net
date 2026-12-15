using System.Buffers;
using System.Buffers.Binary;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// Decodes Zstandard data (RFC 8878): one or more frames, Zstandard or skippable, with every block type, literals and sequence
/// encoding and the content checksum. Frames that need a dictionary are refused.
/// </summary>
/// <remarks>
/// The input is not trusted: corrupt or truncated data throws <see cref="XisfCompressionException"/>, the decoder never reads or
/// writes out of its buffers, and its memory does not depend on the sizes the data declares (the output goes to the buffer of the
/// caller, which knows the decompressed size).
/// </remarks>
internal static class ZstdDecoder
{
    /// <summary>
    /// Decodes all the frames of <paramref name="source"/> into <paramref name="destination"/> and returns the number of bytes written.
    /// The bytes of <paramref name="destination"/> past that number may be overwritten (with bytes of the decoded data).
    /// </summary>
    /// <exception cref="XisfCompressionException">
    /// The data is not valid Zstandard data, needs a dictionary, or decompresses to more bytes than <paramref name="destination"/> holds.
    /// </exception>
    public static int Decompress(ReadOnlySpan<byte> source, Span<byte> destination) => Decompress(source, destination, null);

    /// <summary>Same as <see cref="Decompress(ReadOnlySpan{byte}, Span{byte})"/>, counting the parts of the format met.</summary>
    internal static int Decompress(ReadOnlySpan<byte> source, Span<byte> destination, ZstdDecodeStatistics? statistics)
    {
        if (source.IsEmpty) throw new XisfCompressionException("The Zstandard data is empty: at least one frame is expected.");
        using var decoder = new FrameDecoder(statistics);
        int read = 0;
        int written = 0;
        while (read < source.Length)
        {
            if (source.Length - read < 4) throw ZstdErrors.Corrupt($"{source.Length - read} bytes follow the last frame, too few for a frame.");
            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(source[read..]);
            if (magic == ZstdTables.FrameMagic)
            {
                read += decoder.DecodeFrame(source[read..], destination[written..], destination.Length, out int produced);
                written += produced;
            }
            else if ((magic & 0xFFFFFFF0) == ZstdTables.SkippableMagicBase)
            {
                if (source.Length - read < 8) throw ZstdErrors.Corrupt("the header of a skippable frame is truncated.");
                uint size = BinaryPrimitives.ReadUInt32LittleEndian(source[(read + 4)..]);
                if (size > (uint)(source.Length - read - 8)) throw ZstdErrors.Corrupt("a skippable frame is truncated.");
                read += 8 + (int)size;
                statistics?.Count(ZstdFeature.SkippableFrame);
            }
            else
            {
                throw ZstdErrors.Corrupt($"the bytes at offset {read} are not a frame (magic number 0x{magic:X8}).");
            }
        }

        return written;
    }

    /// <summary>The state of the decoder within a frame: repeat offsets, the last Huffman table and the last sequence tables.</summary>
    private sealed class FrameDecoder : IDisposable
    {
        // Shared by all decoders and never modified after construction: SelectTable only builds into the decoder's own tables.
        private static readonly FseDecodingTable PredefinedLiteralsLength =
            FseDecodingTable.FromDistribution(ZstdTables.PredefinedLiteralsLength, ZstdTables.PredefinedLiteralsLengthLog);
        private static readonly FseDecodingTable PredefinedMatchLength =
            FseDecodingTable.FromDistribution(ZstdTables.PredefinedMatchLength, ZstdTables.PredefinedMatchLengthLog);
        private static readonly FseDecodingTable PredefinedOffset =
            FseDecodingTable.FromDistribution(ZstdTables.PredefinedOffset, ZstdTables.PredefinedOffsetLog);

        private readonly ZstdDecodeStatistics? _statistics;
        // The literals of the current block, with room for the 16-byte chunks of LzCopy past the last one. Cleared once: the chunks
        // read past the literals of a block, which must not be the data of another user of the pool.
        private readonly byte[] _literals = RentCleared(ZstdTables.MaxBlockSize + LiteralsPadding);
        private readonly HuffmanDecodingTable _huffman = new();
        private readonly FseDecodingTable _literalsLengthTable = new(ZstdTables.MaxLengthAccuracyLog);
        private readonly FseDecodingTable _matchLengthTable = new(ZstdTables.MaxLengthAccuracyLog);
        private readonly FseDecodingTable _offsetTable = new(ZstdTables.MaxOffsetAccuracyLog);

        private bool _hasHuffman;
        private FseDecodingTable? _literalsLength;
        private FseDecodingTable? _matchLength;
        private FseDecodingTable? _offset;
        private long _repeat1;
        private long _repeat2;
        private long _repeat3;

        private const int LiteralsPadding = 32;

        /// <summary>The content size the current frame declares, or -1.</summary>
        private long _declaredSize;

        /// <summary>The error for a frame that decompresses to more than its declared size or than the output buffer.</summary>
        private XisfCompressionException TooMuchOutput(int capacity) =>
            _declaredSize >= 0
                ? ZstdErrors.Corrupt($"the frame decompresses to more than the {_declaredSize} bytes it declares.")
                : ZstdErrors.OutputTooSmall(capacity);

        public FrameDecoder(ZstdDecodeStatistics? statistics) => _statistics = statistics;

        private static byte[] RentCleared(int length)
        {
            byte[] array = ArrayPool<byte>.Shared.Rent(length);
            Array.Clear(array, 0, length);
            return array;
        }

        public void Dispose() => ArrayPool<byte>.Shared.Return(_literals);

        /// <summary>
        /// Decodes the frame at the start of <paramref name="source"/> into <paramref name="output"/> and returns the size of the frame.
        /// </summary>
        /// <param name="source">The data, starting with the magic number of the frame.</param>
        /// <param name="output">The rest of the output buffer: the frame writes from its start.</param>
        /// <param name="capacity">The size of the whole output buffer, for the error messages.</param>
        /// <param name="produced">The number of bytes the frame decompressed to.</param>
        public int DecodeFrame(ReadOnlySpan<byte> source, Span<byte> output, int capacity, out int produced)
        {
            _statistics?.Count(ZstdFeature.Frame);
            if (source.Length < 5) throw ZstdErrors.Corrupt("the frame header is truncated.");
            byte descriptor = source[4];
            int contentSizeFlag = descriptor >> 6;
            bool singleSegment = (descriptor & 0x20) != 0;
            bool hasChecksum = (descriptor & 0x04) != 0;
            int dictionaryIdFlag = descriptor & 0x03;
            if ((descriptor & 0x08) != 0) throw ZstdErrors.Corrupt("the reserved bit of the frame header descriptor is set.");

            int dictionaryIdSize = dictionaryIdFlag switch { 0 => 0, 1 => 1, 2 => 2, _ => 4 };
            int contentSizeSize = contentSizeFlag switch { 0 => singleSegment ? 1 : 0, 1 => 2, 2 => 4, _ => 8 };
            int position = 5;
            if (source.Length < position + (singleSegment ? 0 : 1) + dictionaryIdSize + contentSizeSize)
                throw ZstdErrors.Corrupt("the frame header is truncated.");

            ulong windowSize = 0;
            if (!singleSegment)
            {
                byte windowDescriptor = source[position++];
                int windowLog = 10 + (windowDescriptor >> 3);
                ulong windowBase = 1UL << windowLog;
                windowSize = windowBase + (windowBase / 8) * (ulong)(windowDescriptor & 7);
            }

            if (dictionaryIdSize > 0)
            {
                uint dictionaryId = dictionaryIdSize switch
                {
                    1 => source[position],
                    2 => BinaryPrimitives.ReadUInt16LittleEndian(source[position..]),
                    _ => BinaryPrimitives.ReadUInt32LittleEndian(source[position..]),
                };
                position += dictionaryIdSize;
                if (dictionaryId != 0)
                    throw new XisfCompressionException(
                        $"The Zstandard frame needs the dictionary {dictionaryId}: Zstandard dictionaries are not supported.");
            }

            ulong? contentSize = contentSizeSize switch
            {
                0 => null,
                1 => source[position],
                2 => BinaryPrimitives.ReadUInt16LittleEndian(source[position..]) + 256UL,
                4 => BinaryPrimitives.ReadUInt32LittleEndian(source[position..]),
                _ => BinaryPrimitives.ReadUInt64LittleEndian(source[position..]),
            };
            position += contentSizeSize;
            if (contentSize is null) _statistics?.Count(ZstdFeature.UnknownContentSize);
            if (singleSegment)
            {
                windowSize = contentSize!.Value;
                _statistics?.Count(ZstdFeature.SingleSegment);
            }

            if (contentSize > (ulong)output.Length)
                throw new XisfCompressionException(
                    $"The Zstandard frame declares {contentSize} decompressed bytes, more than the {output.Length} bytes left in the output buffer of {capacity} bytes.");

            // The frame writes no further than the size it declares: the wild copies of LzCopy stay inside the data of the frame, and
            // the bytes of the output after it are left as they are. A frame that does not declare its size may overwrite them.
            _declaredSize = contentSize is ulong declaredSize ? (long)declaredSize : -1;
            if (contentSize is ulong limit) output = output[..(int)limit];

            // A single-segment frame has no window limit of its own: the output buffer and the content size bound it.
            int blockMax = singleSegment ? ZstdTables.MaxBlockSize : (int)Math.Min(windowSize, ZstdTables.MaxBlockSize);
            ResetFrameState();

            int written = 0;
            while (true)
            {
                if (source.Length - position < 3) throw ZstdErrors.Corrupt("a block header is truncated.");
                int header = source[position] | (source[position + 1] << 8) | (source[position + 2] << 16);
                position += 3;
                bool last = (header & 1) != 0;
                int blockType = (header >> 1) & 3;
                int blockSize = header >> 3;
                if (blockType == 3) throw ZstdErrors.Corrupt("a block has the reserved block type 3.");
                if (blockSize > blockMax)
                    throw ZstdErrors.Corrupt($"a block of {blockSize} bytes is larger than the maximum block size of the frame ({blockMax}).");

                switch (blockType)
                {
                    case 0:
                        if (source.Length - position < blockSize) throw ZstdErrors.Corrupt("a raw block is truncated.");
                        if (output.Length - written < blockSize) throw TooMuchOutput(capacity);
                        source.Slice(position, blockSize).CopyTo(output[written..]);
                        position += blockSize;
                        written += blockSize;
                        _statistics?.Count(ZstdFeature.RawBlock);
                        break;
                    case 1:
                        if (source.Length - position < 1) throw ZstdErrors.Corrupt("an RLE block is truncated.");
                        if (output.Length - written < blockSize) throw TooMuchOutput(capacity);
                        output.Slice(written, blockSize).Fill(source[position]);
                        position += 1;
                        written += blockSize;
                        _statistics?.Count(ZstdFeature.RleBlock);
                        break;
                    default:
                        if (source.Length - position < blockSize) throw ZstdErrors.Corrupt("a compressed block is truncated.");
                        written = DecodeCompressedBlock(source.Slice(position, blockSize), output, written, blockMax, capacity);
                        position += blockSize;
                        _statistics?.Count(ZstdFeature.CompressedBlock);
                        break;
                }

                if (last) break;
            }

            if (hasChecksum)
            {
                if (source.Length - position < 4) throw ZstdErrors.Corrupt("the content checksum is truncated.");
                uint expected = BinaryPrimitives.ReadUInt32LittleEndian(source[position..]);
                uint actual = (uint)XxHash64.Hash(output[..written]);
                if (actual != expected)
                    throw ZstdErrors.Corrupt($"the content checksum does not match (0x{actual:X8} computed, 0x{expected:X8} stored).");
                position += 4;
                _statistics?.Count(ZstdFeature.Checksum);
            }

            if (contentSize is ulong declared && declared != (ulong)written)
                throw ZstdErrors.Corrupt($"the frame declares {declared} decompressed bytes but its blocks hold {written}.");

            produced = written;
            return position;
        }

        private void ResetFrameState()
        {
            _hasHuffman = false;
            _literalsLength = null;
            _matchLength = null;
            _offset = null;
            _repeat1 = 1;
            _repeat2 = 4;
            _repeat3 = 8;
        }

        /// <summary>Decodes a compressed block (section 3.1.1.3) and returns the new size of the frame output.</summary>
        private int DecodeCompressedBlock(ReadOnlySpan<byte> block, Span<byte> output, int written, int blockMax, int capacity)
        {
            int literalsSectionSize = DecodeLiterals(block, blockMax, out int literalCount);
            ReadOnlySpan<byte> literals = _literals.AsSpan(0, literalCount);
            ReadOnlySpan<byte> paddedLiterals = _literals.AsSpan(0, ZstdTables.MaxBlockSize + LiteralsPadding);
            ReadOnlySpan<byte> section = block[literalsSectionSize..];
            int blockStart = written;

            if (section.IsEmpty) throw ZstdErrors.Corrupt("the sequences section of a block is missing.");
            int sequenceCount;
            int position;
            byte first = section[0];
            if (first == 0)
            {
                if (section.Length != 1) throw ZstdErrors.Corrupt("a block without sequences has bytes after its sequences section header.");
                _statistics?.Count(ZstdFeature.NoSequences);
                return CopyLiterals(literals, output, written, capacity);
            }

            if (first < 128)
            {
                sequenceCount = first;
                position = 1;
            }
            else if (first < 255)
            {
                if (section.Length < 2) throw ZstdErrors.Corrupt("the sequences section header is truncated.");
                sequenceCount = ((first - 128) << 8) + section[1];
                position = 2;
            }
            else
            {
                if (section.Length < 3) throw ZstdErrors.Corrupt("the sequences section header is truncated.");
                sequenceCount = section[1] + (section[2] << 8) + 0x7F00;
                position = 3;
                _statistics?.Count(ZstdFeature.LargeSequenceCount);
            }

            if (section.Length <= position) throw ZstdErrors.Corrupt("the sequences section header is truncated.");
            byte modes = section[position++];
            if ((modes & 3) != 0) throw ZstdErrors.Corrupt("the reserved bits of the symbol compression modes are set.");

            position += SelectTable(ref _literalsLength, _literalsLengthTable, PredefinedLiteralsLength, modes >> 6, section[position..],
                ZstdTables.MaxLiteralsLengthCode, ZstdTables.MaxLengthAccuracyLog, "literals length");
            position += SelectTable(ref _offset, _offsetTable, PredefinedOffset, (modes >> 4) & 3, section[position..],
                ZstdTables.MaxOffsetCode, ZstdTables.MaxOffsetAccuracyLog, "offset");
            position += SelectTable(ref _matchLength, _matchLengthTable, PredefinedMatchLength, (modes >> 2) & 3, section[position..],
                ZstdTables.MaxMatchLengthCode, ZstdTables.MaxLengthAccuracyLog, "match length");

            var ll = _literalsLength!;
            var of = _offset!;
            var ml = _matchLength!;
            var reader = new BackwardBitReader(section[position..], "sequences");
            int llState = (int)reader.ReadBits(ll.AccuracyLog);
            int ofState = (int)reader.ReadBits(of.AccuracyLog);
            int mlState = (int)reader.ReadBits(ml.AccuracyLog);

            int literalPosition = 0;
            for (int i = 0; i < sequenceCount; i++)
            {
                int ofCode = of.Symbol[ofState];
                int mlCode = ml.Symbol[mlState];
                int llCode = ll.Symbol[llState];

                long offsetValue = (1L << ofCode) + reader.ReadBits(ofCode);
                int matchLength = ZstdTables.MatchLengthBaseline[mlCode] + (int)reader.ReadBits(ZstdTables.MatchLengthBits[mlCode]);
                int literalLength = ZstdTables.LiteralsLengthBaseline[llCode] + (int)reader.ReadBits(ZstdTables.LiteralsLengthBits[llCode]);
                if (reader.IsOverflowed) throw ZstdErrors.Corrupt("the sequences bitstream ends before its last sequence.");

                long offset = ResolveOffset(offsetValue, literalLength == 0);

                if (literalLength > literalCount - literalPosition)
                    throw ZstdErrors.Corrupt("a sequence copies more literals than the literals section holds.");
                if ((long)literalLength + matchLength > output.Length - written) throw TooMuchOutput(capacity);
                if (written - blockStart + (long)literalLength + matchLength > blockMax)
                    throw ZstdErrors.Corrupt($"a block decompresses to more than the maximum block size of the frame ({blockMax}).");

                // The literals and the match were checked just above: inside the literals and inside the output.
                LzCopy.Literals(paddedLiterals, literalPosition, output, written, literalLength);
                literalPosition += literalLength;
                written += literalLength;

                if (offset > written) throw ZstdErrors.Corrupt($"a match offset of {offset} goes back before the start of the frame.");
                LzCopy.Match(output, written, (int)offset, matchLength);
                written += matchLength;

                if (i != sequenceCount - 1)
                {
                    llState = ll.Baseline[llState] + (int)reader.ReadBits(ll.NumberOfBits[llState]);
                    mlState = ml.Baseline[mlState] + (int)reader.ReadBits(ml.NumberOfBits[mlState]);
                    ofState = of.Baseline[ofState] + (int)reader.ReadBits(of.NumberOfBits[ofState]);
                }
            }

            if (reader.BitsRemaining != 0)
                throw ZstdErrors.Corrupt(reader.IsOverflowed
                    ? "the sequences bitstream ends before its last sequence."
                    : "the sequences bitstream has bits left after its last sequence.");

            if (written - blockStart + (long)(literalCount - literalPosition) > blockMax)
                throw ZstdErrors.Corrupt($"a block decompresses to more than the maximum block size of the frame ({blockMax}).");
            return CopyLiterals(literals[literalPosition..], output, written, capacity);
        }

        /// <summary>
        /// Turns an offset value into an offset and updates the repeat offsets (section 3.1.1.5): values 1 to 3 are repeat offsets,
        /// shifted by one when the sequence has no literal; larger values are new offsets.
        /// </summary>
        private long ResolveOffset(long offsetValue, bool noLiteral)
        {
            if (offsetValue > 3)
            {
                long offset = offsetValue - 3;
                _repeat3 = _repeat2;
                _repeat2 = _repeat1;
                _repeat1 = offset;
                return offset;
            }

            _statistics?.Count(ZstdFeature.RepeatOffset);
            int index = (int)offsetValue - 1 + (noLiteral ? 1 : 0);
            if (index == 0) return _repeat1;

            long resolved = index switch { 1 => _repeat2, 2 => _repeat3, _ => _repeat1 - 1 };
            if (resolved == 0) throw ZstdErrors.Corrupt("a repeat offset resolves to zero.");
            if (index != 1) _repeat3 = _repeat2;
            _repeat2 = _repeat1;
            _repeat1 = resolved;
            return resolved;
        }

        private int CopyLiterals(ReadOnlySpan<byte> literals, Span<byte> output, int written, int capacity)
        {
            if (literals.Length > output.Length - written) throw TooMuchOutput(capacity);
            literals.CopyTo(output[written..]);
            return written + literals.Length;
        }

        /// <summary>
        /// Reads the table of one symbol type according to its compression mode and returns the size of its description.
        /// </summary>
        private int SelectTable(ref FseDecodingTable? current, FseDecodingTable own, FseDecodingTable predefined, int mode,
            ReadOnlySpan<byte> source, int maxSymbol, int maxAccuracyLog, string what)
        {
            switch (mode)
            {
                case 0:
                    current = predefined;
                    _statistics?.Count(ZstdFeature.PredefinedTable);
                    return 0;
                case 1:
                    if (source.IsEmpty) throw ZstdErrors.Corrupt($"the RLE {what} code is missing.");
                    if (source[0] > maxSymbol)
                        throw ZstdErrors.Corrupt($"the RLE {what} code {source[0]} is more than the maximum of {maxSymbol}.");
                    own.BuildRle(source[0]);
                    current = own;
                    _statistics?.Count(ZstdFeature.RleTable);
                    return 1;
                case 2:
                    Span<short> normalized = stackalloc short[ZstdTables.MaxMatchLengthCode + 1];
                    int size = FseDecodingTable.ReadDescription(source, normalized, maxSymbol, maxAccuracyLog,
                        out int symbolCount, out int accuracyLog, what);
                    own.Build(normalized[..symbolCount], accuracyLog);
                    current = own;
                    _statistics?.Count(ZstdFeature.FseTable);
                    return size;
                default:
                    if (current is null) throw ZstdErrors.Corrupt($"the {what} table repeats a previous table but the frame has none.");
                    _statistics?.Count(ZstdFeature.RepeatTable);
                    return 0;
            }
        }

        /// <summary>
        /// Decodes the literals section (section 3.1.1.3.1) into the literals buffer and returns the size of the section.
        /// </summary>
        private int DecodeLiterals(ReadOnlySpan<byte> block, int blockMax, out int literalCount)
        {
            if (block.IsEmpty) throw ZstdErrors.Corrupt("a compressed block is empty.");
            byte first = block[0];
            int type = first & 3;
            int sizeFormat = (first >> 2) & 3;

            if (type <= 1)
            {
                int headerSize;
                int regenerated;
                switch (sizeFormat)
                {
                    case 0 or 2:
                        headerSize = 1;
                        regenerated = first >> 3;
                        break;
                    case 1:
                        if (block.Length < 2) throw ZstdErrors.Corrupt("the literals section header is truncated.");
                        headerSize = 2;
                        regenerated = (first >> 4) + (block[1] << 4);
                        break;
                    default:
                        if (block.Length < 3) throw ZstdErrors.Corrupt("the literals section header is truncated.");
                        headerSize = 3;
                        regenerated = (first >> 4) + (block[1] << 4) + (block[2] << 12);
                        break;
                }

                if (regenerated > blockMax)
                    throw ZstdErrors.Corrupt($"the literals section holds {regenerated} bytes, more than the maximum block size ({blockMax}).");
                literalCount = regenerated;
                if (type == 0)
                {
                    if (block.Length - headerSize < regenerated) throw ZstdErrors.Corrupt("the raw literals are truncated.");
                    block.Slice(headerSize, regenerated).CopyTo(_literals);
                    _statistics?.Count(ZstdFeature.RawLiterals);
                    return headerSize + regenerated;
                }

                if (block.Length - headerSize < 1) throw ZstdErrors.Corrupt("the RLE literals are truncated.");
                _literals.AsSpan(0, regenerated).Fill(block[headerSize]);
                _statistics?.Count(ZstdFeature.RleLiterals);
                return headerSize + 1;
            }

            int size = sizeFormat switch { 0 or 1 => 3, 2 => 4, _ => 5 };
            int sizeBits = sizeFormat switch { 0 or 1 => 10, 2 => 14, _ => 18 };
            if (block.Length < size) throw ZstdErrors.Corrupt("the literals section header is truncated.");
            ulong value = 0;
            for (int i = size - 1; i >= 0; i--) value = (value << 8) | block[i];
            int mask = (1 << sizeBits) - 1;
            int regeneratedSize = (int)(value >> 4) & mask;
            int compressedSize = (int)(value >> (4 + sizeBits)) & mask;
            if (regeneratedSize > blockMax)
                throw ZstdErrors.Corrupt($"the literals section holds {regeneratedSize} bytes, more than the maximum block size ({blockMax}).");
            if (block.Length - size < compressedSize) throw ZstdErrors.Corrupt("the compressed literals are truncated.");

            ReadOnlySpan<byte> data = block.Slice(size, compressedSize);
            if (type == 2)
            {
                int treeSize = _huffman.ReadDescription(data, _statistics);
                _hasHuffman = true;
                data = data[treeSize..];
                _statistics?.Count(ZstdFeature.CompressedLiterals);
            }
            else
            {
                if (!_hasHuffman) throw ZstdErrors.Corrupt("treeless literals reuse a Huffman table but the frame has none yet.");
                _statistics?.Count(ZstdFeature.TreelessLiterals);
            }

            Span<byte> literals = _literals.AsSpan(0, regeneratedSize);
            if (sizeFormat == 0)
            {
                _huffman.DecodeStream(data, literals);
                _statistics?.Count(ZstdFeature.OneStream);
            }
            else
            {
                if (data.Length < 6) throw ZstdErrors.Corrupt("the jump table of the Huffman literals is truncated.");
                int size1 = BinaryPrimitives.ReadUInt16LittleEndian(data);
                int size2 = BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);
                int size3 = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);
                int streams = data.Length - 6;
                int size4 = streams - size1 - size2 - size3;
                if (size4 < 0) throw ZstdErrors.Corrupt("the jump table of the Huffman literals points beyond the literals section.");
                int segment = (regeneratedSize + 3) / 4;
                int last = regeneratedSize - 3 * segment;
                if (last < 0) throw ZstdErrors.Corrupt($"{regeneratedSize} literals are too few for four Huffman streams.");

                int start = 6;
                _huffman.DecodeStream(data.Slice(start, size1), literals[..segment]);
                start += size1;
                _huffman.DecodeStream(data.Slice(start, size2), literals.Slice(segment, segment));
                start += size2;
                _huffman.DecodeStream(data.Slice(start, size3), literals.Slice(2 * segment, segment));
                start += size3;
                _huffman.DecodeStream(data.Slice(start, size4), literals.Slice(3 * segment, last));
                _statistics?.Count(ZstdFeature.FourStreams);
            }

            literalCount = regeneratedSize;
            return size + compressedSize;
        }
    }
}
