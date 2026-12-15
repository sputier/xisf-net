using System.Xml.Linq;
using Eleris.XisfNet.Blocks;

namespace Eleris.XisfNet;

/// <summary>
/// A monolithic XISF file (<c>.xisf</c>): its images, its standalone properties and its metadata.
/// <para>
/// <see cref="Open(string, XisfReadOptions?)"/> reads the header and keeps the file open: the pixels are read when asked for, and the
/// file must be disposed. <see cref="Read(string, XisfReadOptions?, CancellationToken)"/> reads everything into memory and keeps nothing
/// open. <c>new XisfFile()</c> starts an empty file, to fill and <see cref="Save(string, XisfWriteOptions?, XisfSaveMode, CancellationToken)"/>.
/// </para>
/// </summary>
public sealed class XisfFile : IDisposable
{
    private ByteSource? _source;
    private IReadOnlyList<string> _headerComments = [];
    private IReadOnlyDictionary<string, string> _namespaces = new Dictionary<string, string>();

    /// <summary>Creates an empty file.</summary>
    public XisfFile() { }

    /// <summary>The images, in the order of the file.</summary>
    public IList<XisfImage> Images { get; } = new List<XisfImage>();

    /// <summary>The standalone properties: the <c>Property</c> elements that are children of the root element.</summary>
    public XisfPropertyCollection Properties { get; } = new();

    /// <summary>
    /// The properties of the <c>Metadata</c> element (<c>XISF:CreationTime</c>, <c>XISF:CreatorApplication</c>...). A save writes them
    /// with the ones it sets: creation time, creator application, module and operating system, block alignment and inline size.
    /// </summary>
    public XisfPropertyCollection Metadata { get; } = new();

    /// <summary>
    /// The children of the root element that this version of the library does not interpret, such as <c>Reference</c>. They are written
    /// back as they were, with their data blocks.
    /// </summary>
    public IList<XElement> UnknownElements { get; } = new List<XElement>();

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

    /// <summary>The data blocks of the unknown elements, by element.</summary>
    internal Dictionary<XElement, StoredBlock> UnknownBlocks { get; } = new(ReferenceEqualityComparer.Instance);

    internal void SetHeader(int size, IReadOnlyList<string> comments, IReadOnlyDictionary<string, string> namespaces, XDocument document)
    {
        HeaderSize = size;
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
    /// <exception cref="XisfException">The file is not a valid monolithic XISF file, or exceeds a limit of the options.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static XisfFile Open(string path, XisfReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        var o = XisfReadOptions.Validate(options);
        var source = new FileByteSource(path);
        return Attach(source, () => XisfReader.Read(source, o, CancellationToken.None));
    }

    /// <summary>
    /// Opens a file from a stream that can seek: reads its header and the values of its properties now, and reads the pixels from the
    /// stream when they are asked for. The file starts at the current position of the stream. The stream stays yours: keep it open while
    /// the file is used, and close it after.
    /// </summary>
    /// <param name="stream">A readable, seekable stream.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    public static XisfFile Open(Stream stream, XisfReadOptions? options = null)
    {
        var o = XisfReadOptions.Validate(options);
        var source = SeekableSource(stream);
        return Attach(source, () => XisfReader.Read(source, o, CancellationToken.None));
    }

    /// <summary>The asynchronous version of <see cref="Open(string, XisfReadOptions?)"/>.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public static async Task<XisfFile> OpenAsync(string path, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        var o = XisfReadOptions.Validate(options);
        var source = new FileByteSource(path);
        return await AttachAsync(source, () => XisfReader.ReadAsync(source, o, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>The asynchronous version of <see cref="Open(Stream, XisfReadOptions?)"/>.</summary>
    /// <param name="stream">A readable, seekable stream.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public static async Task<XisfFile> OpenAsync(Stream stream, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        var o = XisfReadOptions.Validate(options);
        var source = SeekableSource(stream);
        return await AttachAsync(source, () => XisfReader.ReadAsync(source, o, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads a whole file into memory: the header, the properties and the pixels of every image, with their checksums verified. Nothing
    /// stays open; disposing the result is not needed. Each data block must fit in an array (2 GB).
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public static XisfFile Read(string path, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        var o = XisfReadOptions.Validate(options);
        using var source = new FileByteSource(path);
        var file = XisfReader.Read(source, o, cancellationToken);
        file.LoadAll(cancellationToken);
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
    public static XisfFile Read(Stream stream, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        var o = XisfReadOptions.Validate(options);
        using var source = stream is { CanSeek: true, CanRead: true } ? SeekableSource(stream) : CopyStream(stream, o, cancellationToken);
        var file = XisfReader.Read(source, o, cancellationToken);
        file.LoadAll(cancellationToken);
        return file;
    }

    /// <summary>The asynchronous version of <see cref="Read(string, XisfReadOptions?, CancellationToken)"/>.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public static async Task<XisfFile> ReadAsync(string path, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        var o = XisfReadOptions.Validate(options);
        using var source = new FileByteSource(path);
        var file = await XisfReader.ReadAsync(source, o, cancellationToken).ConfigureAwait(false);
        await file.LoadAllAsync(cancellationToken).ConfigureAwait(false);
        return file;
    }

    /// <summary>The asynchronous version of <see cref="Read(Stream, XisfReadOptions?, CancellationToken)"/>.</summary>
    /// <param name="stream">A readable stream.</param>
    /// <param name="options">The limits and checks of the reading, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public static async Task<XisfFile> ReadAsync(Stream stream, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        var o = XisfReadOptions.Validate(options);
        using var source = stream is { CanSeek: true, CanRead: true }
            ? SeekableSource(stream)
            : await CopyStreamAsync(stream, o, cancellationToken).ConfigureAwait(false);
        var file = await XisfReader.ReadAsync(source, o, cancellationToken).ConfigureAwait(false);
        await file.LoadAllAsync(cancellationToken).ConfigureAwait(false);
        return file;
    }

    private static ByteSource SeekableSource(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek) throw new ArgumentException("The stream must be readable and seekable.", nameof(stream));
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
        var buffer = new byte[81920];
        using var copy = new MemoryStream();
        int n;
        while ((n = stream.Read(buffer)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AppendLimited(copy, buffer.AsSpan(0, n), options);
        }
        return new MemoryByteSource(copy.GetBuffer(), (int)copy.Length);
    }

    private static async Task<MemoryByteSource> CopyStreamAsync(Stream stream, XisfReadOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead) throw new ArgumentException("The stream must be readable.", nameof(stream));
        var buffer = new byte[81920];
        using var copy = new MemoryStream();
        int n;
        while ((n = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            AppendLimited(copy, buffer.AsSpan(0, n), options);
        return new MemoryByteSource(copy.GetBuffer(), (int)copy.Length);
    }

    private static void AppendLimited(MemoryStream copy, ReadOnlySpan<byte> chunk, XisfReadOptions options)
    {
        long limit = Math.Min(options.MaxInputBytes, Array.MaxLength);
        if (copy.Length + chunk.Length > limit)
            throw new XisfLimitExceededException($"The stream holds more than MaxInputBytes ({limit}) bytes.", nameof(options.MaxInputBytes));
        copy.Write(chunk);
    }

    /// <summary>Moves every data block still in the file into memory.</summary>
    internal void LoadAll(CancellationToken cancellationToken)
    {
        foreach (var image in Images)
        {
            image.Load(cancellationToken);
            LoadUnknown(image.UnknownBlocks, cancellationToken);
        }
        LoadUnknown(UnknownBlocks, cancellationToken);
    }

    private async Task LoadAllAsync(CancellationToken cancellationToken)
    {
        foreach (var image in Images)
        {
            await image.LoadAsync(cancellationToken).ConfigureAwait(false);
            foreach (var (element, block) in image.UnknownBlocks.ToList())
                image.UnknownBlocks[element] = StoredBlock.FromMemory(await block.ReadAllAsync(cancellationToken).ConfigureAwait(false), block.Info.ByteOrder, block.Context, XisfReadOptions.Default);
        }
        foreach (var (element, block) in UnknownBlocks.ToList())
            UnknownBlocks[element] = StoredBlock.FromMemory(await block.ReadAllAsync(cancellationToken).ConfigureAwait(false), block.Info.ByteOrder, block.Context, XisfReadOptions.Default);
    }

    private static void LoadUnknown(Dictionary<XElement, StoredBlock> blocks, CancellationToken cancellationToken)
    {
        foreach (var (element, block) in blocks.ToList())
            blocks[element] = StoredBlock.FromMemory(block.ReadAll(cancellationToken), block.Info.ByteOrder, block.Context, XisfReadOptions.Default);
    }

    // ---- Saving ----

    /// <summary>
    /// Writes the file to a stream, from its current position. The stream does not need to seek, and stays open. A file opened with
    /// <see cref="Open(string, XisfReadOptions?)"/> reads its pixels from its own file while it is written.
    /// </summary>
    /// <param name="stream">A writable stream.</param>
    /// <param name="options">The checksums, alignment and inline size of the blocks, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the writing; the stream may then hold the beginning of the file.</param>
    public void Save(Stream stream, XisfWriteOptions? options = null, CancellationToken cancellationToken = default)
    {
        CheckWritable(stream);
        XisfWriter.Write(this, stream, XisfWriteOptions.Validate(options), cancellationToken);
    }

    /// <summary>The asynchronous version of <see cref="Save(Stream, XisfWriteOptions?, CancellationToken)"/>.</summary>
    /// <param name="stream">A writable stream.</param>
    /// <param name="options">The checksums, alignment and inline size of the blocks, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the writing.</param>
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

    private bool IsSource(string target) =>
        _source?.FilePath is { } source
        && string.Equals(source, target, OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private void ReleaseSource()
    {
        _source?.Dispose();
        _source = null;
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

    /// <summary>Closes the file this instance reads its pixels from, if any. Images read on demand can no longer be read after.</summary>
    public void Dispose() => ReleaseSource();
}
