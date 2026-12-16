namespace Eleris.XisfNet;

/// <summary>Options of <see cref="XisfFile.Save(string, XisfWriteOptions?, XisfSaveMode, CancellationToken)"/> and its overloads.</summary>
/// <param name="Checksum">The checksum written for every data block, or <see cref="XisfChecksumAlgorithm.None"/> (the default, as in
/// PixInsight) for none.</param>
/// <param name="BlockAlignment">The alignment of the attached blocks, in bytes, from 1 (no alignment) to 65535. Each attached block starts
/// at a multiple of it, and the gap is filled with zeros. The default, 4096, is the one of PixInsight.</param>
/// <param name="MaxInlineBlockSize">The largest block, in bytes, written inline in the XML header (encoded in base64) instead of being
/// attached after it, from 0 (never inline) to 65535. The default, 3072, is the one of PixInsight.</param>
/// <param name="CreatorApplication">The value of the <c>XISF:CreatorApplication</c> metadata property: the name of your program. When
/// null, the library writes its own name.</param>
/// <param name="Compression">How the pixels of the images and the blocks of the properties are compressed, or null (the default) for no
/// compression. An image can override it with <see cref="XisfImage.Compression"/>. See <see cref="XisfCompression"/>.</param>
public sealed record XisfWriteOptions(
    XisfChecksumAlgorithm Checksum = XisfChecksumAlgorithm.None,
    int BlockAlignment = 4096,
    int MaxInlineBlockSize = 3072,
    string? CreatorApplication = null,
    XisfCompression? Compression = null)
{
    /// <summary>The default options.</summary>
    public static XisfWriteOptions Default { get; } = new();

    /// <summary>
    /// Signs the header with an XML signature, or null (the default) for none. A signed file needs a checksum on each block outside the
    /// header: when <see cref="Checksum"/> is <see cref="XisfChecksumAlgorithm.None"/>, SHA-256 is used; SHA-1 is refused.
    /// </summary>
    public XisfSigningOptions? Signing { get; init; }

    /// <summary>The size above which a block is divided into compression sub-blocks; only the tests lower it.</summary>
    internal int MaxSubblockSize { get; init; } = Blocks.BlockCompression.MaxSubblockSize;

    internal static XisfWriteOptions Validate(XisfWriteOptions? options)
    {
        if (options is null) return Default;
        if (!Enum.IsDefined(options.Checksum)) throw new ArgumentOutOfRangeException(nameof(options), "Checksum is not a known algorithm.");
        if (options.Signing is not null)
        {
            Signatures.SignatureWriter.Validate(options.Signing, nameof(options));
            if (options.Checksum == XisfChecksumAlgorithm.Sha1)
                throw new ArgumentException("A signed file cannot use SHA-1 checksums: use SHA-256 or stronger.", nameof(options));
            if (options.Checksum == XisfChecksumAlgorithm.None) options = options with { Checksum = XisfChecksumAlgorithm.Sha256 };
        }
        if (options.BlockAlignment is < 1 or > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(options), "BlockAlignment must be between 1 and 65535.");
        if (options.MaxInlineBlockSize is < 0 or > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(options), "MaxInlineBlockSize must be between 0 and 65535.");
        XisfCompression.Validate(options.Compression, nameof(options));
        return options;
    }
}

/// <summary>What a save to a path does when a file already exists there.</summary>
public enum XisfSaveMode
{
    /// <summary>Replace an existing file; create the file otherwise.</summary>
    Overwrite,

    /// <summary>
    /// Never replace anything: fail with <see cref="XisfFileExistsException"/> if something exists at the path, including when it appears
    /// while the file is being written.
    /// </summary>
    CreateNew,
}
