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

    /// <summary>Compresses one sub-block. The level is the one of the codec; 0 asks for its default.</summary>
    byte[] Compress(ReadOnlySpan<byte> source, int level);
}

/// <summary>
/// The codecs known to the library. The names of XISF 1.0 are all known, so a file that uses one is recognized; a codec that is not
/// implemented yet makes the data of its blocks unreadable (<see cref="NotSupportedException"/>), not the file. The compression issue
/// (#13) registers here <see cref="Lz4Codec"/> (for <c>lz4</c> and <c>lz4hc</c>) and Zstandard, and plugs <see cref="ByteShuffling"/>
/// into <see cref="BlockCompression"/> for the <c>+sh</c> variants.
/// </summary>
internal static class BlockCodecs
{
    /// <summary>The codec names of XISF 1.0, without the <c>+sh</c> suffix.</summary>
    public static readonly IReadOnlySet<string> StandardNames = new HashSet<string>(StringComparer.Ordinal) { "zlib", "lz4", "lz4hc", "zstd" };

    private static readonly Dictionary<string, IBlockCodec> Registered = new(StringComparer.Ordinal)
    {
        ["zlib"] = ZlibBlockCodec.Instance,
    };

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
        catch (InvalidDataException e)
        {
            throw new XisfCompressionException($"The zlib data is damaged: {e.Message}", e);
        }
    }

    /// <summary>Deflate expands at most about 1032 times: more announced is a lie, refused before anything is allocated.</summary>
    public long MaxDecompressedSize(long compressedLength) => compressedLength > long.MaxValue / 1032 ? long.MaxValue : compressedLength * 1032 + 1024;

    public byte[] Compress(ReadOnlySpan<byte> source, int level)
    {
        using var output = new MemoryStream();
        var options = new ZLibCompressionOptions { CompressionLevel = level is >= 1 and <= 9 ? level : 6 };
        using (var zlib = new ZLibStream(output, options, leaveOpen: true))
            zlib.Write(source);
        return output.ToArray();
    }
}
