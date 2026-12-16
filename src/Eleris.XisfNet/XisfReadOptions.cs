namespace Eleris.XisfNet;

/// <summary>
/// Options of <see cref="XisfFile.Open(string, XisfReadOptions?, CancellationToken)"/>, <see cref="XisfFile.Read(string, XisfReadOptions?, CancellationToken)"/> and their
/// overloads. The limits protect a program from the files it reads: every size announced by a file is checked against them before
/// anything is allocated for it. The defaults are safe without options: the sizes of blocks and images are large, so that the masters
/// of PixInsight open (an uncompressed block is bound by the size of the file anyway), while what a few bytes can make the reader
/// allocate is capped: the decompression ratio of a compressed block, and the header (its size, depth, references, tables, block index
/// and external files). <see cref="Untrusted"/> also bounds the sizes, for files you do not control. Set the options with an object
/// initializer, or derive them from <see cref="Default"/> or <see cref="Untrusted"/> with a <c>with</c> expression. They are checked
/// when they are passed to a method: a value out of its range throws an <see cref="ArgumentException"/> named <c>options</c>.
/// </summary>
public sealed record XisfReadOptions
{
    /// <summary>Options with the default values, the same as <see cref="Default"/>.</summary>
    public XisfReadOptions() { }

    /// <summary>
    /// The largest XML header, in bytes. The default is 4 MiB; the header of a PixInsight file with a long processing history is about
    /// 1 MiB.
    /// </summary>
    public int MaxHeaderSize { get; init; } = 4 * 1024 * 1024;

    /// <summary>
    /// The largest data block that is held in memory at once, in bytes: an inline or embedded block, a compressed block, the uncompressed
    /// size of a compressed block, a property value, and every block loaded by <c>Read</c>. The default is <see cref="Array.MaxLength"/>,
    /// the size of the largest .NET array. The pixels of an uncompressed image attached to a file opened with <c>Open</c> are read in
    /// chunks and are not bound by it.
    /// </summary>
    public long MaxBlockSize { get; init; } = 2_147_483_591L;

    /// <summary>
    /// The largest number of samples (pixels times channels) of an image. An image that declares more is refused when the file is read.
    /// The default is <see cref="Array.MaxLength"/>, the length of the largest array that <c>ReadPixels</c> can return.
    /// </summary>
    public long MaxPixelCount { get; init; } = 2_147_483_591L;

    /// <summary>
    /// The most bytes taken from a stream that cannot seek, which <c>Read(Stream)</c> copies into memory. The default is
    /// <see cref="Array.MaxLength"/>.
    /// </summary>
    public long MaxInputBytes { get; init; } = 2_147_483_591L;

    /// <summary>
    /// Whether the <c>checksum</c> attribute of a data block is checked when the block is read. A mismatch throws an
    /// <see cref="XisfChecksumException"/>. The default is <c>true</c>.
    /// </summary>
    public bool VerifyChecksums { get; init; } = true;

    /// <summary>
    /// The most bytes that the blocks of one file may hold in memory together: the values of the properties, and every block that
    /// <c>Read</c> loads (with the compressed bytes of a compressed block). The default is 4 GiB. Reading the pixels of a file opened with
    /// <c>Open</c> is bound by <see cref="MaxBlockSize"/> per call, not by this total; the file also keeps the last unit it decoded to
    /// read rows, at most <see cref="MaxBlockSize"/> bytes, until it is disposed.
    /// </summary>
    public long MaxTotalDecodedBytes { get; init; } = 4L * 1024 * 1024 * 1024;

    /// <summary>
    /// The deepest nesting of elements accepted in the XML header, refused as soon as the parser reaches it. XISF headers use 4 or 5
    /// levels; the default is 32.
    /// </summary>
    public int MaxXmlDepth { get; init; } = 32;

    /// <summary>
    /// The default options. The sizes are as large as .NET allows (2 GB per block, 4 GiB for the blocks of a file), the header is bounded
    /// (4 MiB, 32 levels, 4 Mi characters added by references, 256 Ki table cells, 4096 block index elements, 16 external files) and a
    /// compressed blocks of a file may not decompress to more than 1000 times their stored size, each and all together, above 16 MiB. A limit exceeded throws an
    /// <see cref="XisfLimitExceededException"/> that names it; raise it with <c>XisfReadOptions.Default with { MaxXmlDepth = 64 }</c>.
    /// </summary>
    public static XisfReadOptions Default { get; } = new();

    /// <summary>
    /// Limits for files that you do not control. The sizes are far below the default too, and every limit bounds the memory and the time
    /// of a read by a figure that does not depend on what the file announces: at most 256 MiB for a block, 512 MiB for the blocks of a file
    /// together, and, through <see cref="MaxDecompressionRatio"/>, a block that decompresses to more than 16 MiB must not exceed 1000
    /// times its compressed size. The values are 4 MiB for <see cref="MaxHeaderSize"/>, 32 for <see cref="MaxXmlDepth"/>, 256 MiB for
    /// <see cref="MaxBlockSize"/> and <see cref="MaxInputBytes"/>, 128 Mi samples for <see cref="MaxPixelCount"/> (a monochrome
    /// image of 61 megapixels with 16 bits per sample fits), 512 MiB for <see cref="MaxTotalDecodedBytes"/>, 4096 for
    /// <see cref="MaxBlockIndexElements"/>, 16 for <see cref="MaxExternalResources"/>, 4 Mi characters for
    /// <see cref="MaxReferenceExpansion"/> and 256 Ki cells for <see cref="MaxTableCells"/>. Checksums are verified. An image of more
    /// than 128 Mi samples, a block of more than 256 MiB or an extremely compressible image of more than 16 MiB (a constant image,
    /// for instance) is refused with an <see cref="XisfLimitExceededException"/>: start from this set and raise the limits that your
    /// application needs, <c>XisfReadOptions.Untrusted with { MaxPixelCount = 500_000_000 }</c>. The signature, the URL resolver and the
    /// allowed directories are not set: reading a distributed unit still refuses what leaves its directory.
    /// </summary>
    public static XisfReadOptions Untrusted { get; } = new()
    {
        MaxHeaderSize = 4 * 1024 * 1024,
        MaxBlockSize = 256L * 1024 * 1024,
        MaxPixelCount = 128L * 1024 * 1024,
        MaxInputBytes = 256L * 1024 * 1024,
        MaxTotalDecodedBytes = 512L * 1024 * 1024,
        MaxXmlDepth = 32,
        MaxBlockIndexElements = 4096,
        MaxExternalResources = 16,
        MaxReferenceExpansion = 4L * 1024 * 1024,
        MaxTableCells = 256L * 1024,
        MaxDecompressionRatio = 1000,
    };

    /// <summary>
    /// The largest ratio between the decompressed size of compressed blocks and their compressed size, so that a few bytes cannot make the
    /// reader allocate a lot: a block whose decompressed size exceeds this many times its stored size (all its sub-blocks together)
    /// is refused with an <see cref="XisfLimitExceededException"/> before anything is allocated for it, and so are the compressed blocks of
    /// a file together: the blocks that the reads of one file decompress, each counted once by the first read that needs it, may not
    /// exceed this many times their stored bytes (which count for at most the size of the file). Up to 16 MiB of decompressed data, a
    /// block or the blocks of a file together are never refused by this limit, whatever their ratio. Valid data refused by it
    /// is data more compressible than the ratio: an image of a single value compresses with Zstandard by more than 10 000 times, and
    /// with zlib or LZ4 by about 1000 and 255 times at most. The default is 1000; zero disables the cap, to read a nearly constant image
    /// compressed further.
    /// </summary>
    public long MaxDecompressionRatio { get; init; } = 1000;

    /// <summary>
    /// The decompressed size, 16 MiB (not configurable), up to which <see cref="MaxDecompressionRatio"/> does not refuse a block, nor the
    /// blocks of a file together: the memory they can take is small, and the constant calibration images that are the likeliest to exceed the ratio are mostly that small.
    /// </summary>
    internal const long RatioFloor = 16L * 1024 * 1024;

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
    /// number of nodes of the index. The default is 4096.
    /// </summary>
    public int MaxBlockIndexElements { get; init; } = 4096;

    /// <summary>
    /// The most external files and resources of a distributed unit open at once: a header that points to more distinct files cannot
    /// exhaust the file handles of the process. <c>Read</c> closes the files that hold a single block once it is loaded, so it is bound
    /// by the data blocks files only, and so are the property values read by <c>Open</c>; the images of a file opened with <c>Open</c>
    /// keep their files open until it is disposed. The default is 16.
    /// </summary>
    public int MaxExternalResources { get; init; } = 16;

    /// <summary>
    /// The most characters that resolving the <c>Reference</c> elements of the header may add to it, counting every copy of a referenced
    /// element (its names, attribute values and text, and a small fixed weight per element). A header of a few kilobytes cannot make
    /// the reader build a tree of gigabytes by pointing many references at one large element. The default is 4 Mi characters.
    /// </summary>
    public long MaxReferenceExpansion { get; init; } = 4L * 1024 * 1024;

    /// <summary>
    /// The most cells of the tables of a file (<c>Table</c> elements, section 11.3), all tables together. Each cell becomes an object in
    /// memory: the limit keeps a header made of many small cells, or of References that copy a table many times, from taking more
    /// memory than its size suggests. The values in data blocks are also bound by <see cref="MaxTotalDecodedBytes"/>. The default is
    /// 256 Ki cells.
    /// </summary>
    public long MaxTableCells { get; init; } = 256L * 1024;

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
        if (options.MaxDecompressionRatio < 0) throw new ArgumentOutOfRangeException(nameof(options), "MaxDecompressionRatio cannot be negative.");
        if (options.MaxExternalResources < 1) throw new ArgumentOutOfRangeException(nameof(options), "MaxExternalResources must be at least 1.");
        XisfSignatureVerificationOptions.Validate(options.SignatureVerification, nameof(options));
        if (options.AllowedBlockDirectories is { } directories)
            foreach (string directory in directories)
                if (string.IsNullOrEmpty(directory) || !Path.IsPathFullyQualified(directory))
                    throw new ArgumentException($"AllowedBlockDirectories holds '{directory}', which is not a fully qualified path.", nameof(options));
        return options;
    }
}
