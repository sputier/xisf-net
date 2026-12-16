namespace Eleris.XisfNet;

/// <summary>
/// Options of <see cref="XisfFile.Open(string, XisfReadOptions?, CancellationToken)"/>, <see cref="XisfFile.Read(string, XisfReadOptions?, CancellationToken)"/> and their
/// overloads. The limits protect a program that reads files it does not control: every size announced by a file is checked against them
/// before anything is allocated for it.
/// </summary>
/// <param name="MaxHeaderSize">The largest XML header, in bytes. The default is 16 MiB; the header of a PixInsight file with a long
/// processing history is about 1 MiB.</param>
/// <param name="MaxBlockSize">The largest data block that is held in memory at once, in bytes: an inline or embedded block, a compressed
/// block, the uncompressed size of a compressed block, a property value, and every block loaded by <c>Read</c>. The default is
/// <see cref="Array.MaxLength"/>, the size of the largest .NET array. The pixels of an uncompressed image attached to a file opened with
/// <c>Open</c> are read in chunks and are not bound by it.</param>
/// <param name="MaxPixelCount">The largest number of samples (pixels times channels) of an image. An image that declares more is refused
/// when the file is read. The default is <see cref="Array.MaxLength"/>, the length of the largest array that <c>ReadPixels</c> can return.</param>
/// <param name="MaxInputBytes">The most bytes taken from a stream that cannot seek, which <c>Read(Stream)</c> copies into memory. The
/// default is <see cref="Array.MaxLength"/>.</param>
/// <param name="MaxTotalDecodedBytes">The most bytes that the blocks of one file may hold in memory together: the values of the properties,
/// and every block that <c>Read</c> loads (with the compressed bytes of a compressed block). The default is 4 GiB. Reading the pixels of
/// a file opened with <c>Open</c> is bound by <paramref name="MaxBlockSize"/> per call, not by this total.</param>
/// <param name="MaxXmlDepth">The deepest nesting of elements accepted in the XML header, refused as soon as the parser reaches it. XISF headers use
/// 4 or 5 levels; the default is 256.</param>
/// <param name="VerifyChecksums">Whether the <c>checksum</c> attribute of a data block is checked when the block is read. A mismatch throws
/// an <see cref="XisfChecksumException"/>. The default is <c>true</c>.</param>
public sealed record XisfReadOptions(
    int MaxHeaderSize = 16 * 1024 * 1024,
    long MaxBlockSize = 2_147_483_591L,
    long MaxPixelCount = 2_147_483_591L,
    long MaxInputBytes = 2_147_483_591L,
    bool VerifyChecksums = true,
    long MaxTotalDecodedBytes = 4L * 1024 * 1024 * 1024,
    int MaxXmlDepth = 256)
{
    /// <summary>The default options.</summary>
    public static XisfReadOptions Default { get; } = new();

    /// <summary>
    /// Fetches the resources of the <c>url(...)</c> locations of a distributed unit. The library never accesses a network or a URL by
    /// itself: without a resolver (the default), a block in a URL throws an <see cref="XisfExternalBlockException"/> when it is read. The
    /// resolver receives an absolute URI, never a <c>file:</c> one, and returns a readable stream of the resource, which the library
    /// disposes with the file. A stream that cannot seek is copied into memory, up to <see cref="MaxInputBytes"/>. The synchronous
    /// methods of the library wait for the resolver. The URI comes from the file: check it before fetching it (scheme, host).
    /// </summary>
    public Func<Uri, CancellationToken, ValueTask<Stream>>? UrlResolver { get; init; }

    /// <summary>
    /// The directories, besides the one of the header, from which the <c>path(...)</c> locations of a distributed unit may be read. By
    /// default (null or empty), a block path must stay inside the directory of the header file (or its subdirectories): a path that goes
    /// up (<c>..</c>), an absolute path elsewhere, a network (UNC) path or a link that leads out of it is refused with an
    /// <see cref="XisfExternalBlockException"/>. Device paths (<c>\\.\</c>, <c>\\?\</c>) and reserved Windows names (<c>CON</c>,
    /// <c>NUL</c>...) are always refused. Each directory must be a fully qualified path.
    /// </summary>
    public IReadOnlyList<string>? AllowedBlockDirectories { get; init; }

    /// <summary>
    /// The most elements read from the block index of an XISF data blocks file (<c>.xisb</c>), free elements included; it also bounds the
    /// number of nodes of the index. The default is 65536.
    /// </summary>
    public int MaxBlockIndexElements { get; init; } = 65536;

    /// <summary>
    /// The most external files and resources of a distributed unit open at once: a header that points to more distinct files cannot
    /// exhaust the file handles of the process. <c>Read</c> closes the files that hold a single block once it is loaded, so it is bound
    /// by the data blocks files only, and so are the property values read by <c>Open</c>; the images of a file opened with <c>Open</c>
    /// keep their files open until it is disposed. The default is 256.
    /// </summary>
    public int MaxExternalResources { get; init; } = 256;

    /// <summary>
    /// The most characters that resolving the <c>Reference</c> elements of the header may add to it, counting every copy of a referenced
    /// element (its names, attribute values and text, and a small fixed weight per element). A header of a few kilobytes cannot make
    /// the reader build a tree of gigabytes by pointing many references at one large element. The default is 64 Mi characters.
    /// </summary>
    public long MaxReferenceExpansion { get; init; } = 64L * 1024 * 1024;

    /// <summary>
    /// The most cells of the tables of a file (<c>Table</c> elements, section 11.3), all tables together. Each cell becomes an object in
    /// memory: the limit keeps a header made of many small cells, or of References that copy a table many times, from taking more
    /// memory than its size suggests. The values in data blocks are also bound by <see cref="MaxTotalDecodedBytes"/>. The default is
    /// 4 Mi cells.
    /// </summary>
    public long MaxTableCells { get; init; } = 4L * 1024 * 1024;

    /// <summary>
    /// Whether the read fails with an <see cref="XisfSignatureException"/> unless the header is signed and its signature is
    /// <see cref="XisfSignatureStatus.Valid"/>, checked with <see cref="SignatureVerification"/>, before any data block is read. Since
    /// valid needs a trusted key, set <see cref="XisfSignatureVerificationOptions.PublicKey"/> or
    /// <see cref="XisfSignatureVerificationOptions.TrustValidator"/> there. It needs <see cref="VerifyChecksums"/>. False by default.
    /// </summary>
    public bool RequireValidSignature { get; init; }

    /// <summary>The key, trust validator and algorithms of the check of <see cref="RequireValidSignature"/>; null for the defaults.</summary>
    public XisfSignatureVerificationOptions? SignatureVerification { get; init; }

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
        if (options.MaxTotalDecodedBytes < 0) throw new ArgumentOutOfRangeException(nameof(options), "MaxTotalDecodedBytes cannot be negative.");
        if (options.MaxXmlDepth < 2) throw new ArgumentOutOfRangeException(nameof(options), "MaxXmlDepth must be at least 2.");
        if (options.RequireValidSignature && !options.VerifyChecksums)
            throw new ArgumentException("RequireValidSignature needs VerifyChecksums: a signature protects the data blocks through their checksums.", nameof(options));
        if (options.MaxInputBytes < 0) throw new ArgumentOutOfRangeException(nameof(options), "MaxInputBytes cannot be negative.");
        if (options.MaxBlockIndexElements < 1) throw new ArgumentOutOfRangeException(nameof(options), "MaxBlockIndexElements must be at least 1.");
        if (options.MaxReferenceExpansion < 0) throw new ArgumentOutOfRangeException(nameof(options), "MaxReferenceExpansion cannot be negative.");
        if (options.MaxTableCells < 0) throw new ArgumentOutOfRangeException(nameof(options), "MaxTableCells cannot be negative.");
        if (options.MaxExternalResources < 1) throw new ArgumentOutOfRangeException(nameof(options), "MaxExternalResources must be at least 1.");
        if (options.AllowedBlockDirectories is { } directories)
            foreach (string directory in directories)
                if (string.IsNullOrEmpty(directory) || !Path.IsPathFullyQualified(directory))
                    throw new ArgumentException($"AllowedBlockDirectories holds '{directory}', which is not a fully qualified path.", nameof(options));
        return options;
    }
}
