using System.Xml.Linq;
using Eleris.XisfNet.Blocks;
using Eleris.XisfNet.Signatures;

namespace Eleris.XisfNet;

/// <summary>
/// An XISF unit: a monolithic file (<c>.xisf</c>), or the header file (<c>.xish</c>) of a distributed unit whose blocks are in other
/// files or resources; its images, its standalone properties and its metadata.
/// <para>
/// <see cref="Open(string, XisfReadOptions?, CancellationToken)"/> reads the header and keeps the file open: the pixels are read when asked for, and the
/// file must be disposed. <see cref="Read(string, XisfReadOptions?, CancellationToken)"/> reads everything into memory and keeps nothing
/// open. <c>new XisfFile()</c> starts an empty file, to fill and <see cref="Save(string, XisfWriteOptions?, XisfSaveMode, CancellationToken)"/>.
/// </para>
/// </summary>
public sealed class XisfFile : IDisposable
{
    private ByteSource? _source;
    private Blocks.ReadBudget? _budget;
    private IReadOnlyList<string> _headerComments = [];
    private IReadOnlyDictionary<string, string> _namespaces = new Dictionary<string, string>();

    /// <summary>Creates an empty file.</summary>
    public XisfFile() { }

    /// <summary>The images, in the order of the file. Adding or setting a null image throws an <see cref="ArgumentNullException"/>.</summary>
    public IList<XisfImage> Images { get; } = new NonNullList<XisfImage>();

    /// <summary>The standalone properties: the <c>Property</c> elements that are children of the root element.</summary>
    public XisfPropertyCollection Properties { get; } = new();

    /// <summary>
    /// The properties of the <c>Metadata</c> element (<c>XISF:CreationTime</c>, <c>XISF:CreatorApplication</c>...). A save writes them
    /// with the ones it sets: creation time, creator application, module and operating system, block alignment and inline size.
    /// </summary>
    public XisfPropertyCollection Metadata { get; } = new();

    /// <summary>
    /// The children of the root element that this version of the library does not interpret. A <c>Reference</c> is not one of them: it is
    /// replaced by a copy of the element it points to (see the documentation of the files). They are written back as they were, with their
    /// data blocks. Adding or setting a null element throws an <see cref="ArgumentNullException"/>.
    /// </summary>
    public IList<XElement> UnknownElements { get; } = new NonNullList<XElement>();

    /// <summary>The version of XISF of the file: always <c>1.0</c>, the only one there is.</summary>
    public string Version => XisfNames.Version;

    /// <summary>The size of the XML header of the file read, in bytes; 0 for a file created in memory.</summary>
    public int HeaderSize { get; private set; }

    /// <summary>The comments around the root element of the header read, such as the one that names the program that wrote the file.</summary>
    public IReadOnlyList<string> HeaderComments => _headerComments;

    /// <summary>The namespaces declared on the root element of the header read, by prefix (the default namespace has the prefix "").</summary>
    public IReadOnlyDictionary<string, string> Namespaces => _namespaces;

    /// <summary>
    /// The XML header as read, or null for a file created in memory. It is the document the file was built from: changing it changes
    /// nothing, the header written by a save is built from the objects of the file.
    /// </summary>
    public XDocument? HeaderDocument { get; private set; }

    /// <summary>
    /// The XML signature of the header read, or null when it has none (or for a file created in memory). Reading never checks it: see
    /// <see cref="VerifySignature(XisfSignatureVerificationOptions?)"/>. A save does not write it back, since it signs the header read;
    /// set <see cref="XisfWriteOptions.Signing"/> to sign the header written.
    /// </summary>
    public XisfSignature? Signature { get; private set; }

    /// <summary>The exact tree of the header read, kept for the verification of its signature; null when it has none.</summary>
    private SigDocument? _signedHeader;

    /// <summary>Whether the blocks are read with their checksums verified, which the signature relies on to protect them.</summary>
    private bool _checksumsVerified;

    /// <summary>Records the signature of the header read, and the exact tree it is verified on.</summary>
    /// <param name="header">The bytes of the XML header, without padding.</param>
    /// <param name="options">The options of the reading: its depth limit and whether it verifies checksums.</param>
    /// <param name="signatures">The Signature elements of the header as XML, detached ones first, each part in document order.</param>
    internal void SetSignature(ReadOnlyMemory<byte> header, XisfReadOptions options, List<XElement> signatures)
    {
        var document = SigDocument.Parse(header, options.MaxXmlDepth);
        // The same elements in the exact tree, in the same order: the detached ones after the root, then the children of the root.
        var candidates = document.After.OfType<SigElement>().Select(e => (Element: e, Enveloped: false))
            .Concat(document.Root.Elements().Select(e => (Element: e, Enveloped: true)))
            .Where(c => c.Element.Is(SignatureAlgorithms.DsigNamespace, "Signature"))
            .ToList();
        if (candidates.Count != signatures.Count)
            throw new InvalidOperationException("The two parses of the header do not find the same signatures.");
        var first = candidates[0];
        var model = candidates.Count == 1
            ? SignatureModel.Read(first.Element, first.Enveloped)
            : SignatureModel.Malformed(first.Element, first.Enveloped, $"The header has {candidates.Count} Signature elements; XISF allows one.");
        Signature = new XisfSignature(model, new XElement(signatures[0]));
        _signedHeader = document;
        _checksumsVerified = options.VerifyChecksums;
    }

    /// <summary>
    /// Verifies the XML signature of the header read: its structure, that its reference covers the root element with allowed transforms
    /// only, the digest, the signature value, that every data block outside the header has a checksum, then trust. The checksums
    /// themselves are verified when the blocks are read (<see cref="XisfReadOptions.VerifyChecksums"/>, on by default): a valid signature
    /// vouches for the pixels only through them.
    /// <para>
    /// Trust is the caller's: give the expected key in <see cref="XisfSignatureVerificationOptions.PublicKey"/>, or decide about the key of
    /// the file in <see cref="XisfSignatureVerificationOptions.TrustValidator"/>. Without either, a correct signature is
    /// <see cref="XisfSignatureStatus.Untrusted"/>, never <see cref="XisfSignatureStatus.Valid"/>. The library builds no certificate chain.
    /// </para>
    /// </summary>
    /// <param name="options">The key, the trust validator and the algorithms accepted, or null for the defaults.</param>
    /// <returns>The outcome; <see cref="XisfSignatureStatus.NotSigned"/> when the header has no signature. A signature that does not
    /// verify is an outcome, not an exception.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="XisfSignatureVerificationOptions.MinKeySize"/> is below 1024.</exception>
    public XisfSignatureVerificationResult VerifySignature(XisfSignatureVerificationOptions? options = null)
    {
        var o = XisfSignatureVerificationOptions.Validate(options, nameof(options));
        if (Signature is null || _signedHeader is null)
            return new XisfSignatureVerificationResult(XisfSignatureStatus.NotSigned, XisfSignatureFailure.NotSigned, "The XML header has no signature.");
        return SignatureVerifier.Verify(_signedHeader, Signature.Model, _checksumsVerified, o);
    }

    /// <summary>The data blocks of the unknown elements, by element.</summary>
    internal Dictionary<XElement, StoredBlock> UnknownBlocks { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>The external resources of a distributed unit, opened when a block needs them, closed with the file.</summary>
    internal BlockResources? Resources { get; set; }

    /// <summary>The budget of the read, which also holds the decoded unit kept between two reads of rows; released with the file.</summary>
    internal void SetBudget(Blocks.ReadBudget budget) => _budget = budget;

    internal void SetHeader(int size, IReadOnlyList<string> comments, IReadOnlyDictionary<string, string> namespaces, XDocument document)
    {
        HeaderSize = size;
        // The inline and embedded blocks are in the header: their stored bytes count for at most its length in the ratio of the file.
        if (_budget is not null) _budget.HeaderLength = size;
        _headerComments = comments;
        _namespaces = namespaces;
        HeaderDocument = document;
    }

    // ---- Opening and reading ----

    /// <summary>
    /// Opens a file on disk: reads its header and the values of its properties now, and keeps the file open to read the pixels of its
    /// images when they are asked for. Dispose the file when done.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading of the header and of the values of the properties.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">A limit of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or the options contradict each other.</exception>
    /// <exception cref="XisfException">The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses
    /// say more: <see cref="XisfLimitExceededException"/> for a limit of <paramref name="options"/> exceeded, <see cref="XisfChecksumException"/>
    /// and <see cref="XisfCompressionException"/> for a damaged block, <see cref="XisfExternalBlockException"/> for a block of a distributed
    /// unit that cannot be reached, <see cref="XisfSignatureException"/> for a signature refused by <see cref="XisfReadOptions.RequireValidSignature"/>.</exception>
    /// <exception cref="IOException">The file cannot be found or read (<see cref="FileNotFoundException"/>...).</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be opened for reading.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static XisfFile Open(string path, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        var o = XisfReadOptions.Validate(options);
        var source = new FileByteSource(path);
        return Attach(source, () => XisfReader.Read(source, DirectoryOf(source), o, cancellationToken));
    }

    /// <summary>
    /// Opens a file from a stream that can seek: reads its header and the values of its properties now, and reads the pixels from the
    /// stream when they are asked for. The file starts at the current position of the stream. The stream stays yours: keep it open while
    /// the file is used, and close it after.
    /// </summary>
    /// <param name="stream">A readable, seekable stream.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading of the header and of the values of the properties.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot read or cannot seek (use <c>Read</c>).</exception>
    /// <exception cref="ArgumentException">A limit of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or the options contradict each other.</exception>
    /// <exception cref="XisfException">The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses
    /// say more: <see cref="XisfLimitExceededException"/> for a limit of <paramref name="options"/> exceeded, <see cref="XisfChecksumException"/>
    /// and <see cref="XisfCompressionException"/> for a damaged block, <see cref="XisfExternalBlockException"/> for a block of a distributed
    /// unit that cannot be reached, <see cref="XisfSignatureException"/> for a signature refused by <see cref="XisfReadOptions.RequireValidSignature"/>.</exception>
    /// <exception cref="IOException">The stream fails.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static XisfFile Open(Stream stream, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        var o = XisfReadOptions.Validate(options);
        var source = SeekableSource(stream);
        return Attach(source, () => XisfReader.Read(source, null, o, cancellationToken));
    }

    /// <summary>The asynchronous version of <see cref="Open(string, XisfReadOptions?, CancellationToken)"/>.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">A limit of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or the options contradict each other.</exception>
    /// <exception cref="XisfException">The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses
    /// say more: <see cref="XisfLimitExceededException"/> for a limit of <paramref name="options"/> exceeded, <see cref="XisfChecksumException"/>
    /// and <see cref="XisfCompressionException"/> for a damaged block, <see cref="XisfExternalBlockException"/> for a block of a distributed
    /// unit that cannot be reached, <see cref="XisfSignatureException"/> for a signature refused by <see cref="XisfReadOptions.RequireValidSignature"/>.</exception>
    /// <exception cref="IOException">The file cannot be found or read (<see cref="FileNotFoundException"/>...).</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be opened for reading.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static async Task<XisfFile> OpenAsync(string path, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        var o = XisfReadOptions.Validate(options);
        var source = new FileByteSource(path);
        return await AttachAsync(source, () => XisfReader.ReadAsync(source, DirectoryOf(source), o, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>The asynchronous version of <see cref="Open(Stream, XisfReadOptions?, CancellationToken)"/>.</summary>
    /// <param name="stream">A readable, seekable stream.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot read or cannot seek (use <c>Read</c>).</exception>
    /// <exception cref="ArgumentException">A limit of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or the options contradict each other.</exception>
    /// <exception cref="XisfException">The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses
    /// say more: <see cref="XisfLimitExceededException"/> for a limit of <paramref name="options"/> exceeded, <see cref="XisfChecksumException"/>
    /// and <see cref="XisfCompressionException"/> for a damaged block, <see cref="XisfExternalBlockException"/> for a block of a distributed
    /// unit that cannot be reached, <see cref="XisfSignatureException"/> for a signature refused by <see cref="XisfReadOptions.RequireValidSignature"/>.</exception>
    /// <exception cref="IOException">The stream fails.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static async Task<XisfFile> OpenAsync(Stream stream, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        var o = XisfReadOptions.Validate(options);
        var source = SeekableSource(stream);
        return await AttachAsync(source, () => XisfReader.ReadAsync(source, null, o, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads a whole file into memory: the header, the properties and the pixels of every image, with their checksums verified. Nothing
    /// stays open; disposing the result is not needed. Each data block must fit in an array (2 GB).
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">A limit of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or the options contradict each other.</exception>
    /// <exception cref="XisfException">The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses
    /// say more: <see cref="XisfLimitExceededException"/> for a limit of <paramref name="options"/> exceeded, <see cref="XisfChecksumException"/>
    /// and <see cref="XisfCompressionException"/> for a damaged block, <see cref="XisfExternalBlockException"/> for a block of a distributed
    /// unit that cannot be reached, <see cref="XisfSignatureException"/> for a signature refused by <see cref="XisfReadOptions.RequireValidSignature"/>.</exception>
    /// <exception cref="IOException">The file cannot be found or read (<see cref="FileNotFoundException"/>...).</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be opened for reading.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static XisfFile Read(string path, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        var o = XisfReadOptions.Validate(options);
        using var source = new FileByteSource(path);
        var file = XisfReader.Read(source, DirectoryOf(source), o, cancellationToken);
        using (var resources = file.TakeResources()) file.LoadAll(cancellationToken, resources);
        return file;
    }

    /// <summary>
    /// Reads a whole file from a stream into memory (see <see cref="Read(string, XisfReadOptions?, CancellationToken)"/>). A stream that
    /// can seek is read from its current position; one that cannot is copied first, up to <see cref="XisfReadOptions.MaxInputBytes"/>.
    /// The stream stays yours and is not closed.
    /// </summary>
    /// <param name="stream">A readable stream.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot read.</exception>
    /// <exception cref="ArgumentException">A limit of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or the options contradict each other.</exception>
    /// <exception cref="XisfException">The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses
    /// say more: <see cref="XisfLimitExceededException"/> for a limit of <paramref name="options"/> exceeded, <see cref="XisfChecksumException"/>
    /// and <see cref="XisfCompressionException"/> for a damaged block, <see cref="XisfExternalBlockException"/> for a block of a distributed
    /// unit that cannot be reached, <see cref="XisfSignatureException"/> for a signature refused by <see cref="XisfReadOptions.RequireValidSignature"/>.</exception>
    /// <exception cref="IOException">The stream fails.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static XisfFile Read(Stream stream, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        var o = XisfReadOptions.Validate(options);
        using var source = stream is { CanSeek: true, CanRead: true } ? SeekableSource(stream) : CopyStream(stream, o, cancellationToken);
        var file = XisfReader.Read(source, null, o, cancellationToken);
        using (var resources = file.TakeResources()) file.LoadAll(cancellationToken, resources);
        return file;
    }

    /// <summary>The asynchronous version of <see cref="Read(string, XisfReadOptions?, CancellationToken)"/>.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">A limit of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or the options contradict each other.</exception>
    /// <exception cref="XisfException">The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses
    /// say more: <see cref="XisfLimitExceededException"/> for a limit of <paramref name="options"/> exceeded, <see cref="XisfChecksumException"/>
    /// and <see cref="XisfCompressionException"/> for a damaged block, <see cref="XisfExternalBlockException"/> for a block of a distributed
    /// unit that cannot be reached, <see cref="XisfSignatureException"/> for a signature refused by <see cref="XisfReadOptions.RequireValidSignature"/>.</exception>
    /// <exception cref="IOException">The file cannot be found or read (<see cref="FileNotFoundException"/>...).</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be opened for reading.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static async Task<XisfFile> ReadAsync(string path, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        var o = XisfReadOptions.Validate(options);
        using var source = new FileByteSource(path);
        var file = await XisfReader.ReadAsync(source, DirectoryOf(source), o, cancellationToken).ConfigureAwait(false);
        using (var resources = file.TakeResources()) await file.LoadAllAsync(cancellationToken, resources).ConfigureAwait(false);
        return file;
    }

    /// <summary>The asynchronous version of <see cref="Read(Stream, XisfReadOptions?, CancellationToken)"/>.</summary>
    /// <param name="stream">A readable stream.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot read.</exception>
    /// <exception cref="ArgumentException">A limit of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or the options contradict each other.</exception>
    /// <exception cref="XisfException">The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses
    /// say more: <see cref="XisfLimitExceededException"/> for a limit of <paramref name="options"/> exceeded, <see cref="XisfChecksumException"/>
    /// and <see cref="XisfCompressionException"/> for a damaged block, <see cref="XisfExternalBlockException"/> for a block of a distributed
    /// unit that cannot be reached, <see cref="XisfSignatureException"/> for a signature refused by <see cref="XisfReadOptions.RequireValidSignature"/>.</exception>
    /// <exception cref="IOException">The stream fails.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static async Task<XisfFile> ReadAsync(Stream stream, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        var o = XisfReadOptions.Validate(options);
        using var source = stream is { CanSeek: true, CanRead: true }
            ? SeekableSource(stream)
            : await CopyStreamAsync(stream, o, cancellationToken).ConfigureAwait(false);
        var file = await XisfReader.ReadAsync(source, null, o, cancellationToken).ConfigureAwait(false);
        using (var resources = file.TakeResources()) await file.LoadAllAsync(cancellationToken, resources).ConfigureAwait(false);
        return file;
    }

    private static string? DirectoryOf(ByteSource source) => source.FilePath is { } path ? Path.GetDirectoryName(path) : null;

    /// <summary>Takes the external resources from the file, to close them once its blocks are loaded.</summary>
    private BlockResources? TakeResources()
    {
        var resources = Resources;
        Resources = null;
        return resources;
    }

    private static ByteSource SeekableSource(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek) throw new ArgumentException("The stream must be readable and seekable: Open reads the pixels from it when they are asked for. To read a stream that cannot seek (a download, a pipe), use Read, which copies it into memory.", nameof(stream));
        return new StreamByteSource(stream);
    }

    private static XisfFile Attach(ByteSource source, Func<XisfFile> read)
    {
        try
        {
            var file = read();
            file._source = source;
            return file;
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    private static async Task<XisfFile> AttachAsync(ByteSource source, Func<Task<XisfFile>> read)
    {
        try
        {
            var file = await read().ConfigureAwait(false);
            file._source = source;
            return file;
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    private static MemoryByteSource CopyStream(Stream stream, XisfReadOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead) throw new ArgumentException("The stream must be readable.", nameof(stream));
        return MemoryByteSource.Copy(stream, options.MaxInputBytes, nameof(options.MaxInputBytes), cancellationToken);
    }

    private static Task<MemoryByteSource> CopyStreamAsync(Stream stream, XisfReadOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead) throw new ArgumentException("The stream must be readable.", nameof(stream));
        return MemoryByteSource.CopyAsync(stream, options.MaxInputBytes, nameof(options.MaxInputBytes), cancellationToken);
    }

    /// <summary>
    /// Moves every data block still in the file into memory. With <paramref name="releasing"/>, the external files that hold a single
    /// block are closed as soon as it is loaded (for <c>Read</c>, which closes everything after).
    /// </summary>
    internal void LoadAll(CancellationToken cancellationToken, BlockResources? releasing = null)
    {
        AdmitAhead();
        foreach (var image in Images)
        {
            image.Load(cancellationToken);
            releasing?.ReleaseWholeFiles();
            LoadUnknown(image.UnknownBlocks, cancellationToken);
        }
        LoadUnknown(UnknownBlocks, cancellationToken);
    }

    private async Task LoadAllAsync(CancellationToken cancellationToken, BlockResources? releasing = null)
    {
        AdmitAhead();
        foreach (var image in Images)
        {
            await image.LoadAsync(cancellationToken).ConfigureAwait(false);
            releasing?.ReleaseWholeFiles();
            foreach (var (element, block) in image.UnknownBlocks.ToList())
                image.UnknownBlocks[element] = block.InMemory(await Charged(block).ReadStoredAsync(cancellationToken).ConfigureAwait(false));
        }
        foreach (var (element, block) in UnknownBlocks.ToList())
            UnknownBlocks[element] = block.InMemory(await Charged(block).ReadStoredAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Counts the compressed blocks of the images in the ratio of the file before any is loaded (those of other files of a unit are
    /// counted when they are resolved; the values of properties were read with the header): a file whose image blocks together exceed
    /// <see cref="XisfReadOptions.MaxDecompressionRatio"/> is refused before any of them is decompressed.
    /// </summary>
    private void AdmitAhead()
    {
        foreach (var image in Images) image.StoredData?.AdmitAhead();
    }

    private static StoredBlock Charged(StoredBlock block)
    {
        block.ChargeForLoad(decompresses: false);
        return block;
    }

    private static void LoadUnknown(Dictionary<XElement, StoredBlock> blocks, CancellationToken cancellationToken)
    {
        foreach (var (element, block) in blocks.ToList())
            blocks[element] = block.InMemory(Charged(block).ReadStored(cancellationToken));
    }

    // ---- Saving ----

    /// <summary>
    /// Writes the file to a stream, from its current position. The stream does not need to seek, and stays open. A file opened with
    /// <see cref="Open(string, XisfReadOptions?, CancellationToken)"/> reads its pixels from its own file while it is written.
    /// </summary>
    /// <param name="stream">A writable stream.</param>
    /// <param name="options">The checksums, alignment and inline size of the blocks, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the writing; the stream may then hold the beginning of the file.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot write.</exception>
    /// <exception cref="ArgumentException">A value of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or its <see cref="XisfWriteOptions.Signing"/> cannot sign.</exception>
    /// <exception cref="InvalidOperationException">The file cannot be written as XISF 1.0 requires: an image <c>Id</c>, <c>Uuid</c>,
    /// <c>ImageType</c> or <c>Offset</c> read from a file outside the specification, two images with the same id, a table in the metadata,
    /// an RGB working space whose primaries define none, or a text that XML 1.0 cannot hold. Values read from a file are kept as read;
    /// correct them before saving.</exception>
    /// <exception cref="XisfException">The pixels of an image opened with <c>Open</c> cannot be read to be written (see <see cref="XisfImage.ReadPixels{T}"/>).</exception>
    /// <exception cref="IOException">The stream fails.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public void Save(Stream stream, XisfWriteOptions? options = null, CancellationToken cancellationToken = default)
    {
        CheckWritable(stream);
        XisfWriter.Write(this, stream, XisfWriteOptions.Validate(options), cancellationToken);
    }

    /// <summary>The asynchronous version of <see cref="Save(Stream, XisfWriteOptions?, CancellationToken)"/>.</summary>
    /// <param name="stream">A writable stream.</param>
    /// <param name="options">The checksums, alignment and inline size of the blocks, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the writing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot write.</exception>
    /// <exception cref="ArgumentException">A value of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or its <see cref="XisfWriteOptions.Signing"/> cannot sign.</exception>
    /// <exception cref="InvalidOperationException">The file cannot be written as XISF 1.0 requires: an image <c>Id</c>, <c>Uuid</c>,
    /// <c>ImageType</c> or <c>Offset</c> read from a file outside the specification, two images with the same id, a table in the metadata,
    /// an RGB working space whose primaries define none, or a text that XML 1.0 cannot hold. Values read from a file are kept as read;
    /// correct them before saving.</exception>
    /// <exception cref="XisfException">The pixels of an image opened with <c>Open</c> cannot be read to be written (see <see cref="XisfImage.ReadPixels{T}"/>).</exception>
    /// <exception cref="IOException">The stream fails.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task SaveAsync(Stream stream, XisfWriteOptions? options = null, CancellationToken cancellationToken = default)
    {
        CheckWritable(stream);
        return XisfWriter.WriteAsync(this, stream, XisfWriteOptions.Validate(options), cancellationToken);
    }

    /// <summary>
    /// Writes the file to a path. The file is first written to a temporary file next to the target, flushed to the disk, then moved over
    /// the target: a failure or a cancellation leaves the target as it was, and no temporary file. Saving over the file this instance was
    /// opened from is allowed: its pixels are first loaded into memory.
    /// </summary>
    /// <param name="path">The path of the file to write.</param>
    /// <param name="options">The checksums, alignment and inline size of the blocks, or null for the defaults.</param>
    /// <param name="mode">Whether an existing file is replaced (the default) or the save fails with <see cref="XisfFileExistsException"/>.</param>
    /// <param name="cancellationToken">Stops the writing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">A value of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or its <see cref="XisfWriteOptions.Signing"/> cannot sign.</exception>
    /// <exception cref="InvalidOperationException">The file cannot be written as XISF 1.0 requires: an image <c>Id</c>, <c>Uuid</c>,
    /// <c>ImageType</c> or <c>Offset</c> read from a file outside the specification, two images with the same id, a table in the metadata,
    /// an RGB working space whose primaries define none, or a text that XML 1.0 cannot hold. Values read from a file are kept as read;
    /// correct them before saving.</exception>
    /// <exception cref="XisfException">The pixels of an image opened with <c>Open</c> cannot be read to be written (see <see cref="XisfImage.ReadPixels{T}"/>).</exception>
    /// <exception cref="XisfFileExistsException"><paramref name="mode"/> is <see cref="XisfSaveMode.CreateNew"/> and something exists at the path.</exception>
    /// <exception cref="IOException">The file cannot be written; the target is left as it was.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be written; the target is left as it was.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public void Save(string path, XisfWriteOptions? options = null, XisfSaveMode mode = XisfSaveMode.Overwrite, CancellationToken cancellationToken = default)
    {
        var o = XisfWriteOptions.Validate(options);
        string target = PrepareSave(path, mode);
        if (IsSource(target))
        {
            LoadAll(cancellationToken);
            ReleaseSource();
        }
        string temporary = TemporaryPath(target);
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            {
                XisfWriter.Write(this, stream, o, cancellationToken);
                stream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            Commit(temporary, target, mode);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    /// <summary>The asynchronous version of <see cref="Save(string, XisfWriteOptions?, XisfSaveMode, CancellationToken)"/>.</summary>
    /// <param name="path">The path of the file to write.</param>
    /// <param name="options">The checksums, alignment and inline size of the blocks, or null for the defaults.</param>
    /// <param name="mode">Whether an existing file is replaced (the default) or the save fails with <see cref="XisfFileExistsException"/>.</param>
    /// <param name="cancellationToken">Stops the writing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">A value of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or its <see cref="XisfWriteOptions.Signing"/> cannot sign.</exception>
    /// <exception cref="InvalidOperationException">The file cannot be written as XISF 1.0 requires: an image <c>Id</c>, <c>Uuid</c>,
    /// <c>ImageType</c> or <c>Offset</c> read from a file outside the specification, two images with the same id, a table in the metadata,
    /// an RGB working space whose primaries define none, or a text that XML 1.0 cannot hold. Values read from a file are kept as read;
    /// correct them before saving.</exception>
    /// <exception cref="XisfException">The pixels of an image opened with <c>Open</c> cannot be read to be written (see <see cref="XisfImage.ReadPixels{T}"/>).</exception>
    /// <exception cref="XisfFileExistsException"><paramref name="mode"/> is <see cref="XisfSaveMode.CreateNew"/> and something exists at the path.</exception>
    /// <exception cref="IOException">The file cannot be written; the target is left as it was.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be written; the target is left as it was.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task SaveAsync(string path, XisfWriteOptions? options = null, XisfSaveMode mode = XisfSaveMode.Overwrite,
        CancellationToken cancellationToken = default)
    {
        var o = XisfWriteOptions.Validate(options);
        string target = PrepareSave(path, mode);
        if (IsSource(target))
        {
            await LoadAllAsync(cancellationToken).ConfigureAwait(false);
            ReleaseSource();
        }
        string temporary = TemporaryPath(target);
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                await XisfWriter.WriteAsync(this, stream, o, cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            Commit(temporary, target, mode);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    /// <summary>
    /// Writes the file as a distributed unit: a header file at <paramref name="headerPath"/> (<c>.xish</c> by convention), and a data
    /// blocks file next to it, of the same name with the extension <c>.xisb</c>, that holds every block too large to be inline. The
    /// header points to each block as <c>path(@header_dir/name.xisb):id</c>, so the two files can be moved together.
    /// <para>
    /// Both files are first written to temporary files next to their targets, flushed to the disk, then moved in place, the data blocks
    /// file first. If moving the header fails, the previous data blocks file is put back. Each block has a random unique id: a header
    /// and a data blocks file that do not go together find no block, rather than wrong ones. Saving over the unit this instance was
    /// opened from is allowed: its pixels are first loaded into memory.
    /// </para>
    /// </summary>
    /// <param name="headerPath">The path of the header file to write. The data blocks file is written next to it.</param>
    /// <param name="options">The checksums, alignment and inline size of the blocks, or null for the defaults. The alignment applies
    /// to the blocks in the data blocks file.</param>
    /// <param name="mode">Whether existing files are replaced (the default) or the save fails with <see cref="XisfFileExistsException"/>
    /// when either file exists.</param>
    /// <param name="cancellationToken">Stops the writing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="headerPath"/> is null.</exception>
    /// <exception cref="ArgumentException">The header path ends with <c>.xisb</c>, the extension of the data blocks file, or the name of
    /// the data blocks file cannot be written in a <c>path(...)</c> location.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">A value of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or its <see cref="XisfWriteOptions.Signing"/> cannot sign.</exception>
    /// <exception cref="InvalidOperationException">The file cannot be written as XISF 1.0 requires: an image <c>Id</c>, <c>Uuid</c>,
    /// <c>ImageType</c> or <c>Offset</c> read from a file outside the specification, two images with the same id, a table in the metadata,
    /// an RGB working space whose primaries define none, or a text that XML 1.0 cannot hold. Values read from a file are kept as read;
    /// correct them before saving.</exception>
    /// <exception cref="XisfException">The pixels of an image opened with <c>Open</c> cannot be read to be written (see <see cref="XisfImage.ReadPixels{T}"/>).</exception>
    /// <exception cref="XisfFileExistsException"><paramref name="mode"/> is <see cref="XisfSaveMode.CreateNew"/> and either file exists.</exception>
    /// <exception cref="IOException">The file cannot be written; the target is left as it was.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be written; the target is left as it was.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public void SaveDistributed(string headerPath, XisfWriteOptions? options = null, XisfSaveMode mode = XisfSaveMode.Overwrite,
        CancellationToken cancellationToken = default)
    {
        var o = XisfWriteOptions.Validate(options);
        var (header, blocks) = PrepareDistributedSave(headerPath, mode);
        if (IsSource(header) || IsSource(blocks))
        {
            LoadAll(cancellationToken);
            ReleaseSource();
        }
        string headerTemporary = TemporaryPath(header), blocksTemporary = TemporaryPath(blocks);
        try
        {
            using (var headerStream = new FileStream(headerTemporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            using (var blocksStream = new FileStream(blocksTemporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            {
                XisfWriter.WriteDistributed(this, headerStream, blocksStream, Path.GetFileName(blocks), o, cancellationToken);
                headerStream.Flush(flushToDisk: true);
                blocksStream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            CommitPair(headerTemporary, header, blocksTemporary, blocks, mode);
        }
        catch
        {
            TryDelete(headerTemporary);
            TryDelete(blocksTemporary);
            throw;
        }
    }

    /// <summary>The asynchronous version of <see cref="SaveDistributed(string, XisfWriteOptions?, XisfSaveMode, CancellationToken)"/>.</summary>
    /// <param name="headerPath">The path of the header file to write. The data blocks file is written next to it.</param>
    /// <param name="options">The checksums, alignment and inline size of the blocks, or null for the defaults.</param>
    /// <param name="mode">Whether existing files are replaced (the default) or the save fails with <see cref="XisfFileExistsException"/>.</param>
    /// <param name="cancellationToken">Stops the writing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="headerPath"/> is null.</exception>
    /// <exception cref="ArgumentException">The header path ends with <c>.xisb</c>, the extension of the data blocks file, or the name of
    /// the data blocks file cannot be written in a <c>path(...)</c> location.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">A value of <paramref name="options"/> is out of its range (an <see cref="ArgumentOutOfRangeException"/>), or its <see cref="XisfWriteOptions.Signing"/> cannot sign.</exception>
    /// <exception cref="InvalidOperationException">The file cannot be written as XISF 1.0 requires: an image <c>Id</c>, <c>Uuid</c>,
    /// <c>ImageType</c> or <c>Offset</c> read from a file outside the specification, two images with the same id, a table in the metadata,
    /// an RGB working space whose primaries define none, or a text that XML 1.0 cannot hold. Values read from a file are kept as read;
    /// correct them before saving.</exception>
    /// <exception cref="XisfException">The pixels of an image opened with <c>Open</c> cannot be read to be written (see <see cref="XisfImage.ReadPixels{T}"/>).</exception>
    /// <exception cref="XisfFileExistsException"><paramref name="mode"/> is <see cref="XisfSaveMode.CreateNew"/> and either file exists.</exception>
    /// <exception cref="IOException">The file cannot be written; the target is left as it was.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be written; the target is left as it was.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task SaveDistributedAsync(string headerPath, XisfWriteOptions? options = null, XisfSaveMode mode = XisfSaveMode.Overwrite,
        CancellationToken cancellationToken = default)
    {
        var o = XisfWriteOptions.Validate(options);
        var (header, blocks) = PrepareDistributedSave(headerPath, mode);
        if (IsSource(header) || IsSource(blocks))
        {
            await LoadAllAsync(cancellationToken).ConfigureAwait(false);
            ReleaseSource();
        }
        string headerTemporary = TemporaryPath(header), blocksTemporary = TemporaryPath(blocks);
        try
        {
            await using (var headerStream = new FileStream(headerTemporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            await using (var blocksStream = new FileStream(blocksTemporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                await XisfWriter.WriteDistributedAsync(this, headerStream, blocksStream, Path.GetFileName(blocks), o, cancellationToken).ConfigureAwait(false);
                headerStream.Flush(flushToDisk: true);
                blocksStream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            CommitPair(headerTemporary, header, blocksTemporary, blocks, mode);
        }
        catch
        {
            TryDelete(headerTemporary);
            TryDelete(blocksTemporary);
            throw;
        }
    }

    private static (string Header, string Blocks) PrepareDistributedSave(string headerPath, XisfSaveMode mode)
    {
        string header = PrepareSave(headerPath, mode);
        if (string.Equals(Path.GetExtension(header), ".xisb", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The header path ends with .xisb, the extension of the data blocks file written next to it: use .xish.", nameof(headerPath));
        string blocks = Path.ChangeExtension(header, ".xisb");
        // The name is written in path(@header_dir/name): it must read back the same on every system.
        string name = Path.GetFileName(blocks);
        if (name.Any(c => char.IsControl(c) || c is '\\' or ':' or '/') || name != name.Trim())
            throw new ArgumentException($"The name of the data blocks file '{name}' cannot be written in a path(...) location that every system reads back the same: "
                + "use no control character, backslash or colon, and no space at its start or end.", nameof(headerPath));
        if (mode == XisfSaveMode.CreateNew && (File.Exists(blocks) || Directory.Exists(blocks)))
            throw new XisfFileExistsException(blocks);
        return (header, blocks);
    }

    /// <summary>
    /// Puts the two files of a distributed unit in place, the data blocks file first. If the header cannot be put in place, the data
    /// blocks file that was there before is restored.
    /// </summary>
    private static void CommitPair(string headerTemporary, string header, string blocksTemporary, string blocks, XisfSaveMode mode)
    {
        if (mode == XisfSaveMode.CreateNew)
        {
            Commit(blocksTemporary, blocks, mode);
            try
            {
                Commit(headerTemporary, header, mode);
            }
            catch
            {
                TryDelete(blocks);
                throw;
            }
            return;
        }

        // File.Replace swaps the new data blocks file in and keeps the previous one as a backup, without a moment when the path is empty.
        string? backup = null;
        try
        {
            if (File.Exists(blocks))
            {
                backup = TemporaryPath(blocks);
                File.Replace(blocksTemporary, blocks, backup, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(blocksTemporary, blocks);
            }
            try
            {
                File.Move(headerTemporary, header, overwrite: true);
            }
            catch
            {
                TryDelete(blocks);
                throw;
            }
        }
        catch
        {
            if (backup is not null) TryMove(backup, blocks);
            throw;
        }
        if (backup is not null) TryDelete(backup);
    }

    private static void TryMove(string from, string to)
    {
        try
        {
            File.Move(from, to, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort: the original error matters more; the previous file stays at its temporary name.
        }
    }

    private static void CheckWritable(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanWrite) throw new ArgumentException("The stream must be writable.", nameof(stream));
    }

    private static string PrepareSave(string path, XisfSaveMode mode)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        string target = Path.GetFullPath(path);
        if (mode == XisfSaveMode.CreateNew && (File.Exists(target) || Directory.Exists(target)))
            throw new XisfFileExistsException(target);
        return target;
    }

    /// <summary>Whether this file reads, or may read, its blocks from <paramref name="target"/>: its own file, or a file of its unit.</summary>
    private bool IsSource(string target) =>
        (_source?.FilePath is { } source && string.Equals(source, target, ExternalPaths.Comparison))
        || (Resources?.MayRead(target) ?? false);

    private void ReleaseSource()
    {
        _budget?.DecodedUnits.Close();
        _source?.Dispose();
        _source = null;
        Resources?.Dispose();
        Resources = null;
    }

    private static string TemporaryPath(string target) =>
        Path.Combine(Path.GetDirectoryName(target)!, "." + Path.GetFileName(target) + "." + Guid.NewGuid().ToString("N")[..12] + ".tmp");

    /// <summary>
    /// Puts the temporary file in place. In <see cref="XisfSaveMode.CreateNew"/> mode, the path is first claimed by an exclusive creation,
    /// which fails if anything exists there, even something created during the save; the temporary file then replaces the claim.
    /// </summary>
    private static void Commit(string temporary, string target, XisfSaveMode mode)
    {
        if (mode == XisfSaveMode.CreateNew)
        {
            try
            {
                using (new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            }
            catch (IOException e) when (File.Exists(target) || Directory.Exists(target))
            {
                throw new XisfFileExistsException(target, e);
            }
            try
            {
                File.Move(temporary, target, overwrite: true);
            }
            catch
            {
                TryDelete(target);
                throw;
            }
            return;
        }
        File.Move(temporary, target, overwrite: true);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort: the original error matters more.
        }
    }

    /// <summary>
    /// Closes the file this instance reads its pixels from, if any, and the external files and resources of a distributed unit. Images
    /// read on demand can no longer be read after.
    /// </summary>
    public void Dispose() => ReleaseSource();
}
