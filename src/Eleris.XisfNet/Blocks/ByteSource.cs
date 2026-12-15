using Microsoft.Win32.SafeHandles;

namespace Eleris.XisfNet.Blocks;

/// <summary>Random access to the bytes of a monolithic file: a file on disk, a seekable stream, or an array.</summary>
internal abstract class ByteSource : IDisposable
{
    /// <summary>The number of bytes of the file.</summary>
    public abstract long Length { get; }

    /// <summary>The full path of the file on disk, or null for a stream or an array.</summary>
    public virtual string? FilePath => null;

    /// <summary>Reads up to <c>buffer.Length</c> bytes at a position; returns the number read, 0 at the end.</summary>
    protected abstract int ReadAt(long position, Span<byte> buffer);

    /// <summary>Reads up to <c>buffer.Length</c> bytes at a position, asynchronously; returns the number read, 0 at the end.</summary>
    protected abstract ValueTask<int> ReadAtAsync(long position, Memory<byte> buffer, CancellationToken cancellationToken);

    /// <summary>Fills the buffer from a position, or throws an <see cref="XisfException"/> if the file ends before.</summary>
    public void ReadExactly(long position, Span<byte> buffer)
    {
        int done = 0;
        while (done < buffer.Length)
        {
            int n = ReadAt(position + done, buffer[done..]);
            if (n <= 0) throw Truncated(position, buffer.Length);
            done += n;
        }
    }

    /// <summary>Fills the buffer from a position asynchronously, or throws an <see cref="XisfException"/> if the file ends before.</summary>
    public async ValueTask ReadExactlyAsync(long position, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        int done = 0;
        while (done < buffer.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int n = await ReadAtAsync(position + done, buffer[done..], cancellationToken).ConfigureAwait(false);
            if (n <= 0) throw Truncated(position, buffer.Length);
            done += n;
        }
    }

    private static XisfException Truncated(long position, int count) =>
        new($"The file ends before the {count} bytes expected at position {position}: it is truncated.");

    /// <inheritdoc />
    public virtual void Dispose() { }
}

/// <summary>A file on disk, read by position through a handle: several images can be read at the same time.</summary>
internal sealed class FileByteSource : ByteSource
{
    private readonly SafeFileHandle _handle;
    private readonly long _length;

    public FileByteSource(string path)
    {
        FilePath = Path.GetFullPath(path);
        _handle = File.OpenHandle(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            _length = RandomAccess.GetLength(_handle);
        }
        catch
        {
            _handle.Dispose();
            throw;
        }
    }

    public override long Length => _length;

    public override string FilePath { get; }

    protected override int ReadAt(long position, Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_handle.IsClosed, this);
        return RandomAccess.Read(_handle, buffer, position);
    }

    protected override ValueTask<int> ReadAtAsync(long position, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_handle.IsClosed, this);
        return RandomAccess.ReadAsync(_handle, buffer, position, cancellationToken);
    }

    public override void Dispose() => _handle.Dispose();
}

/// <summary>A seekable stream that belongs to the caller. Reads are serialized: a seek and a read are one operation.</summary>
internal sealed class StreamByteSource : ByteSource
{
    private readonly Stream _stream;
    private readonly long _origin;
    private readonly long _length;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;

    public StreamByteSource(Stream stream)
    {
        _stream = stream;
        _origin = stream.Position;
        _length = stream.Length - _origin;
    }

    public override long Length => _length;

    protected override int ReadAt(long position, Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _gate.Wait();
        try
        {
            _stream.Position = _origin + position;
            return _stream.Read(buffer);
        }
        finally
        {
            _gate.Release();
        }
    }

    protected override async ValueTask<int> ReadAtAsync(long position, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _stream.Position = _origin + position;
            return await _stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    // The stream belongs to the caller: it is not closed here.
    public override void Dispose()
    {
        _disposed = true;
    }
}

/// <summary>Bytes already in memory.</summary>
internal sealed class MemoryByteSource(byte[] bytes, int length) : ByteSource
{
    public override long Length => length;

    protected override int ReadAt(long position, Span<byte> buffer)
    {
        if (position >= length) return 0;
        int n = (int)Math.Min(buffer.Length, length - position);
        bytes.AsSpan((int)position, n).CopyTo(buffer);
        return n;
    }

    protected override ValueTask<int> ReadAtAsync(long position, Memory<byte> buffer, CancellationToken cancellationToken) =>
        ValueTask.FromResult(ReadAt(position, buffer.Span));
}
