using System.IO.Compression;
using Eleris.XisfNet.Compression;

namespace Eleris.XisfNet.Blocks;

/// <summary>
/// A compression codec of XISF data blocks, named as in the <c>compression</c> attribute (without the <c>+sh</c> suffix of byte shuffling,
/// which is applied around the codec). A codec only sees one sub-block at a time.
/// </summary>
internal interface IBlockCodec
{
    /// <summary>The name of the codec in the <c>compression</c> attribute: <c>zlib</c>, <c>lz4</c>, <c>lz4hc</c> or <c>zstd</c>.</summary>
    string Name { get; }

    /// <summary>
    /// Decompresses one sub-block into a destination of exactly the uncompressed size. Data that does not decompress to exactly that size
    /// throws an <see cref="XisfException"/>.
    /// </summary>
    void Decompress(ReadOnlySpan<byte> source, Span<byte> destination);

    /// <summary>
    /// The largest size that <paramref name="compressedLength"/> bytes can decompress to with this codec: a block that announces more is
    /// refused before its output is allocated (a decompression bomb).
    /// </summary>
    long MaxDecompressedSize(long compressedLength);

    /// <summary>The lowest level of the codec; 0 for a codec without levels.</summary>
    int MinLevel { get; }

    /// <summary>The highest level of the codec; 0 for a codec without levels.</summary>
    int MaxLevel { get; }

    /// <summary>The level used when none is asked for; 0 for a codec without levels.</summary>
    int DefaultLevel { get; }

    /// <summary>
    /// Compresses one sub-block, of at most <see cref="BlockCompression.MaxSubblockSize"/> bytes. The level is the one of the codec,
    /// from <see cref="MinLevel"/> to <see cref="MaxLevel"/>.
    /// </summary>
    byte[] Compress(ReadOnlySpan<byte> source, int level);
}

/// <summary>
/// The codecs known to the library. The names of XISF 1.0 are all implemented; the name of a codec that XISF 1.0 does not define makes
/// the data of the blocks that use it unreadable (<see cref="XisfCompressionException"/>), not the file.
/// </summary>
internal static class BlockCodecs
{
    /// <summary>The codec names of XISF 1.0, without the <c>+sh</c> suffix.</summary>
    public static readonly IReadOnlySet<string> StandardNames = new HashSet<string>(StringComparer.Ordinal) { "zlib", "lz4", "lz4hc", "zstd" };

    private static readonly Dictionary<string, IBlockCodec> Registered = new(StringComparer.Ordinal)
    {
        ["zlib"] = ZlibBlockCodec.Instance,
        ["lz4"] = Lz4BlockCodec.Instance,
        ["lz4hc"] = Lz4HcBlockCodec.Instance,
        ["zstd"] = ZstdBlockCodec.Instance,
    };

    /// <summary>
    /// The level of a codec for a level of the codec-independent scale of XISF (1 to 100, linear), or the default level of the codec for
    /// null. A codec without levels gets 0.
    /// </summary>
    public static int NativeLevel(IBlockCodec codec, int? level)
    {
        if (codec.MaxLevel == 0) return 0;
        if (level is not { } l) return codec.DefaultLevel;
        return codec.MinLevel + (int)Math.Round((l - 1) * (codec.MaxLevel - codec.MinLevel) / 99.0, MidpointRounding.AwayFromZero);
    }

    /// <summary>The level of the codec-independent scale that a level of the codec stands for; null for a codec without levels.</summary>
    public static int? NeutralLevel(IBlockCodec codec, int nativeLevel) =>
        codec.MaxLevel == 0
            ? null
            : 1 + (int)Math.Round((nativeLevel - codec.MinLevel) * 99.0 / (codec.MaxLevel - codec.MinLevel), MidpointRounding.AwayFromZero);

    /// <summary>The implementation of a codec, or null when it is not available.</summary>
    public static IBlockCodec? Find(string name) => Registered.GetValueOrDefault(name);
}

/// <summary>The zlib format (RFC 1950) of the <c>zlib</c> codec, with the deflate of the system.</summary>
internal sealed class ZlibBlockCodec : IBlockCodec
{
    public static readonly ZlibBlockCodec Instance = new();

    public string Name => "zlib";

    public void Decompress(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (source.IsEmpty) throw new XisfCompressionException("The zlib data is empty.");
        try
        {
            // A copy: the stream of the system reads from an array. The block is bounded by MaxBlockSize.
            using var input = new MemoryStream(source.ToArray(), writable: false);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            int done = 0;
            while (done < destination.Length)
            {
                int n = zlib.Read(destination[done..]);
                if (n == 0) throw new XisfCompressionException($"The zlib data ends after {done} bytes, before the {destination.Length} announced.");
                done += n;
            }
            Span<byte> probe = stackalloc byte[1];
            if (zlib.Read(probe) != 0)
                throw new XisfCompressionException($"The zlib data holds more than the {destination.Length} bytes announced.");
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            // The stream reads from memory: an IOException is the zlib library refusing the data (ZLibException, "unexpected error code").
            throw new XisfCompressionException($"The zlib data is damaged: {e.Message}", e);
        }
    }

    /// <summary>Deflate expands at most about 1032 times: more announced is a lie, refused before anything is allocated.</summary>
    public long MaxDecompressedSize(long compressedLength) => compressedLength > long.MaxValue / 1032 ? long.MaxValue : compressedLength * 1032 + 1024;

    public int MinLevel => 1;

    public int MaxLevel => 9;

    public int DefaultLevel => 6;

    public byte[] Compress(ReadOnlySpan<byte> source, int level)
    {
        using var output = new MemoryStream();
        var options = new ZLibCompressionOptions { CompressionLevel = Math.Clamp(level, MinLevel, MaxLevel) };
        using (var zlib = new ZLibStream(output, options, leaveOpen: true))
            zlib.Write(source);
        return output.ToArray();
    }
}

/// <summary>The fast LZ4 block format (<c>lz4</c>): raw blocks, without a frame. It has no levels.</summary>
internal sealed class Lz4BlockCodec : IBlockCodec
{
    public static readonly Lz4BlockCodec Instance = new();

    public string Name => "lz4";

    public void Decompress(ReadOnlySpan<byte> source, Span<byte> destination) => Lz4Codec.Decompress(source, destination);

    /// <summary>
    /// A byte of match length extension adds 255 bytes, and a sequence needs at least 3 bytes besides: LZ4 expands at most 255 times.
    /// </summary>
    public long MaxDecompressedSize(long compressedLength) => compressedLength > long.MaxValue / 255 ? long.MaxValue : compressedLength * 255;

    public int MinLevel => 0;

    public int MaxLevel => 0;

    public int DefaultLevel => 0;

    public byte[] Compress(ReadOnlySpan<byte> source, int level)
    {
        // Not cleared: only the part the encoder writes is copied out.
        byte[] buffer = GC.AllocateUninitializedArray<byte>(Lz4Codec.MaxCompressedLength(source.Length));
        int length = Lz4Codec.Compress(source, buffer);
        return buffer.AsSpan(0, length).ToArray();
    }
}

/// <summary>The high compression encoder of LZ4 (<c>lz4hc</c>); the blocks are read like those of <c>lz4</c>.</summary>
internal sealed class Lz4HcBlockCodec : IBlockCodec
{
    public static readonly Lz4HcBlockCodec Instance = new();

    public string Name => "lz4hc";

    public void Decompress(ReadOnlySpan<byte> source, Span<byte> destination) => Lz4Codec.Decompress(source, destination);

    public long MaxDecompressedSize(long compressedLength) => Lz4BlockCodec.Instance.MaxDecompressedSize(compressedLength);

    public int MinLevel => Lz4HighCompression.MinLevel;

    public int MaxLevel => Lz4HighCompression.MaxLevel;

    public int DefaultLevel => Lz4HighCompression.DefaultLevel;

    public byte[] Compress(ReadOnlySpan<byte> source, int level)
    {
        // Not cleared: only the part the encoder writes is copied out.
        byte[] buffer = GC.AllocateUninitializedArray<byte>(Lz4Codec.MaxCompressedLength(source.Length));
        int length = Lz4Codec.CompressHighCompression(source, buffer, Math.Clamp(level, MinLevel, MaxLevel));
        return buffer.AsSpan(0, length).ToArray();
    }
}

/// <summary>Zstandard (<c>zstd</c>): complete frames, with the content size in their header.</summary>
internal sealed class ZstdBlockCodec : IBlockCodec
{
    public static readonly ZstdBlockCodec Instance = new();

    public string Name => "zstd";

    public void Decompress(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        // The decoder refuses a frame that declares more than the destination holds, before decoding, and one whose declared content
        // size differs from what it decodes to.
        int written = ZstdDecoder.Decompress(source, destination);
        if (written != destination.Length)
            throw new XisfCompressionException($"The Zstandard data decompresses to {written} bytes, but {destination.Length} are announced.");
    }

    /// <summary>
    /// The smallest Zstandard block is a run-length block of 4 bytes (3 of header, 1 of value) that stands for up to 128 KiB: at most
    /// 32768 times. The header of a frame only adds to the compressed size.
    /// </summary>
    public long MaxDecompressedSize(long compressedLength) =>
        compressedLength > long.MaxValue / 32768 - 131072 ? long.MaxValue : compressedLength * 32768 + 131072;

    public int MinLevel => ZstdEncoder.MinLevel;

    public int MaxLevel => ZstdEncoder.MaxLevel;

    public int DefaultLevel => ZstdEncoder.DefaultLevel;

    public byte[] Compress(ReadOnlySpan<byte> source, int level) => ZstdEncoder.Compress(source, Math.Clamp(level, MinLevel, MaxLevel));
}
