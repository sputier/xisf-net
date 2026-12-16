using System.Runtime.ExceptionServices;

namespace Eleris.XisfNet.Blocks;

/// <summary>Where the bytes of an external block are, once its resource is open.</summary>
// Resource: what the ratio of the file counts the stored bytes against (ReadBudget.AdmitDecompression), equal whenever the resource is
// opened again: the identity of a file, the same through every link to it, or the entry of a URL.
internal sealed record ResolvedBlock(ByteSource Source, long Position, long Size, long UncompressedSize, object Resource);

/// <summary>
/// The external resources of a distributed unit: the files of its <c>path(...)</c> locations and the resources of its <c>url(...)</c>
/// locations. Each is opened once, when a block first needs it, read-only, and closed with the file; at most
/// <see cref="XisfReadOptions.MaxExternalResources"/> are open at once. The block index of a data blocks file is read once. Safe to use
/// from several threads: each resource has its own gate, so a slow URL does not hold back the other resources.
/// </summary>
internal sealed class BlockResources(string? headerDirectory, XisfReadOptions options) : IDisposable
{
    /// <summary>Whether the header is the one of a monolithic file, where external blocks do not occur (section 10.2).</summary>
    public bool Monolithic { get; set; }

    /// <summary>A resource, by key: opened at most once at a time, under its gate.</summary>
    private sealed class Entry(string name)
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public string Name => name;

        /// <summary>The open bytes, or null; read and written under a lock on the entry.</summary>
        public ByteSource? Source { get; set; }

        /// <summary>Whether a block of the resource was looked up by index id: the resource is a data blocks file, kept open.</summary>
        public bool Indexed { get; set; }

        public BlocksFile.Index? Index { get; set; }

        /// <summary>The error of a block index that could not be read: a damaged file is read once, not once per block.</summary>
        public ExceptionDispatchInfo? IndexError { get; set; }
    }

    private readonly object _sync = new();
    private readonly Dictionary<string, Entry> _entries = new(KeyComparer.Instance);
    private readonly HashSet<string> _references = new(StringComparer.Ordinal);
    private int _open;
    private bool _disposed;

    /// <summary>Records the reference of a <c>path(...)</c> block, so that a save can tell whether it would replace a file read lazily.</summary>
    public void Register(XisfDataBlock info)
    {
        if (info.Location != XisfBlockLocation.Path) return;
        lock (_sync) _references.Add(info.Reference!);
    }

    /// <summary>
    /// Whether a block of the unit may be read from a file at <paramref name="fullPath"/>. The paths are compared as written, links not
    /// followed: a link between them only costs a load that was not needed.
    /// </summary>
    public bool MayRead(string fullPath)
    {
        string[] references;
        lock (_sync) references = [.. _references];
        foreach (string reference in references)
        {
            try
            {
                string path = ExternalPaths.Resolve(reference, headerDirectory, options.AllowedBlockDirectories, "", followLinks: false);
                if (string.Equals(path, fullPath, ExternalPaths.Comparison)) return true;
            }
            catch (XisfExternalBlockException)
            {
                // Refused: never read.
            }
        }
        return false;
    }

    /// <summary>Opens the resource of a block and finds the block in it; waits for the URL resolver if it is asynchronous.</summary>
    public ResolvedBlock Resolve(XisfDataBlock info, string context, CancellationToken cancellationToken)
    {
        var task = ResolveCore(info, context, sync: true, cancellationToken);
        return task.IsCompleted ? task.Result : task.AsTask().GetAwaiter().GetResult();
    }

    /// <summary>The asynchronous version of <see cref="Resolve"/>.</summary>
    public ValueTask<ResolvedBlock> ResolveAsync(XisfDataBlock info, string context, CancellationToken cancellationToken) =>
        ResolveCore(info, context, sync: false, cancellationToken);

    private async ValueTask<ResolvedBlock> ResolveCore(XisfDataBlock info, string context, bool sync, CancellationToken cancellationToken)
    {
        string reference = info.Reference!;
        string key;
        string? path = null;
        Uri? uri = null;
        if (info.Location == XisfBlockLocation.Path)
        {
            path = ExternalPaths.Resolve(reference, headerDirectory, options.AllowedBlockDirectories, context);
            key = "path:" + path;
        }
        else
        {
            uri = ParseUrl(reference, context);
            key = "url:" + uri.AbsoluteUri;
        }

        Entry entry;
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_entries.TryGetValue(key, out entry!))
            {
                entry = new Entry(reference);
                _entries.Add(key, entry);
            }
        }

        if (sync) entry.Gate.Wait(cancellationToken);
        else await entry.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ByteSource? bytes;
            lock (entry) bytes = entry.Source;
            if (bytes is null)
            {
                Reserve(reference, context);
                try
                {
                    bytes = path is not null ? OpenFile(path, reference, context) : await OpenUrl(uri!, reference, context, sync, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    Unreserve();
                    throw;
                }
                lock (_sync)
                {
                    if (_disposed)
                    {
                        // Disposed while the resource was being opened: it is not kept.
                        bytes.Dispose();
                        _open--;
                        throw new ObjectDisposedException(nameof(BlockResources));
                    }
                    lock (entry) entry.Source = bytes;
                }
            }

            object resource = bytes is FileByteSource file ? file.Identity : entry;
            if (info.BlockIndexId is not { } id) return new ResolvedBlock(bytes, 0, bytes.Length, -1, resource);
            entry.Indexed = true;
            entry.IndexError?.Throw();
            if (entry.Index is null)
            {
                try
                {
                    entry.Index = sync
                        ? BlocksFile.ReadIndex(bytes, options.MaxBlockIndexElements, ExternalPaths.Shown(entry.Name), cancellationToken)
                        : await BlocksFile.ReadIndexAsync(bytes, options.MaxBlockIndexElements, ExternalPaths.Shown(entry.Name), cancellationToken).ConfigureAwait(false);
                }
                catch (XisfException e)
                {
                    entry.IndexError = ExceptionDispatchInfo.Capture(e);
                    throw;
                }
            }
            var found = entry.Index.Find(id, bytes.Length, context, ExternalPaths.Shown(entry.Name));
            // Find checked both against the length of the file, a long: they fit.
            return new ResolvedBlock(bytes, (long)found.Position, (long)found.Length,
                found.UncompressedLength > (ulong)long.MaxValue ? -1 : (long)found.UncompressedLength, resource);
        }
        finally
        {
            entry.Gate.Release();
        }
    }

    /// <summary>
    /// Compares the keys of the resources: a path without case on Windows and macOS, as their file systems do; a URL always with its
    /// case, since two URLs that differ only by it are two resources.
    /// </summary>
    private sealed class KeyComparer : IEqualityComparer<string>
    {
        public static readonly KeyComparer Instance = new();

        private static bool IgnoresCase(string key) =>
            ExternalPaths.Comparison == StringComparison.OrdinalIgnoreCase && key.StartsWith("path:", StringComparison.Ordinal);

        public bool Equals(string? x, string? y) =>
            x is not null && y is not null && IgnoresCase(x) == IgnoresCase(y)
            && string.Equals(x, y, IgnoresCase(x) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

        public int GetHashCode(string key) =>
            IgnoresCase(key) ? StringComparer.OrdinalIgnoreCase.GetHashCode(key) : StringComparer.Ordinal.GetHashCode(key);
    }

    /// <summary>Counts a resource about to be opened, or refuses it when <see cref="XisfReadOptions.MaxExternalResources"/> are open.</summary>
    private void Reserve(string reference, string context)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_open >= options.MaxExternalResources)
                throw new XisfLimitExceededException(
                    $"{context}: opening '{ExternalPaths.Shown(reference)}' would hold more than MaxExternalResources ({options.MaxExternalResources}) external files and resources open at once.",
                    nameof(XisfReadOptions.MaxExternalResources));
            _open++;
        }
    }

    private void Unreserve()
    {
        lock (_sync) _open--;
    }

    /// <summary>
    /// Closes the resources that hold a single block (not a data blocks file), once their blocks are loaded into memory: <c>Read</c>
    /// loads a unit of many files without holding them all open, and the reader closes them after each property value. Only for those
    /// sequential loads: a block resolved before and not loaded could not be read after, so this is never called on a file in use.
    /// </summary>
    public void ReleaseWholeFiles()
    {
        lock (_sync)
        {
            foreach (var entry in _entries.Values)
            {
                lock (entry)
                {
                    if (entry.Indexed || entry.Source is null) continue;
                    entry.Source.Dispose();
                    entry.Source = null;
                    _open--;
                }
            }
        }
    }

    private static Uri ParseUrl(string reference, string context)
    {
        if (reference.Length > ExternalPaths.MaxReferenceLength)
            throw new XisfExternalBlockException($"{context}: the block URL '{ExternalPaths.Shown(reference)}' is longer than {ExternalPaths.MaxReferenceLength} characters.", reference);
        if (!Uri.TryCreate(reference.Trim(), UriKind.Absolute, out var uri))
            throw new XisfExternalBlockException($"{context}: the block URL '{ExternalPaths.Shown(reference)}' is not an absolute URI.", reference);
        if (uri.IsFile || uri.IsUnc)
            throw new XisfExternalBlockException(
                $"{context}: the block URL '{ExternalPaths.Shown(reference)}' is refused: local files are read through path(...) locations, not url(...).", reference);
        return uri;
    }

    private static FileByteSource OpenFile(string path, string reference, string context)
    {
        try
        {
            if (Directory.Exists(path)) throw new UnauthorizedAccessException("It is a directory.");
            return new FileByteSource(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new XisfExternalBlockException($"{context}: the block file '{ExternalPaths.Shown(reference)}' cannot be opened: {e.Message}", reference, e);
        }
    }

    private async ValueTask<ByteSource> OpenUrl(Uri uri, string reference, string context, bool sync, CancellationToken cancellationToken)
    {
        string shown = ExternalPaths.Shown(reference);
        var resolver = options.UrlResolver
            ?? throw new XisfExternalBlockException(
                $"{context}: the block is in the URL '{shown}', and XisfReadOptions.UrlResolver is not set: the library never fetches a URL by itself.", reference);
        Stream? stream;
        try
        {
            var pending = resolver(uri, cancellationToken);
            stream = sync && !pending.IsCompleted ? pending.AsTask().GetAwaiter().GetResult() : await pending.ConfigureAwait(false);
        }
        catch (Exception e) when (e is not (OperationCanceledException or XisfException))
        {
            throw new XisfExternalBlockException($"{context}: the URL resolver failed for '{shown}': {e.Message}", reference, e);
        }
        if (stream is null) throw new XisfExternalBlockException($"{context}: the URL resolver returned no stream for '{shown}'.", reference);
        try
        {
            if (!stream.CanRead) throw new XisfExternalBlockException($"{context}: the URL resolver returned a stream that cannot be read for '{shown}'.", reference);
            if (stream.CanSeek) return new StreamByteSource(stream, ownsStream: true);
            using (stream)
            {
                return sync
                    ? MemoryByteSource.Copy(stream, options.MaxInputBytes, nameof(options.MaxInputBytes), cancellationToken)
                    : await MemoryByteSource.CopyAsync(stream, options.MaxInputBytes, nameof(options.MaxInputBytes), cancellationToken).ConfigureAwait(false);
            }
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Closes every resource open. It does not wait for a resolution in progress: a resource opened after this is closed at once, and
    /// its read fails with an <see cref="ObjectDisposedException"/>.
    /// </summary>
    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var entry in _entries.Values)
            {
                lock (entry)
                {
                    entry.Source?.Dispose();
                    entry.Source = null;
                }
            }
            _open = 0;
        }
    }
}
