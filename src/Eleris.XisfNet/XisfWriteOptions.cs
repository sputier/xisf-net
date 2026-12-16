namespace Eleris.XisfNet;

/// <summary>
/// Options of <see cref="XisfFile.Save(string, XisfWriteOptions?, XisfSaveMode, CancellationToken)"/> and its overloads. Set them with an
/// object initializer, or derive them from <see cref="Default"/> with a <c>with</c> expression. They are checked when they are passed to a
/// method: a value out of its range throws an <see cref="ArgumentException"/> named <c>options</c>.
/// </summary>
public sealed record XisfWriteOptions
{
    /// <summary>Options with the default values, the same as <see cref="Default"/>.</summary>
    public XisfWriteOptions() { }

    /// <summary>
    /// The algorithm of the checksum written for every data block, or <see cref="XisfChecksumAlgorithm.None"/> (the default, as in
    /// PixInsight) for none.
    /// </summary>
    public XisfChecksumAlgorithm ChecksumAlgorithm { get; init; } = XisfChecksumAlgorithm.None;

    /// <summary>
    /// The alignment of the attached blocks, in bytes, from 1 (no alignment) to 65535. Each attached block starts at a multiple of it, and
    /// the gap is filled with zeros. The default, 4096, is the one of PixInsight.
    /// </summary>
    public int BlockAlignment { get; init; } = 4096;

    /// <summary>
    /// The largest block, in bytes, written inline in the XML header (encoded in base64) instead of being attached after it, from 0
    /// (never inline) to 65535. The default, 3072, is the one of PixInsight.
    /// </summary>
    public int MaxInlineBlockSize { get; init; } = 3072;

    /// <summary>
    /// The value of the <c>XISF:CreatorApplication</c> metadata property: the name and version of your program, as section 11.4.1 asks
    /// (<c>My Stacker 2.1</c>). When null (the default), the library writes its own name and version. An empty or blank value makes a save
    /// throw an <see cref="InvalidOperationException"/>.
    /// </summary>
    public string? CreatorApplication { get; init; }

    /// <summary>
    /// How the pixels of the images and the blocks of the properties are compressed, or null (the default) for no compression. An image
    /// can override it with <see cref="XisfImage.Compression"/>. See <see cref="XisfCompression"/>.
    /// </summary>
    public XisfCompression? Compression { get; init; }

    /// <summary>The default options.</summary>
    public static XisfWriteOptions Default { get; } = new();

    /// <summary>
    /// Signs the header with an XML signature, or null (the default) for none. A signed file needs a checksum on each block outside the
    /// header: when <see cref="ChecksumAlgorithm"/> is <see cref="XisfChecksumAlgorithm.None"/>, SHA-256 is used; SHA-1 is refused.
    /// </summary>
    public XisfSigningOptions? Signing { get; init; }

    /// <summary>The size above which a block is divided into compression sub-blocks; only the tests lower it.</summary>
    internal int MaxSubblockSize { get; init; } = Blocks.BlockCompression.MaxSubblockSize;

    internal static XisfWriteOptions Validate(XisfWriteOptions? options)
    {
        if (options is null) return Default;
        if (!Enum.IsDefined(options.ChecksumAlgorithm)) throw new ArgumentOutOfRangeException(nameof(options), "ChecksumAlgorithm is not a known algorithm.");
        if (options.Signing is not null)
        {
            Signatures.SignatureWriter.Validate(options.Signing, nameof(options));
            if (options.ChecksumAlgorithm == XisfChecksumAlgorithm.Sha1)
                throw new ArgumentException("A signed file cannot use SHA-1 checksums: use SHA-256 or stronger.", nameof(options));
            if (options.ChecksumAlgorithm == XisfChecksumAlgorithm.None) options = options with { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 };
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
