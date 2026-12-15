namespace Eleris.XisfNet.Compression;

/// <summary>The exceptions of the Zstandard codec.</summary>
internal static class ZstdErrors
{
    /// <summary>Corrupt or truncated data; <paramref name="detail"/> starts in lower case and ends with a period.</summary>
    public static XisfCompressionException Corrupt(string detail) => new($"The Zstandard data is corrupt: {detail}");

    /// <summary>The decompressed data does not fit in the buffer given for it.</summary>
    public static XisfCompressionException OutputTooSmall(int capacity) =>
        new($"The Zstandard data decompresses to more than the {capacity} bytes of the output buffer.");
}
