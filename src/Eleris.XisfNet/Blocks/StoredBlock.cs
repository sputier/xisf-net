using System.Globalization;
using System.Xml.Linq;

namespace Eleris.XisfNet.Blocks;

/// <summary>A data block read from a file: where it is, how to decode it, and how to read it.</summary>
internal sealed class StoredBlock
{
    /// <summary>The size of the chunks in which an attached block is read: a multiple of every item size.</summary>
    internal const int ChunkSize = 1 << 20;

    private readonly byte[]? _encoded;
    private readonly ByteSource? _source;
    private readonly XisfReadOptions _options;
    private bool _verified;

    private readonly ReadBudget? _budget;

    private StoredBlock(XisfDataBlock info, BlockCompression? compression, byte[]? encoded, ByteSource? source, string context, XisfReadOptions options,
        ReadBudget? budget = null)
    {
        _budget = budget;
        Info = info;
        Compression = compression;
        _encoded = encoded;
        _source = source;
        Context = context;
        _options = options;
    }

    public XisfDataBlock Info { get; }

    public BlockCompression? Compression { get; }

    /// <summary>Names the element of the block in the messages.</summary>
    public string Context { get; }

    /// <summary>The number of bytes of the data, after decompression.</summary>
    public long DataSize => Compression?.UncompressedSize ?? Info.Size;

    /// <summary>Whether the block is attached uncompressed: its bytes can be read in chunks, or in part.</summary>
    public bool IsDirect => _source is not null && Info.Location == XisfBlockLocation.Attachment && Compression is null;

    /// <summary>Whether reading only a part of the block would skip the verification of its checksum.</summary>
    public bool MustReadWhole => Info.ChecksumAlgorithm != XisfChecksumAlgorithm.None && _options.VerifyChecksums && !_verified;

    /// <summary>Creates a block from bytes in memory, already decoded and decompressed.</summary>
    public static StoredBlock FromMemory(byte[] data, XisfByteOrder byteOrder, string context, XisfReadOptions options) =>
        new(new XisfDataBlock(XisfBlockLocation.Inline, 0, data.Length, null, byteOrder, XisfChecksumAlgorithm.None, null, null, null, null),
            null, data, null, context, options)
        { _verified = true };

    /// <summary>
    /// Reads the data block attributes of an element (<c>location</c>, <c>byteOrder</c>, <c>checksum</c>, <c>compression</c>,
    /// <c>subblocks</c>). Returns null when the element has no <c>location</c>.
    /// </summary>
    public static StoredBlock? Parse(XElement element, string context, ByteSource? source, XisfReadOptions options, ReadBudget budget)
    {
        string? location = (string?)element.Attribute("location");
        if (location is null) return null;
        location = location.Trim();

        var byteOrder = XisfByteOrder.LittleEndian;
        string? order = (string?)element.Attribute("byteOrder");
        if (order is not null)
        {
            byteOrder = order.Trim() switch
            {
                "little" => XisfByteOrder.LittleEndian,
                "big" => XisfByteOrder.BigEndian,
                _ => throw new XisfException($"{context}: the byte order '{order}' is neither 'little' nor 'big'."),
            };
        }

        var algorithm = XisfChecksumAlgorithm.None;
        string? digest = null;
        string? checksum = (string?)element.Attribute("checksum");
        if (checksum is not null)
        {
            int colon = checksum.IndexOf(':');
            if (colon < 0 || !Checksums.TryParse(checksum[..colon].Trim(), out algorithm))
                throw new XisfException($"{context}: the checksum '{checksum}' is not algorithm:digest with an algorithm of XISF 1.0.");
            digest = checksum[(colon + 1)..].Trim().ToLowerInvariant();
            if (digest.Length != 2 * Checksums.DigestLength(algorithm) || !digest.All(char.IsAsciiHexDigit))
                throw new XisfException($"{context}: the {Checksums.Name(algorithm)} digest '{digest}' is not {Checksums.DigestLength(algorithm)} bytes in hexadecimal.");
        }

        XElement? data = null;
        string? compressionText = (string?)element.Attribute("compression");
        string? subblocksText = (string?)element.Attribute("subblocks");
        if (location == "embedded")
        {
            data = element.Elements().FirstOrDefault(e => e.Name.LocalName == "Data" && XisfNames.IsXisf(e.Name))
                ?? throw new XisfException($"{context}: the location is 'embedded' but there is no Data child element.");
            // The Data element of an embedded block carries its compression; the checksum stays on the element that owns the block.
            if (data.Attribute("compression") is { } dataCompression)
            {
                compressionText = dataCompression.Value;
                subblocksText = (string?)data.Attribute("subblocks");
            }
        }

        BlockCompression? compression = compressionText is null ? null : BlockCompression.Parse(compressionText, subblocksText, context, options);

        XisfDataBlock Info(XisfBlockLocation kind, long position, long size, string? encoding, string? reference) =>
            new(kind, position, size, encoding, byteOrder, algorithm, digest, compressionText, subblocksText, reference);

        if (location.StartsWith("url(", StringComparison.Ordinal) || location.StartsWith("path(", StringComparison.Ordinal))
        {
            int open = location.IndexOf('('), close = location.LastIndexOf(')');
            if (close < open) throw new XisfException($"{context}: the location '{location}' has no closing parenthesis.");
            var kind = location[0] == 'u' ? XisfBlockLocation.Url : XisfBlockLocation.Path;
            return new StoredBlock(Info(kind, 0, -1, null, location[(open + 1)..close]), compression, null, null, context, options, budget);
        }

        string[] parts = location.Split(':');
        switch (parts[0])
        {
            case "inline" when parts.Length == 2:
            {
                string encoding = parts[1];
                byte[] bytes = Decode(Text(element), encoding, context, options);
                return new StoredBlock(Info(XisfBlockLocation.Inline, 0, bytes.Length, encoding, null), compression, bytes, null, context, options, budget);
            }
            case "embedded" when parts.Length == 1:
            {
                string encoding = (string?)data!.Attribute("encoding")
                    ?? throw new XisfException($"{context}: the Data element of an embedded block has no encoding attribute.");
                byte[] bytes = Decode(Text(data), encoding, context, options);
                return new StoredBlock(Info(XisfBlockLocation.Embedded, 0, bytes.Length, encoding, null), compression, bytes, null, context, options, budget);
            }
            case "attachment" when parts.Length == 3:
            {
                long position = ParseLong(parts[1], "position", context), size = ParseLong(parts[2], "size", context);
                if (source is null) throw new XisfException($"{context}: an attached block cannot be read without its file.");
                if (position > source.Length || size > source.Length - position)
                    throw new XisfException($"{context}: the attached block at {position} of {size} bytes goes beyond the end of the file ({source.Length} bytes).");
                return new StoredBlock(Info(XisfBlockLocation.Attachment, position, size, null, null), compression, null, source, context, options, budget);
            }
            default:
                throw new XisfException($"{context}: the location '{location}' is not valid.");
        }
    }

    private static long ParseLong(string text, string what, string context)
    {
        if (!ulong.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong value) || value > long.MaxValue)
            throw new XisfException($"{context}: the attachment {what} '{text}' is not a valid number.");
        return (long)value;
    }

    /// <summary>The text of an element, without its child elements.</summary>
    internal static string Text(XElement element) =>
        string.Concat(element.Nodes().OfType<XText>().Select(t => t.Value));

    private static byte[] Decode(string text, string encoding, string context, XisfReadOptions options)
    {
        try
        {
            byte[] bytes = encoding switch
            {
                "base64" => Convert.FromBase64String(text),
                "hex" => Convert.FromHexString(string.Concat(text.Where(c => !char.IsWhiteSpace(c)))),
                _ => throw new XisfException($"{context}: the encoding '{encoding}' is neither 'base64' nor 'hex'."),
            };
            if (bytes.Length > options.MaxBlockSize)
                throw new XisfLimitExceededException($"{context}: the block holds {bytes.Length} bytes, more than MaxBlockSize ({options.MaxBlockSize}).",
                    nameof(options.MaxBlockSize));
            return bytes;
        }
        catch (FormatException e)
        {
            throw new XisfException($"{context}: the {encoding} data is not valid: {e.Message}", e);
        }
    }

    /// <summary>Whether the data can be decoded by this version: in this file, and compressed with a codec that is available.</summary>
    public bool IsAvailable => !IsExternal && (Compression is null || Compression.IsAvailable);

    private bool IsExternal => Info.Location is XisfBlockLocation.Url or XisfBlockLocation.Path;

    private void EnsureReadable()
    {
        EnsureInFile();
        if (Compression is { IsAvailable: false } c) c.ThrowUnavailable(Context);
    }

    private void EnsureInFile()
    {
        if (IsExternal)
            throw new NotSupportedException($"{Context}: the data is in an external resource ({Info}); distributed XISF units are not supported by this version of the library.");
    }

    private void CheckSizeForMemory() => CheckSizeForMemory(Info.Size);

    /// <summary>Refuses to hold in memory more bytes than <see cref="XisfReadOptions.MaxBlockSize"/>, or than an array can hold.</summary>
    public void CheckSizeForMemory(long size)
    {
        if (size > _options.MaxBlockSize)
            throw new XisfLimitExceededException($"{Context}: the block holds {size} bytes, more than MaxBlockSize ({_options.MaxBlockSize}).",
                nameof(_options.MaxBlockSize));
        if (size > Array.MaxLength)
            throw new XisfLimitExceededException($"{Context}: the block holds {size} bytes, more than an array can hold.", nameof(_options.MaxBlockSize));
    }

    /// <summary>The stored bytes, checksum verified, then decompressed.</summary>
    public byte[] ReadAll(CancellationToken cancellationToken)
    {
        EnsureReadable();
        return Finish(ReadStored(cancellationToken));
    }

    /// <summary>The stored bytes, checksum verified, then decompressed; the file is read asynchronously.</summary>
    public async Task<byte[]> ReadAllAsync(CancellationToken cancellationToken)
    {
        EnsureReadable();
        return Finish(await ReadStoredAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>The bytes as stored (compressed, if they are), checksum verified.</summary>
    public byte[] ReadStored(CancellationToken cancellationToken)
    {
        EnsureInFile();
        if (_encoded is not null) return Verified(_encoded);
        CheckSizeForMemory();
        var stored = new byte[Info.Size];
        for (int done = 0; done < stored.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int n = Math.Min(ChunkSize, stored.Length - done);
            _source!.ReadExactly(Info.Position + done, stored.AsSpan(done, n));
            done += n;
        }
        return Verified(stored);
    }

    /// <summary>The asynchronous version of <see cref="ReadStored"/>.</summary>
    public async Task<byte[]> ReadStoredAsync(CancellationToken cancellationToken)
    {
        EnsureInFile();
        if (_encoded is not null) return Verified(_encoded);
        CheckSizeForMemory();
        var stored = new byte[Info.Size];
        for (int done = 0; done < stored.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int n = Math.Min(ChunkSize, stored.Length - done);
            await _source!.ReadExactlyAsync(Info.Position + done, stored.AsMemory(done, n), cancellationToken).ConfigureAwait(false);
            done += n;
        }
        return Verified(stored);
    }

    /// <summary>The same block, with its stored bytes held in memory instead of read from the file.</summary>
    public StoredBlock InMemory(byte[] stored) => new(Info, Compression, stored, null, Context, _options, _budget) { _verified = true };

    /// <summary>
    /// Takes from the budget of the file the bytes that loading the block holds: its data, and its stored bytes when they are compressed
    /// (only the stored bytes when its codec is not available, since they are kept as they are).
    /// </summary>
    public void ChargeForLoad()
    {
        if (_budget is null || IsExternal) return;
        long stored = _encoded is null ? Info.Size : 0;
        long data = Compression is null ? 0 : Math.Max(0, Compression.UncompressedSize);
        _budget.Charge(Compression is { IsAvailable: false } ? stored : stored + data, Context);
    }

    private byte[] Verified(byte[] stored)
    {
        if (MustReadWhole) Verify(Checksums.Compute(Info.ChecksumAlgorithm, stored));
        return stored;
    }

    private byte[] Finish(byte[] stored) => Compression is null ? stored : Compression.Decompress(stored, Context);

    private void Verify(string actual)
    {
        if (actual != Info.Checksum)
            throw new XisfChecksumException(
                $"{Context}: the {Checksums.Name(Info.ChecksumAlgorithm)} checksum of the data is {actual}, but the file says {Info.Checksum}: the data is damaged.",
                Info.ChecksumAlgorithm, Info.Checksum!, actual);
        _verified = true;
    }

    /// <summary>
    /// Opens a cursor on the bytes of the data from <paramref name="start"/>, <paramref name="count"/> of them. An attached uncompressed
    /// block is read in chunks; the others are read whole at the first read. The checksum is verified when the whole block is read.
    /// </summary>
    public BlockCursor OpenCursor(long start, long count, CancellationToken cancellationToken)
    {
        EnsureReadable();
        if (start < 0 || count < 0 || start > DataSize || count > DataSize - start) throw new ArgumentOutOfRangeException(nameof(count));
        return new BlockCursor(this, start, count, cancellationToken);
    }

    /// <summary>Reads, in order, the bytes of a range of the data of a block.</summary>
    internal sealed class BlockCursor : IDisposable
    {
        private readonly StoredBlock _block;
        private readonly long _start;
        private readonly long _count;
        private readonly CancellationToken _cancellationToken;
        private readonly ChecksumHasher? _hasher;
        private byte[]? _data;
        private long _done;

        public BlockCursor(StoredBlock block, long start, long count, CancellationToken cancellationToken)
        {
            _block = block;
            _start = start;
            _count = count;
            _cancellationToken = cancellationToken;
            if (block.IsDirect && block.MustReadWhole && start == 0 && count == block.Info.Size)
                _hasher = new ChecksumHasher(block.Info.ChecksumAlgorithm);
        }

        /// <summary>The number of bytes not read yet.</summary>
        public long Remaining => _count - _done;

        /// <summary>Fills the buffer, or what remains of the range; returns the number of bytes, 0 at the end.</summary>
        public int Read(Span<byte> buffer)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            int n = (int)Math.Min(buffer.Length, Remaining);
            if (n == 0) return 0;
            if (_block.IsDirect)
            {
                _block._source!.ReadExactly(_block.Info.Position + _start + _done, buffer[..n]);
            }
            else
            {
                _data ??= _block.ReadAll(_cancellationToken);
                _data.AsSpan((int)(_start + _done), n).CopyTo(buffer);
            }
            Advance(buffer[..n]);
            return n;
        }

        /// <summary>The asynchronous version of <see cref="Read"/>.</summary>
        public async ValueTask<int> ReadAsync(Memory<byte> buffer)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            int n = (int)Math.Min(buffer.Length, Remaining);
            if (n == 0) return 0;
            if (_block.IsDirect)
            {
                await _block._source!.ReadExactlyAsync(_block.Info.Position + _start + _done, buffer[..n], _cancellationToken).ConfigureAwait(false);
            }
            else
            {
                _data ??= await _block.ReadAllAsync(_cancellationToken).ConfigureAwait(false);
                _data.AsSpan((int)(_start + _done), n).CopyTo(buffer.Span);
            }
            Advance(buffer.Span[..n]);
            return n;
        }

        private void Advance(ReadOnlySpan<byte> chunk)
        {
            _hasher?.Append(chunk);
            _done += chunk.Length;
            if (_done == _count && _hasher is not null) _block.Verify(_hasher.GetHexDigest());
        }

        public void Dispose() => _hasher?.Dispose();
    }
}
