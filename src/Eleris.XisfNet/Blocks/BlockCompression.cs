using System.Globalization;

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
        if (parts.Length is < 2 or > 3)
            throw new XisfException($"{context}: the compression attribute '{compression}' is not codec:uncompressed-size[:item-size].");
        string codec = parts[0].Trim();
        bool shuffled = codec.EndsWith("+sh", StringComparison.Ordinal);
        if (shuffled) codec = codec[..^3];
        if (!BlockCodecs.StandardNames.Contains(codec))
            throw new XisfException($"{context}: the compression codec '{parts[0]}' is not a codec of XISF 1.0.");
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
        else if (shuffled)
        {
            throw new XisfException($"{context}: the codec '{parts[0]}' shuffles bytes, but the compression attribute gives no item size.");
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
                total = checked(total + u);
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

    /// <summary>Decompresses the stored bytes of a block.</summary>
    public byte[] Decompress(ReadOnlySpan<byte> stored, string context)
    {
        IBlockCodec codec = BlockCodecs.Find(Codec)
            ?? throw new NotSupportedException($"{context}: the compression codec '{Codec}' is not supported by this version of the library.");
        if (Shuffled)
            throw new NotSupportedException($"{context}: byte shuffling ('{Codec}+sh') is not supported by this version of the library.");
        if (UncompressedSize > Array.MaxLength)
            throw new XisfException($"{context}: the block decompresses to {UncompressedSize} bytes, more than an array can hold.");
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
            codec.Decompress(stored.Slice((int)inPosition, (int)compressed), output.AsSpan((int)outPosition, (int)uncompressed));
            inPosition += compressed;
            outPosition += uncompressed;
        }
        if (inPosition != stored.Length)
            throw new XisfException($"{context}: the sub-blocks hold {inPosition} bytes, but the block has {stored.Length}.");
        return output;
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
