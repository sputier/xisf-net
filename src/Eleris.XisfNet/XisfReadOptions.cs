namespace Eleris.XisfNet;

/// <summary>
/// Options of <see cref="XisfFile.Open(string, XisfReadOptions?)"/>, <see cref="XisfFile.Read(string, XisfReadOptions?, CancellationToken)"/> and their
/// overloads. The limits protect a program that reads files it does not control: every size announced by a file is checked against them
/// before anything is allocated for it.
/// </summary>
/// <param name="MaxHeaderSize">The largest XML header, in bytes. The default is 16 MiB; the header of a PixInsight file with a long
/// processing history is about 1 MiB. The header is also refused when its elements are nested deeper than 256 levels.</param>
/// <param name="MaxBlockSize">The largest data block that is held in memory at once, in bytes: an inline or embedded block, a compressed
/// block, the uncompressed size of a compressed block, a property value, and every block loaded by <c>Read</c>. The default is
/// <see cref="Array.MaxLength"/>, the size of the largest .NET array. The pixels of an uncompressed image attached to a file opened with
/// <c>Open</c> are read in chunks and are not bound by it.</param>
/// <param name="MaxPixelCount">The largest number of samples (pixels times channels) of an image. An image that declares more is refused
/// when the file is read. The default is <see cref="Array.MaxLength"/>, the length of the largest array that <c>ReadPixels</c> can return.</param>
/// <param name="MaxInputBytes">The most bytes taken from a stream that cannot seek, which <c>Read(Stream)</c> copies into memory. The
/// default is <see cref="Array.MaxLength"/>.</param>
/// <param name="VerifyChecksums">Whether the <c>checksum</c> attribute of a data block is checked when the block is read. A mismatch throws
/// an <see cref="XisfChecksumException"/>. The default is <c>true</c>.</param>
public sealed record XisfReadOptions(
    int MaxHeaderSize = 16 * 1024 * 1024,
    long MaxBlockSize = 2_147_483_591L,
    long MaxPixelCount = 2_147_483_591L,
    long MaxInputBytes = 2_147_483_591L,
    bool VerifyChecksums = true)
{
    /// <summary>The default options.</summary>
    public static XisfReadOptions Default { get; } = new();

    /// <summary>The largest <see cref="MaxPixelCount"/>: sizes in bytes of images up to it never overflow.</summary>
    internal const long MaxPixelCountLimit = long.MaxValue / 64;

    /// <summary>Refuses limits that no file could satisfy: they are mistakes of the caller, not faults of the file.</summary>
    internal static XisfReadOptions Validate(XisfReadOptions? options)
    {
        if (options is null) return Default;
        if (options.MaxHeaderSize < 1) throw new ArgumentOutOfRangeException(nameof(options), "MaxHeaderSize must be at least 1.");
        if (options.MaxBlockSize < 0) throw new ArgumentOutOfRangeException(nameof(options), "MaxBlockSize cannot be negative.");
        if (options.MaxPixelCount is < 1 or > MaxPixelCountLimit)
            throw new ArgumentOutOfRangeException(nameof(options), $"MaxPixelCount must be between 1 and {MaxPixelCountLimit}.");
        if (options.MaxInputBytes < 0) throw new ArgumentOutOfRangeException(nameof(options), "MaxInputBytes cannot be negative.");
        return options;
    }
}
