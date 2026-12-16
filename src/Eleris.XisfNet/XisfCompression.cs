namespace Eleris.XisfNet;

/// <summary>The compression codecs of XISF 1.0, written in the <c>compression</c> attribute of a data block.</summary>
public enum XisfCompressionCodec
{
    /// <summary>No compression.</summary>
    None,

    /// <summary>zlib (RFC 1950), the deflate algorithm. Slow to compress, small output; the one every XISF reader supports.</summary>
    Zlib,

    /// <summary>LZ4, the fast mode. Very fast, larger output, no level.</summary>
    Lz4,

    /// <summary>LZ4 high compression (<c>lz4hc</c>): the same format as <see cref="Lz4"/>, read as fast, but slower to write and smaller.</summary>
    Lz4Hc,

    /// <summary>Zstandard. The best compromise between speed and size for most data.</summary>
    Zstd,
}

/// <summary>
/// How the data blocks of a file are compressed when it is written: a codec, an optional byte shuffling step and a level. Set it for a
/// whole file with <see cref="XisfWriteOptions.Compression"/>, or for one image with <see cref="XisfImage.Compression"/>.
/// </summary>
/// <remarks>
/// A block is stored uncompressed when compression does not make it smaller. Blocks above 1 GiB are split into compression sub-blocks.
/// </remarks>
/// <param name="Codec">The codec, or <see cref="XisfCompressionCodec.None"/> for no compression.</param>
/// <param name="Level">
/// The compression level on the codec-independent scale of XISF, from 1 (fastest, largest output) to 100 (slowest, smallest output),
/// or null for the default level of the codec. The scale is mapped linearly onto the levels of each codec: 1 to 9 for zlib, 1 to 12
/// for lz4hc and 1 to 9 for Zstandard. <see cref="XisfCompressionCodec.Lz4"/> has no level and ignores it.
/// </param>
/// <param name="Shuffle">
/// Whether the bytes of the items (the samples of an image, the elements of a vector or a matrix) are regrouped by significance before
/// compressing (the <c>+sh</c> variants of the codecs). It usually makes numeric data, such as 16-bit or floating point pixels,
/// smaller. It has no effect on data of 1-byte items.
/// </param>
public sealed record XisfCompression(XisfCompressionCodec Codec, int? Level = null, bool Shuffle = false)
{
    /// <summary>No compression.</summary>
    public static XisfCompression None { get; } = new(XisfCompressionCodec.None);

    /// <summary>The lowest level of the codec-independent scale.</summary>
    public const int MinLevel = 1;

    /// <summary>The highest level of the codec-independent scale.</summary>
    public const int MaxLevel = 100;

    /// <summary>zlib at its default level, without shuffling.</summary>
    public static XisfCompression Zlib { get; } = new(XisfCompressionCodec.Zlib);

    /// <summary>LZ4 (fast mode), with byte shuffling.</summary>
    public static XisfCompression Lz4 { get; } = new(XisfCompressionCodec.Lz4, Shuffle: true);

    /// <summary>LZ4 high compression at its default level, with byte shuffling.</summary>
    public static XisfCompression Lz4Hc { get; } = new(XisfCompressionCodec.Lz4Hc, Shuffle: true);

    /// <summary>Zstandard at its default level, with byte shuffling.</summary>
    public static XisfCompression Zstd { get; } = new(XisfCompressionCodec.Zstd, Shuffle: true);

    /// <summary>The name of the codec in the <c>compression</c> attribute, without the <c>+sh</c> suffix; null for no compression.</summary>
    internal string? CodecName => Codec switch
    {
        XisfCompressionCodec.Zlib => "zlib",
        XisfCompressionCodec.Lz4 => "lz4",
        XisfCompressionCodec.Lz4Hc => "lz4hc",
        XisfCompressionCodec.Zstd => "zstd",
        _ => null,
    };

    internal bool IsActive => Codec != XisfCompressionCodec.None;

    /// <summary>The compression of a block read from a file, for <see cref="XisfDataBlock.Compression"/>; null for a codec unknown to XISF 1.0.</summary>
    internal static XisfCompression? FromStored(Blocks.BlockCompression? stored)
    {
        if (stored is null || stored.UncompressedSize < 0) return null;
        XisfCompressionCodec? codec = stored.Codec switch
        {
            "zlib" => XisfCompressionCodec.Zlib,
            "lz4" => XisfCompressionCodec.Lz4,
            "lz4hc" => XisfCompressionCodec.Lz4Hc,
            "zstd" => XisfCompressionCodec.Zstd,
            _ => null,
        };
        return codec is { } c ? new XisfCompression(c, Shuffle: stored.Shuffled) : null;
    }

    internal static void Validate(XisfCompression? compression, string parameterName)
    {
        if (compression is null) return;
        if (!Enum.IsDefined(compression.Codec)) throw new ArgumentOutOfRangeException(parameterName, "The compression codec is not a known codec.");
        if (compression.Level is { } level && (level < MinLevel || level > MaxLevel))
            throw new ArgumentOutOfRangeException(parameterName, $"The compression level must be between {MinLevel} and {MaxLevel}.");
    }
}
