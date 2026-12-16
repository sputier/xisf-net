using System.Globalization;
using Eleris.XisfNet.Compression;

namespace Eleris.XisfNet.Blocks;

/// <summary>
/// The <c>compression</c> attribute of a data block, <c>codec:uncompressed-size[:item-size]</c>, with its optional <c>subblocks</c>
/// attribute, <c>compressed,uncompressed:compressed,uncompressed:...</c>.
/// </summary>
internal sealed class BlockCompression
{
    private BlockCompression(string codec, bool shuffled, long uncompressedSize, int itemSize, IReadOnlyList<(long Compressed, long Uncompressed)>? subblocks)
    {
        Codec = codec;
        Shuffled = shuffled;
        UncompressedSize = uncompressedSize;
        ItemSize = itemSize;
        Subblocks = subblocks;
    }

    /// <summary>The codec, without the <c>+sh</c> suffix.</summary>
    public string Codec { get; }

    /// <summary>Whether the bytes were shuffled by item before compression (<c>+sh</c>).</summary>
    public bool Shuffled { get; }

    public long UncompressedSize { get; }

    /// <summary>The size of the items for byte shuffling; 1 when not shuffled.</summary>
    public int ItemSize { get; }

    /// <summary>The sub-blocks, or null when the block is compressed in one piece.</summary>
    public IReadOnlyList<(long Compressed, long Uncompressed)>? Subblocks { get; }

    /// <summary>Parses the attributes; <paramref name="context"/> names the element in the messages.</summary>
    public static BlockCompression Parse(string compression, string? subblocks, string context, XisfReadOptions options)
    {
        string[] parts = compression.Split(':');
        if (parts.Length < 2 || parts[0].Trim().Length == 0)
            throw new XisfException($"{context}: the compression attribute '{compression}' is not codec:uncompressed-size[:item-size].");
        string codec = parts[0].Trim();
        bool shuffled = codec.EndsWith("+sh", StringComparison.Ordinal);
        if (shuffled) codec = codec[..^3];
        // The parameters of a codec that XISF 1.0 does not define are its own: the block is unavailable, the file is not damaged.
        if (!BlockCodecs.StandardNames.Contains(codec)) return new BlockCompression(parts[0].Trim(), false, -1, 1, null);
        if (parts.Length != (shuffled ? 3 : 2))
            throw new XisfException($"{context}: the compression attribute '{compression}' is not codec:uncompressed-size[:item-size].");
        long size = ParseSize(parts[1], "uncompressed size", context);
        if (size > options.MaxBlockSize)
            throw new XisfLimitExceededException(
                $"{context}: the block decompresses to {size} bytes, more than MaxBlockSize ({options.MaxBlockSize}).", nameof(options.MaxBlockSize));
        int itemSize = 1;
        if (parts.Length == 3)
        {
            long item = ParseSize(parts[2], "item size", context);
            if (item is < 1 or > 1024) throw new XisfException($"{context}: the item size {item} of the compression attribute is not valid.");
            itemSize = (int)item;
        }

        List<(long, long)>? list = null;
        if (subblocks is not null)
        {
            list = [];
            long total = 0;
            foreach (string item in subblocks.Split(':'))
            {
                string[] pair = item.Split(',');
                if (pair.Length != 2) throw new XisfException($"{context}: the subblocks attribute '{subblocks}' is not compressed,uncompressed:... .");
                long c = ParseSize(pair[0], "sub-block size", context), u = ParseSize(pair[1], "sub-block size", context);
                if (c == 0 || u == 0) throw new XisfException($"{context}: the sub-block '{item}' has a length of 0.");
                if (u > size - total)
                    throw new XisfException($"{context}: the sub-blocks decompress to more than the {size} bytes the compression attribute announces.");
                total += u;
                list.Add((c, u));
            }
            if (total != size)
                throw new XisfException($"{context}: the sub-blocks decompress to {total} bytes, but the compression attribute announces {size}.");
        }
        return new BlockCompression(codec, shuffled, size, itemSize, list);
    }

    /// <summary>
    /// A size or a position of a block attribute (<c>compression</c>, <c>subblocks</c>, <c>location="attachment:..."</c>): decimal digits,
    /// at most <see cref="long.MaxValue"/>.
    /// </summary>
    internal static long ParseSize(string text, string what, string context)
    {
        if (!ulong.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong value) || value > long.MaxValue)
            throw new XisfException($"{context}: the {what} '{XisfText.Shorten(text)}' is not a valid size: decimal digits, at most {long.MaxValue}.");
        return (long)value;
    }

    /// <summary>The value of the <c>compression</c> attribute.</summary>
    public string Format() =>
        Shuffled
            ? $"{Codec}+sh:{UncompressedSize.ToString(CultureInfo.InvariantCulture)}:{ItemSize.ToString(CultureInfo.InvariantCulture)}"
            : $"{Codec}:{UncompressedSize.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The value of the <c>subblocks</c> attribute, or null.</summary>
    public string? FormatSubblocks() =>
        Subblocks is null ? null : string.Join(':', Subblocks.Select(s => FormattableString.Invariant($"{s.Compressed},{s.Uncompressed}")));

    /// <summary>Whether this version of the library can decompress the block.</summary>
    public bool IsAvailable => UncompressedSize >= 0 && BlockCodecs.Find(Codec) is not null;

    /// <summary>Throws the <see cref="NotSupportedException"/> that says why the block cannot be decompressed.</summary>
    public void ThrowUnavailable(string context)
    {
        // The codec comes from the file: its name is shortened and escaped as in the messages of XisfException.
        if (UncompressedSize < 0)
            throw new NotSupportedException(XisfException.Bounded($"{context}: the compression codec '{Codec}' is not a codec of XISF 1.0."));
        throw new NotSupportedException(XisfException.Bounded($"{context}: the compression codec '{Codec}' is not supported by this version of the library."));
    }

    /// <summary>The size above which the writer splits a block into sub-blocks: 1 GiB, below the input limit of every codec.</summary>
    public const int MaxSubblockSize = 1 << 30;

    /// <summary>
    /// Checks, from the sizes alone, that <paramref name="storedLength"/> bytes can decompress to the size announced: the sub-blocks add up
    /// to the block, and each asks no more than its codec can produce. Called before anything is allocated for the output, also by the
    /// readers of pixels before they allocate their result: a few bytes cannot make them ask for gigabytes.
    /// </summary>
    public void CheckFeasible(long storedLength, string context, XisfReadOptions options)
    {
        if (!IsAvailable) ThrowUnavailable(context);
        IBlockCodec codec = BlockCodecs.Find(Codec)!;
        if (UncompressedSize > Array.MaxLength)
            throw new XisfException($"{context}: the block decompresses to {UncompressedSize} bytes, more than an array can hold.");
        long held = 0;
        foreach (var (compressed, _) in Subblocks ?? [(storedLength, 0L)])
        {
            if (compressed > storedLength - held) throw new XisfException($"{context}: the sub-blocks hold more bytes than the block.");
            held += compressed;
        }
        if (held != storedLength) throw new XisfException($"{context}: the sub-blocks hold {held} bytes, but the block has {storedLength}.");
        foreach (var (compressed, uncompressed) in Subblocks ?? [(storedLength, UncompressedSize)])
            if (compressed != uncompressed && uncompressed > codec.MaxDecompressedSize(compressed))
                throw new XisfCompressionException($"{context}: {compressed} bytes of {Codec} data cannot decompress to the {uncompressed} bytes announced.");
        // The ratio of the whole block: a sub-block of a large block may legitimately be much smaller than the others.
        long ratio = options.MaxDecompressionRatio;
        // The block holds at least the decompressed size divided by the ratio, rounded up.
        if (ratio > 0 && UncompressedSize > XisfReadOptions.RatioFloor
            && storedLength < UncompressedSize / ratio + (UncompressedSize % ratio == 0 ? 0 : 1))
            throw new XisfLimitExceededException(
                $"{context}: {storedLength} bytes of {Codec} data decompress to {UncompressedSize} bytes, a ratio above MaxDecompressionRatio ({ratio}).",
                nameof(XisfReadOptions.MaxDecompressionRatio));
    }

    /// <summary>Decompresses the stored bytes of a block.</summary>
    public byte[] Decompress(ReadOnlySpan<byte> stored, string context, XisfReadOptions options)
    {
        CheckFeasible(stored.Length, context, options);
        IBlockCodec codec = BlockCodecs.Find(Codec)!;
        // The sizes fit in an int: they add up to UncompressedSize, at most Array.MaxLength, and the compressed ones to stored.Length.
        // Not cleared: every codec fills its destination exactly or throws (an incomplete block is an error), and a sub-block stored
        // as it is is copied over its whole length, so every byte is written before the array is returned.
        var output = GC.AllocateUninitializedArray<byte>((int)UncompressedSize);
        if (Subblocks is null)
        {
            // A block without sub-blocks is one sub-block (section 10.6.1): stored as it is when its two lengths are equal.
            DecompressSubblock(codec, stored, output);
        }
        else
        {
            long inPosition = 0, outPosition = 0;
            foreach (var (compressed, uncompressed) in Subblocks)
            {
                if (compressed > stored.Length - inPosition)
                    throw new XisfException($"{context}: the sub-blocks hold more bytes than the block.");
                DecompressSubblock(codec, stored.Slice((int)inPosition, (int)compressed), output.AsSpan((int)outPosition, (int)uncompressed));
                inPosition += compressed;
                outPosition += uncompressed;
            }
            if (inPosition != stored.Length)
                throw new XisfException($"{context}: the sub-blocks hold {inPosition} bytes, but the block has {stored.Length}.");
        }
        if (!Shuffled || ItemSize == 1) return output;
        // The shuffling is applied to the whole block before it is divided into sub-blocks.
        var unshuffled = GC.AllocateUninitializedArray<byte>(output.Length);   // Unshuffle writes every byte
        ByteShuffling.Unshuffle(output, unshuffled, ItemSize);
        return unshuffled;
    }

    // ---- Units: the parts of the data that can be decoded on their own ----

    /// <summary>
    /// Whether a part of the data can be decoded without the rest: the block is divided into several sub-blocks that each hold a run of
    /// the data as it is. Byte shuffling (<c>+sh</c>) is applied to the whole block before it is divided (section 10.6.1): sub-block 1 then
    /// holds bytes of every item, and a run of items spreads over as many places of the block as an item has bytes, so a shuffled block is
    /// one unit, decoded whole. A block of one sub-block, or none, is one unit as well.
    /// </summary>
    public bool DecodesByUnit => Subblocks is { Count: > 1 } && (!Shuffled || ItemSize == 1);

    private sealed record Starts(long[] Data, long[] Stored);

    private Starts? _starts;

    /// <summary>The start of every unit, in the decompressed data then in the stored bytes, each followed by the total; built once.</summary>
    private Starts GetStarts()
    {
        if (Volatile.Read(ref _starts) is { } known) return known;
        var list = Subblocks!;
        var data = new long[list.Count + 1];
        var stored = new long[list.Count + 1];
        for (int i = 0; i < list.Count; i++)
        {
            stored[i + 1] = stored[i] + list[i].Compressed;
            data[i + 1] = data[i] + list[i].Uncompressed;
        }
        // One immutable object, published in one write: a reader sees both arrays complete or neither.
        return Interlocked.CompareExchange(ref _starts, new Starts(data, stored), null) ?? _starts!;
    }

    /// <summary>The unit that holds the byte <paramref name="offset"/> of the decompressed data.</summary>
    public int UnitAt(long offset)
    {
        if (!DecodesByUnit) return 0;
        var starts = GetStarts().Data;
        int index = Array.BinarySearch(starts, offset);
        if (index < 0) index = ~index - 1;
        return Math.Clamp(index, 0, starts.Length - 2);
    }

    /// <summary>Where a unit is in the decompressed data, and its size.</summary>
    public (long Start, long Length) UnitData(int unit)
    {
        if (!DecodesByUnit) return (0, UncompressedSize);
        var data = GetStarts().Data;
        return (data[unit], data[unit + 1] - data[unit]);
    }

    /// <summary>Where a unit is in the stored bytes, and its size.</summary>
    public (long Start, long Length) UnitStored(int unit)
    {
        var stored = GetStarts().Stored;
        return (stored[unit], stored[unit + 1] - stored[unit]);
    }

    /// <summary>Decompresses one unit of a block that <see cref="DecodesByUnit"/>, from the stored bytes of that unit alone.</summary>
    public byte[] DecompressUnit(int unit, ReadOnlySpan<byte> storedUnit)
    {
        var (_, length) = UnitData(unit);
        IBlockCodec codec = BlockCodecs.Find(Codec)!;
        // The sizes were checked by CheckFeasible, and the codec fills its destination exactly or throws.
        var output = GC.AllocateUninitializedArray<byte>((int)length);
        DecompressSubblock(codec, storedUnit, output);
        return output;
    }

    /// <summary>
    /// Decompresses a sub-block. One whose compressed and uncompressed lengths are equal is stored as it is (XISF 1.0 revision 2); older
    /// writers could produce a compressed sub-block of that length, so zlib and Zstandard, whose data is checked, are tried first. The
    /// LZ4 format has no check: such a sub-block is always copied, as PixInsight does.
    /// </summary>
    private static void DecompressSubblock(IBlockCodec codec, ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (source.Length == destination.Length)
        {
            if (codec.Name is "zlib" or "zstd")
            {
                try
                {
                    codec.Decompress(source, destination);
                    return;
                }
                catch (XisfException)
                {
                    // Not data of that codec for that length: the sub-block is stored uncompressed.
                }
            }
            source.CopyTo(destination);
            return;
        }
        codec.Decompress(source, destination);
    }

    /// <summary>
    /// Compresses a block, shuffled by <paramref name="itemSize"/> when <paramref name="shuffle"/> is set. A block larger than
    /// <paramref name="maxSubblockSize"/> is divided into sub-blocks, and a sub-block that does not get smaller is stored as it is.
    /// Returns null when the result is not smaller than the block: it is then better stored uncompressed.
    /// </summary>
    /// <param name="data">The block, in little-endian order.</param>
    /// <param name="codecName">The codec, without <c>+sh</c>.</param>
    /// <param name="level">The level of the codec, from its minimum to its maximum.</param>
    /// <param name="shuffle">Whether to shuffle the bytes by item first.</param>
    /// <param name="itemSize">The size of the items, for the shuffling.</param>
    /// <param name="maxSubblockSize">The size above which the block is divided into sub-blocks.</param>
    public static (byte[] Data, BlockCompression Compression)? Compress(
        byte[] data, string codecName, int level, bool shuffle, int itemSize, int maxSubblockSize = MaxSubblockSize)
    {
        IBlockCodec codec = BlockCodecs.Find(codecName)
            ?? throw new NotSupportedException($"The compression codec '{codecName}' is not supported by this version of the library.");
        if (data.Length == 0) return null;
        // Shuffling items of one byte changes nothing: the plain codec is written.
        shuffle &= itemSize is > 1 and <= 1024;
        byte[] input = data;
        if (shuffle)
        {
            input = GC.AllocateUninitializedArray<byte>(data.Length);   // Shuffle writes every byte
            ByteShuffling.Shuffle(data, input, itemSize);
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSubblockSize, 1);
        // Sub-blocks of whole items (the shuffling covers the whole block, the alignment is only kept tidy).
        int chunk = shuffle && maxSubblockSize >= itemSize ? maxSubblockSize / itemSize * itemSize : maxSubblockSize;

        var pieces = new List<byte[]>();
        var subblocks = new List<(long, long)>();
        long total = 0;
        for (long offset = 0; offset < input.Length; offset += chunk)
        {
            int length = (int)Math.Min(chunk, input.Length - offset);
            var part = input.AsSpan((int)offset, length);
            byte[] compressed = codec.Compress(part, level);
            // A sub-block that does not shrink is stored as it is; its two sizes are then equal.
            if (compressed.Length >= length) compressed = part.ToArray();
            pieces.Add(compressed);
            subblocks.Add((compressed.Length, length));
            total += compressed.Length;
        }
        if (total >= data.Length) return null;

        byte[] stored;
        if (pieces.Count == 1)
        {
            stored = pieces[0];
        }
        else
        {
            stored = new byte[total];
            int position = 0;
            foreach (var piece in pieces)
            {
                piece.CopyTo(stored, position);
                position += piece.Length;
            }
        }
        return (stored, new BlockCompression(codec.Name, shuffle, data.Length, shuffle ? itemSize : 1, pieces.Count == 1 ? null : subblocks));
    }
}
