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

    private static long ParseSize(string text, string what, string context)
    {
        if (!ulong.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong value) || value > long.MaxValue)
            throw new XisfException($"{context}: the {what} '{text}' is not a valid size.");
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
    public bool IsAvailable => UncompressedSize >= 0 && !Shuffled && BlockCodecs.Find(Codec) is not null;

    /// <summary>Throws the <see cref="NotSupportedException"/> that says why the block cannot be decompressed.</summary>
    public void ThrowUnavailable(string context)
    {
        if (UncompressedSize < 0)
            throw new NotSupportedException($"{context}: the compression codec '{Codec}' is not a codec of XISF 1.0.");
        if (BlockCodecs.Find(Codec) is null)
            throw new NotSupportedException($"{context}: the compression codec '{Codec}' is not supported by this version of the library.");
        throw new NotSupportedException($"{context}: byte shuffling ('{Codec}+sh') is not supported by this version of the library.");
    }

    /// <summary>Decompresses the stored bytes of a block.</summary>
    public byte[] Decompress(ReadOnlySpan<byte> stored, string context)
    {
        if (!IsAvailable) ThrowUnavailable(context);
        IBlockCodec codec = BlockCodecs.Find(Codec)!;
        if (UncompressedSize > Array.MaxLength)
            throw new XisfException($"{context}: the block decompresses to {UncompressedSize} bytes, more than an array can hold.");
        // Every sub-block is checked against what its codec can produce, before the output is allocated.
        foreach (var (compressed, uncompressed) in Subblocks ?? [(stored.Length, UncompressedSize)])
            if (compressed != uncompressed && uncompressed > codec.MaxDecompressedSize(compressed))
                throw new XisfCompressionException($"{context}: {compressed} bytes of {Codec} data cannot decompress to the {uncompressed} bytes announced.");
        // The sizes fit in an int: they add up to UncompressedSize, at most Array.MaxLength, and the compressed ones to stored.Length.
        var output = new byte[UncompressedSize];
        if (Subblocks is null)
        {
            codec.Decompress(stored, output);
            return output;
        }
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
        return output;
    }

    /// <summary>
    /// Decompresses a sub-block. One whose compressed and uncompressed lengths are equal is stored as it is (XISF 1.0 revision 2); older
    /// writers could produce a compressed sub-block of that length, so zlib, whose streams are checked, is tried first.
    /// </summary>
    private static void DecompressSubblock(IBlockCodec codec, ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (source.Length == destination.Length)
        {
            if (codec.Name == "zlib")
            {
                try
                {
                    codec.Decompress(source, destination);
                    return;
                }
                catch (XisfException)
                {
                    // Not a zlib stream of that length: the sub-block is stored uncompressed.
                }
            }
            source.CopyTo(destination);
            return;
        }
        codec.Decompress(source, destination);
    }

    /// <summary>Compresses a block in one piece with a codec. Used by the writer; byte shuffling is added by #13.</summary>
    public static (byte[] Data, BlockCompression Compression) Compress(ReadOnlySpan<byte> data, string codecName, int level)
    {
        IBlockCodec codec = BlockCodecs.Find(codecName)
            ?? throw new NotSupportedException($"The compression codec '{codecName}' is not supported by this version of the library.");
        byte[] compressed = codec.Compress(data, level);
        return (compressed, new BlockCompression(codec.Name, false, data.Length, 1, null));
    }
}
