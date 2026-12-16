using System.Xml.Linq;

namespace Eleris.XisfNet.Blocks;

/// <summary>A data block read from a file: where it is, how to decode it, and how to read it.</summary>
internal sealed class StoredBlock
{
    /// <summary>
    /// The size of the chunks in which an attached block is read: a multiple of every item size. Measured on a 140 MB image, 4 MiB
    /// chunks read no faster than 1 MiB ones, which stay in the processor cache while their byte order is fixed or their checksum computed.
    /// </summary>
    internal const int ChunkSize = 1 << 20;

    private readonly byte[]? _encoded;
    private readonly ByteSource? _source;
    private readonly XisfReadOptions _options;
    private bool _verified;

    private readonly ReadBudget? _budget;
    private readonly BlockResources? _resources;
    private ResolvedBlock? _resolved;

    private StoredBlock(XisfDataBlock info, BlockCompression? compression, byte[]? encoded, ByteSource? source, string context, XisfReadOptions options,
        ReadBudget? budget = null, BlockResources? resources = null)
    {
        _budget = budget;
        _resources = resources;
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

    /// <summary>The number of bytes of the data, after decompression; -1 when unknown (an external block not resolved yet).</summary>
    public long DataSize => Compression?.UncompressedSize ?? StoredSize;

    /// <summary>
    /// The number of bytes the data must have, after decompression, or -1: the size of the pixels of an image, checked when the block is
    /// in another file, whose size is only known once it is resolved.
    /// </summary>
    public long ExpectedDataSize { get; set; } = -1;

    /// <summary>The number of bytes stored, -1 when unknown (an external block not resolved yet).</summary>
    private long StoredSize => _encoded?.Length ?? (IsExternal ? _resolved?.Size ?? -1 : Info.Size);

    /// <summary>The bytes the block is read from: the file, or the external resource once resolved.</summary>
    private ByteSource? Source => IsExternal ? _resolved?.Source : _source;

    /// <summary>The position of the block in <see cref="Source"/>.</summary>
    private long Position => IsExternal ? _resolved?.Position ?? 0 : Info.Position;

    /// <summary>
    /// Whether the block is attached uncompressed, or in an external resource resolved: its bytes can be read in chunks, or in part.
    /// </summary>
    public bool IsDirect => IsStreamable && Compression is null;

    /// <summary>Whether the stored bytes are in a file or resource, not in memory: they can be read in chunks, or in part.</summary>
    private bool IsStreamable => _encoded is null && Source is not null && (Info.Location == XisfBlockLocation.Attachment || IsExternal);

    /// <summary>
    /// Whether the data can be read in part: not compressed, or compressed in sub-blocks that are decoded one at a time
    /// (<see cref="BlockCompression.DecodesByUnit"/>).
    /// </summary>
    private bool ReadsByUnit => Compression is null || Compression.DecodesByUnit;

    /// <summary>Whether reading only a part of the block would skip the verification of its checksum.</summary>
    public bool MustReadWhole => Info.ChecksumAlgorithm != XisfChecksumAlgorithm.None && _options.VerifyChecksums && !_verified;

    /// <summary>
    /// Verifies the checksum of a block in a file, not compressed or compressed in sub-blocks, by reading its stored bytes through, in chunks, once: the reads of a part of the block
    /// that follow need not verify it. Does nothing when there is nothing to verify, or when the block is read whole anyway.
    /// </summary>
    /// <returns>Whether the block was read through and its checksum verified by this call: its digest then describes the bytes as they
    /// are now.</returns>
    public bool VerifyWhole(CancellationToken cancellationToken)
    {
        if (!IsStreamable || !ReadsByUnit || !MustReadWhole) return false;
        using var hasher = new ChecksumHasher(Info.ChecksumAlgorithm);
        byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(ChunkSize);
        try
        {
            long size = StoredSize;
            for (long done = 0; done < size;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int n = (int)Math.Min(ChunkSize, size - done);
                Source!.ReadExactly(Position + done, buffer.AsSpan(0, n));
                hasher.Append(buffer.AsSpan(0, n));
                done += n;
            }
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
        }
        Verify(hasher.GetHexDigest());
        return true;
    }

    /// <summary>The asynchronous version of <see cref="VerifyWhole"/>.</summary>
    public async Task<bool> VerifyWholeAsync(CancellationToken cancellationToken)
    {
        if (!IsStreamable || !ReadsByUnit || !MustReadWhole) return false;
        using var hasher = new ChecksumHasher(Info.ChecksumAlgorithm);
        byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(ChunkSize);
        try
        {
            long size = StoredSize;
            for (long done = 0; done < size;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int n = (int)Math.Min(ChunkSize, size - done);
                await Source!.ReadExactlyAsync(Position + done, buffer.AsMemory(0, n), cancellationToken).ConfigureAwait(false);
                hasher.Append(buffer.AsSpan(0, n));
                done += n;
            }
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
        }
        Verify(hasher.GetHexDigest());
        return true;
    }

    /// <summary>
    /// Reads the data block attributes of an element (<c>location</c>, <c>byteOrder</c>, <c>checksum</c>, <c>compression</c>,
    /// <c>subblocks</c>). Returns null when the element has no <c>location</c>.
    /// </summary>
    public static StoredBlock? Parse(XElement element, string context, ByteSource? source, XisfReadOptions options, ReadBudget budget,
        BlockResources? resources = null)
    {
        string? location = (string?)element.Attribute("location");
        if (location is null) return null;
        location = location.Trim();

        XElement? data = null;
        if (location == "embedded")
            data = element.Elements().FirstOrDefault(e => e.Name.LocalName == "Data" && XisfNames.IsXisf(e.Name))
                ?? throw new XisfException($"{context}: the location is 'embedded' but there is no Data child element.");
        // Section 10.6 puts the compression of an embedded block on its Data element; the specification does not say where its checksum and
        // byte order go: they are read from the element of the block, else from its Data element.
        string? Attribute(string name) => (string?)element.Attribute(name) ?? (string?)data?.Attribute(name);

        var byteOrder = XisfByteOrder.LittleEndian;
        string? order = Attribute("byteOrder");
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
        string? checksum = Attribute("checksum");
        if (checksum is not null)
        {
            int colon = checksum.IndexOf(':');
            if (colon < 0 || !Checksums.TryParse(checksum[..colon].Trim(), out algorithm))
                throw new XisfException($"{context}: the checksum '{checksum}' is not algorithm:digest with an algorithm of XISF 1.0.");
            digest = checksum[(colon + 1)..].Trim().ToLowerInvariant();
            if (digest.Length != 2 * Checksums.DigestLength(algorithm) || !digest.All(char.IsAsciiHexDigit))
                throw new XisfException($"{context}: the {Checksums.Name(algorithm)} digest '{digest}' is not {Checksums.DigestLength(algorithm)} bytes in hexadecimal.");
        }

        string? compressionText = (string?)element.Attribute("compression");
        string? subblocksText = (string?)element.Attribute("subblocks");
        // The compression of an embedded block is on its Data element (section 10.6); on the element of the block, it was read as well.
        if (data?.Attribute("compression") is { } dataCompression)
        {
            compressionText = dataCompression.Value;
            subblocksText = (string?)data.Attribute("subblocks");
        }

        BlockCompression? compression = compressionText is null ? null : BlockCompression.Parse(compressionText, subblocksText, context, options);

        XisfDataBlock Info(XisfBlockLocation kind, long position, long size, string? encoding, string? reference, ulong? id = null) =>
            new(kind, position, size, encoding, byteOrder, algorithm, digest, XisfCompression.FromStored(compression), compressionText,
                subblocksText, reference, id);

        if (location.StartsWith("url(", StringComparison.Ordinal) || location.StartsWith("path(", StringComparison.Ordinal))
        {
            // The last parenthesis closes: a path or a URL may hold parentheses, the index id after it cannot.
            int open = location.IndexOf('('), close = location.LastIndexOf(')');
            if (close < open) throw new XisfException($"{context}: the location '{ExternalPaths.Shown(location)}' has no closing parenthesis.");
            var kind = location[0] == 'u' ? XisfBlockLocation.Url : XisfBlockLocation.Path;
            // Section 10.2: external blocks do not occur in a monolithic file.
            if (resources?.Monolithic == true)
                throw new XisfException($"{context}: the location '{ExternalPaths.Shown(location)}' is an external block, which a monolithic file cannot have (section 10.2).");
            var info = Info(kind, 0, -1, null, location[(open + 1)..close], ParseIndexId(location[(close + 1)..], location, context));
            resources?.Register(info);
            return new StoredBlock(info, compression, null, null, context, options, budget, resources);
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
                long position = BlockCompression.ParseSize(parts[1], "attachment position", context), size = BlockCompression.ParseSize(parts[2], "attachment size", context);
                if (source is null) throw new XisfException($"{context}: an attached block cannot be read without its file.");
                if (position > source.Length || size > source.Length - position)
                    throw new XisfException($"{context}: the attached block at {position} of {size} bytes goes beyond the end of the file ({source.Length} bytes).");
                return new StoredBlock(Info(XisfBlockLocation.Attachment, position, size, null, null), compression, null, source, context, options, budget);
            }
            default:
                throw new XisfException($"{context}: the location '{ExternalPaths.Shown(location)}' is not valid.");
        }
    }

    /// <summary>
    /// The index id that may follow the parentheses of an external location (<c>path(...):id</c>): an unsigned integer in a form of
    /// sections 8.3.1 and 8.3.2 (section 10.3): hexadecimal with <c>0x</c> as the specification recommends, decimal, octal or binary. A
    /// number without prefix is decimal. Null when nothing follows.
    /// </summary>
    private static ulong? ParseIndexId(string suffix, string location, string context)
    {
        suffix = suffix.Trim();
        if (suffix.Length == 0) return null;
        string digits = suffix[0] == ':' ? suffix[1..].Trim() : throw new XisfException($"{context}: the location '{ExternalPaths.Shown(location)}' has text after its parenthesis that is not ':index-id'.");
        if (PropertyCodec.TryParseInteger(digits, 0, ulong.MaxValue, out Int128 id)) return (ulong)id;
        throw new XisfException($"{context}: the index id of the location '{ExternalPaths.Shown(location)}' is not a 64-bit unsigned integer (such as 0x1f or 31).");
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

    /// <summary>Whether the data can be decoded by this version: not compressed, or compressed with a codec that is available.</summary>
    public bool IsAvailable => Compression is null || Compression.IsAvailable;

    /// <summary>Whether the bytes are in another file or resource (a distributed unit), and not loaded in memory.</summary>
    public bool IsExternal => _encoded is null && Info.Location is (XisfBlockLocation.Url or XisfBlockLocation.Path);

    /// <summary>
    /// Opens the resource of an external block and finds the block in it, once; does nothing for the other blocks. The synchronous
    /// version waits for the URL resolver.
    /// </summary>
    public void Resolve(CancellationToken cancellationToken)
    {
        if (!IsExternal || _resolved is not null) return;
        Apply(Resources.Resolve(Info, Context, cancellationToken));
    }

    /// <summary>The asynchronous version of <see cref="Resolve"/>.</summary>
    public async ValueTask ResolveAsync(CancellationToken cancellationToken)
    {
        if (!IsExternal || _resolved is not null) return;
        Apply(await Resources.ResolveAsync(Info, Context, cancellationToken).ConfigureAwait(false));
    }

    private BlockResources Resources =>
        _resources ?? throw new XisfExternalBlockException($"{Context}: the block is in another resource, which cannot be read without its header.", Info.Reference ?? "");

    private void Apply(ResolvedBlock resolved)
    {
        if (Compression is not null && resolved.UncompressedSize > 0 && Compression.UncompressedSize >= 0 && resolved.UncompressedSize != Compression.UncompressedSize)
            throw new XisfException(
                $"{Context}: the block index says the block decompresses to {resolved.UncompressedSize} bytes, but its compression attribute says {Compression.UncompressedSize}.");
        if (Compression is null && ExpectedDataSize >= 0 && resolved.Size != ExpectedDataSize)
            throw new XisfException($"{Context}: the pixels need {ExpectedDataSize} bytes, but the external block holds {resolved.Size}.");
        Interlocked.CompareExchange(ref _resolved, resolved, null);
    }

    /// <summary>
    /// Checks, before the caller allocates for the data, that the block can deliver it: its codec is available, an external block is
    /// found and of the size announced, and a compressed block can decompress to its size. Reads nothing of the data.
    /// </summary>
    public void Preflight(CancellationToken cancellationToken)
    {
        EnsureReadable();
        Resolve(cancellationToken);
        CheckFeasible();
    }

    /// <summary>The asynchronous version of <see cref="Preflight"/>.</summary>
    public async ValueTask PreflightAsync(CancellationToken cancellationToken)
    {
        EnsureReadable();
        await ResolveAsync(cancellationToken).ConfigureAwait(false);
        CheckFeasible();
    }

    /// <summary>
    /// Checks that the block can decompress to its size (<see cref="BlockCompression.CheckFeasible"/>), then admits it against the ratio of
    /// the file as a whole (<see cref="ReadBudget.AdmitDecompression"/>): called before anything is allocated for its output.
    /// </summary>
    private void CheckFeasible()
    {
        if (Compression is not { } compression || StoredSize < 0) return;
        compression.CheckFeasible(StoredSize, Context, _options);
        Admit(compression);
    }

    private volatile bool _admitted;

    /// <summary>Counts the block once in the ratio of the file (<see cref="ReadBudget.AdmitDecompression"/>); its size is known.</summary>
    private void Admit(BlockCompression compression)
    {
        if (_admitted || _budget is null) return;
        // An InMemory copy (whose bytes would count against the header) is only made of a block already admitted, or never decompressed.
        var (resource, length) = _encoded is not null ? (_budget.HeaderResource, _budget.HeaderLength)
            : IsExternal ? (_resolved!.Resource, _resolved.Source.Length)
            : ((object)_source!, _source!.Length);
        _budget.AdmitDecompression(Info, resource, length, StoredSize, compression.UncompressedSize, _options.MaxDecompressionRatio, compression.Codec, Context);
        _admitted = true;
    }

    /// <summary>
    /// Checks and admits the block (<see cref="CheckFeasible"/>) when its codec is available and its size known, before the blocks of the
    /// file are loaded: <c>Read</c> refuses a file whose image blocks together exceed the ratio before it decompresses any of them.
    /// </summary>
    public void AdmitAhead()
    {
        if (Compression is { IsAvailable: true } && (!IsExternal || _resolved is not null)) CheckFeasible();
    }

    private volatile bool _feasible;

    /// <summary>
    /// <see cref="CheckFeasible"/> once per block, for the reads of units: it walks every sub-block, so doing it for each unit read would
    /// cost the square of the number of sub-blocks, which a header can make a million. The sizes do not change once the block is resolved.
    /// </summary>
    private void CheckFeasibleOnce()
    {
        if (_feasible) return;
        CheckFeasible();
        _feasible = true;
    }

    private void EnsureReadable()
    {
        if (Compression is { IsAvailable: false } c) c.ThrowUnavailable(Context);
    }

    private void CheckSizeForMemory() => CheckSizeForMemory(StoredSize);

    /// <summary>Refuses to hold in memory more bytes than <see cref="XisfReadOptions.MaxBlockSize"/>, or than an array can hold.</summary>
    public void CheckSizeForMemory(long size)
    {
        if (size > _options.MaxBlockSize)
            throw new XisfLimitExceededException($"{Context}: the block holds {size} bytes, more than MaxBlockSize ({_options.MaxBlockSize}).",
                nameof(_options.MaxBlockSize));
        if (size > Array.MaxLength)
            throw new XisfLimitExceededException($"{Context}: the block holds {size} bytes, more than an array can hold.", nameof(_options.MaxBlockSize), raisable: false);
    }

    /// <summary>
    /// The stored bytes, checksum verified, then decompressed. The array of a compressed block is a new one that the caller owns; that of
    /// a block held in memory uncompressed is the block's own.
    /// </summary>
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
        if (_encoded is not null) return Verified(_encoded);
        Resolve(cancellationToken);
        CheckSizeForMemory();
        var stored = AllocateStored();
        // The checksum is computed chunk by chunk while each is still in the processor cache, not in a second pass over the block.
        using var hasher = MustReadWhole ? new ChecksumHasher(Info.ChecksumAlgorithm) : null;
        for (int done = 0; done < stored.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int n = Math.Min(ChunkSize, stored.Length - done);
            Source!.ReadExactly(Position + done, stored.AsSpan(done, n));
            hasher?.Append(stored.AsSpan(done, n));
            done += n;
        }
        if (hasher is not null) Verify(hasher.GetHexDigest());
        return stored;
    }

    /// <summary>
    /// The array the stored bytes are read into. Every byte of it is written by the reads, or a read fails and the array is dropped, so
    /// it is not cleared first: clearing a block of hundreds of megabytes costs as much as copying it.
    /// </summary>
    private byte[] AllocateStored() => GC.AllocateUninitializedArray<byte>((int)StoredSize);

    /// <summary>The asynchronous version of <see cref="ReadStored"/>.</summary>
    public async Task<byte[]> ReadStoredAsync(CancellationToken cancellationToken)
    {
        if (_encoded is not null) return Verified(_encoded);
        await ResolveAsync(cancellationToken).ConfigureAwait(false);
        CheckSizeForMemory();
        var stored = AllocateStored();
        // The checksum is computed chunk by chunk while each is still in the processor cache, not in a second pass over the block.
        using var hasher = MustReadWhole ? new ChecksumHasher(Info.ChecksumAlgorithm) : null;
        for (int done = 0; done < stored.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int n = Math.Min(ChunkSize, stored.Length - done);
            await Source!.ReadExactlyAsync(Position + done, stored.AsMemory(done, n), cancellationToken).ConfigureAwait(false);
            hasher?.Append(stored.AsSpan(done, n));
            done += n;
        }
        if (hasher is not null) Verify(hasher.GetHexDigest());
        return stored;
    }

    /// <summary>The same block, with its stored bytes held in memory instead of read from the file.</summary>
    public StoredBlock InMemory(byte[] stored) =>
        new(Info, Compression, stored, null, Context, _options, _budget, _resources) { _verified = true, _admitted = _admitted, ExpectedDataSize = ExpectedDataSize };

    /// <summary>
    /// Takes from the budget of the file the bytes that loading the block holds: its data, and its stored bytes when they are compressed
    /// (only the stored bytes when its codec is not available, since they are kept as they are).
    /// </summary>
    /// <param name="decompresses">False when the block is only kept as stored (an unknown element, written back as it is): it is then
    /// neither checked nor counted in the ratio of the file.</param>
    public void ChargeForLoad(bool decompresses = true)
    {
        if (_budget is null) return;
        // The callers resolve an external block first, asynchronously when they are: resolving here would block on the URL resolver.
        if (IsExternal && _resolved is null) throw new InvalidOperationException($"{Context}: the external block must be resolved before it is loaded.");
        // The ratio first: a block the file cannot afford is refused as such, not as the total limit it would have exceeded.
        if (decompresses && Compression is { IsAvailable: true }) CheckFeasible();
        long stored = _encoded is null ? StoredSize : 0;
        long data = Compression is null ? 0 : Math.Max(0, Compression.UncompressedSize);
        _budget.Charge(Compression is { IsAvailable: false } ? stored : stored + data, Context);
    }

    private byte[] Verified(byte[] stored)
    {
        if (MustReadWhole) Verify(Checksums.Compute(Info.ChecksumAlgorithm, stored));
        return stored;
    }

    private byte[] Finish(byte[] stored)
    {
        if (Compression is null) return stored;
        CheckFeasibleOnce();   // admitted before the output is allocated, whoever reads the block
        return Compression.Decompress(stored, Context, _options);
    }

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
    /// block is read in chunks, and a block compressed in sub-blocks one sub-block at a time; the others are read whole at the first
    /// read. The checksum is verified when the whole block is read. With <paramref name="keepUnits"/>, a decoded unit that is asked for
    /// twice in a row is kept for the next read (<see cref="DecodedUnitCache"/>).
    /// </summary>
    public BlockCursor OpenCursor(long start, long count, CancellationToken cancellationToken, bool keepUnits = false)
    {
        EnsureReadable();
        Resolve(cancellationToken);
        if (start < 0 || count < 0 || start > DataSize || count > DataSize - start) throw new ArgumentOutOfRangeException(nameof(count));
        return new BlockCursor(this, start, count, keepUnits, cancellationToken);
    }

    /// <summary>
    /// The decoded unit of a compressed block that holds the byte <paramref name="offset"/> of its data: a sub-block when the block
    /// is divided into sub-blocks that can be decoded alone, else the whole block. Memory is bounded by the unit, which is never larger
    /// than <see cref="XisfReadOptions.MaxBlockSize"/>.
    /// </summary>
    private (byte[] Data, long Start) GetUnit(long offset, bool keep, CancellationToken cancellationToken)
    {
        var compression = Compression!;
        if (compression.DecodesByUnit) CheckFeasibleOnce();   // the sizes of the sub-blocks are sound before they are added up
        int unit = compression.UnitAt(offset);
        var (start, _) = compression.UnitData(unit);
        var cache = keep ? _budget?.DecodedUnits : null;
        if (cache?.TryGet(this, unit) is { } hit) return (hit, start);
        cache?.Evict();
        byte[] data;
        if (!compression.DecodesByUnit)
        {
            data = ReadAll(cancellationToken);
        }
        else
        {
            CheckFeasibleOnce();
            VerifyWhole(cancellationToken);
            var (storedStart, storedLength) = compression.UnitStored(unit);
            if (_encoded is not null)
            {
                Verified(_encoded);
                data = compression.DecompressUnit(unit, _encoded.AsSpan((int)storedStart, (int)storedLength));
            }
            else
            {
                CheckSizeForMemory(storedLength);
                byte[] stored = GC.AllocateUninitializedArray<byte>((int)storedLength);
                Source!.ReadExactly(Position + storedStart, stored);
                data = compression.DecompressUnit(unit, stored);
            }
        }
        cache?.Offer(this, unit, data);
        return (data, start);
    }

    /// <summary>The asynchronous version of <see cref="GetUnit"/>; the file is read asynchronously.</summary>
    private async ValueTask<(byte[] Data, long Start)> GetUnitAsync(long offset, bool keep, CancellationToken cancellationToken)
    {
        var compression = Compression!;
        if (compression.DecodesByUnit) CheckFeasibleOnce();   // the sizes of the sub-blocks are sound before they are added up
        int unit = compression.UnitAt(offset);
        var (start, _) = compression.UnitData(unit);
        var cache = keep ? _budget?.DecodedUnits : null;
        if (cache?.TryGet(this, unit) is { } hit) return (hit, start);
        cache?.Evict();
        byte[] data;
        if (!compression.DecodesByUnit)
        {
            data = await ReadAllAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            CheckFeasibleOnce();
            await VerifyWholeAsync(cancellationToken).ConfigureAwait(false);
            var (storedStart, storedLength) = compression.UnitStored(unit);
            if (_encoded is not null)
            {
                Verified(_encoded);
                data = compression.DecompressUnit(unit, _encoded.AsSpan((int)storedStart, (int)storedLength));
            }
            else
            {
                CheckSizeForMemory(storedLength);
                byte[] stored = GC.AllocateUninitializedArray<byte>((int)storedLength);
                await Source!.ReadExactlyAsync(Position + storedStart, stored, cancellationToken).ConfigureAwait(false);
                data = compression.DecompressUnit(unit, stored);
            }
        }
        cache?.Offer(this, unit, data);
        return (data, start);
    }

    /// <summary>Reads, in order, the bytes of a range of the data of a block.</summary>
    internal sealed class BlockCursor : IDisposable
    {
        private readonly StoredBlock _block;
        private readonly long _start;
        private readonly long _count;
        private readonly bool _keepUnits;
        private readonly CancellationToken _cancellationToken;
        private readonly ChecksumHasher? _hasher;
        private byte[]? _data;
        private long _dataStart;
        private long _done;

        public BlockCursor(StoredBlock block, long start, long count, bool keepUnits, CancellationToken cancellationToken)
        {
            _block = block;
            _start = start;
            _count = count;
            _keepUnits = keepUnits;
            _cancellationToken = cancellationToken;
            if (block.IsDirect && block.MustReadWhole && start == 0 && count == block.StoredSize)
                _hasher = new ChecksumHasher(block.Info.ChecksumAlgorithm);
        }

        /// <summary>The number of bytes not read yet.</summary>
        public long Remaining => _count - _done;

        /// <summary>Whether the data read from is the held array, from <see cref="_dataStart"/>, and the next byte is in it.</summary>
        private bool InData(long position) => _data is not null && position >= _dataStart && position - _dataStart < _data.Length;

        /// <summary>Fills the buffer, or what remains of the range; returns the number of bytes, 0 at the end.</summary>
        public int Read(Span<byte> buffer)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            int n = (int)Math.Min(buffer.Length, Remaining);
            if (n == 0) return 0;
            if (_block.IsDirect)
            {
                _block.Source!.ReadExactly(_block.Position + _start + _done, buffer[..n]);
            }
            else
            {
                for (int copied = 0; copied < n;)
                {
                    long position = _start + _done + copied;
                    if (!InData(position))
                    {
                        _cancellationToken.ThrowIfCancellationRequested();
                        if (_block.Compression is null) (_data, _dataStart) = (_block.ReadAll(_cancellationToken), 0);
                        else (_data, _dataStart) = _block.GetUnit(position, _keepUnits, _cancellationToken);
                    }
                    copied += CopyFromData(position, buffer[copied..n]);
                }
            }
            Advance(buffer[..n]);
            return n;
        }

        /// <summary>Copies the bytes of the held array that follow <paramref name="position"/>, as many as the destination takes.</summary>
        private int CopyFromData(long position, Span<byte> destination)
        {
            var source = _data.AsSpan((int)(position - _dataStart));
            int take = Math.Min(source.Length, destination.Length);
            source[..take].CopyTo(destination);
            return take;
        }

        /// <summary>Fills the whole buffer, which must not be longer than what remains of the range.</summary>
        public void ReadExactly(Span<byte> buffer)
        {
            if (buffer.Length > Remaining) throw new ArgumentOutOfRangeException(nameof(buffer), "The buffer is longer than what remains of the range.");
            Read(buffer);
        }

        /// <summary>The asynchronous version of <see cref="Read"/>.</summary>
        public async ValueTask<int> ReadAsync(Memory<byte> buffer)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            int n = (int)Math.Min(buffer.Length, Remaining);
            if (n == 0) return 0;
            if (_block.IsDirect)
            {
                await _block.Source!.ReadExactlyAsync(_block.Position + _start + _done, buffer[..n], _cancellationToken).ConfigureAwait(false);
            }
            else
            {
                for (int copied = 0; copied < n;)
                {
                    long position = _start + _done + copied;
                    if (!InData(position))
                    {
                        _cancellationToken.ThrowIfCancellationRequested();
                        if (_block.Compression is null) (_data, _dataStart) = (await _block.ReadAllAsync(_cancellationToken).ConfigureAwait(false), 0);
                        else (_data, _dataStart) = await _block.GetUnitAsync(position, _keepUnits, _cancellationToken).ConfigureAwait(false);
                    }
                    copied += CopyFromData(position, buffer.Span[copied..n]);
                }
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
