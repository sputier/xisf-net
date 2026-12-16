using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Eleris.XisfNet.Blocks;
using Eleris.XisfNet.Signatures;

namespace Eleris.XisfNet;

/// <summary>
/// Writes a monolithic file: the preamble, the XML header, then the attached blocks, each at a multiple of the block alignment. The
/// positions of the blocks are written in the header, whose length depends on them: they are computed again until the header fits.
/// </summary>
internal static partial class XisfWriter
{
    private const string Comment =
        "\nExtensible Image Serialization Format - XISF version 1.0\nCreated with Eleris.XisfNet - https://github.com/sputier/xisf-net\n";

    /// <summary>A data block to write: its element, and its bytes, in memory or read from a file while writing.</summary>
    private sealed class Block(XElement element)
    {
        public XElement Element { get; } = element;

        /// <summary>The stored bytes, little-endian, compressed when <see cref="Compression"/> is set.</summary>
        public byte[]? Data { get; set; }

        /// <summary>The size of the items, so that only whole items are swapped.</summary>
        public int ItemSize { get; set; } = 1;

        /// <summary>An image whose bytes are not known yet.</summary>
        public XisfImage? Image { get; set; }

        /// <summary>A block of a file not known yet (an unknown element), copied as it is.</summary>
        public StoredBlock? Unknown { get; set; }

        /// <summary>A block of a file read in chunks while writing, uncompressed.</summary>
        public StoredBlock? Source { get; set; }

        public int ComponentSize { get; set; } = 1;
        public long Size { get; set; }
        public string? Checksum { get; set; }
        public BlockCompression? Compression { get; set; }

        /// <summary>How the block is to be compressed, or null when it is written as it is (blocks copied from a file).</summary>
        public XisfCompression? Request { get; set; }

        /// <summary>The level of the codec-independent scale that the compression used, or null.</summary>
        public int? NeutralLevel { get; set; }
        public bool Inline { get; set; }

        /// <summary>The compression and sub-blocks attributes of bytes copied as they were stored, still compressed.</summary>
        public (string Compression, string? Subblocks)? StoredCompression { get; set; }

        /// <summary>The byte order of bytes copied as they were stored.</summary>
        public XisfByteOrder StoredByteOrder { get; set; }
        public long Position { get; set; }

        /// <summary>The size of the data once decompressed, for the block index of a distributed unit; 0 when not compressed.</summary>
        public long UncompressedSize { get; set; }

        /// <summary>The unique id of the block in the block index of a distributed unit.</summary>
        public ulong Id { get; set; }
    }

    private sealed class Plan(XDocument document, List<Block> blocks, XElement metadata)
    {
        public XDocument Document => document;
        public List<Block> Blocks => blocks;
        public XElement Metadata => metadata;
    }

    public static void Write(XisfFile file, Stream output, XisfWriteOptions options, CancellationToken cancellationToken)
    {
        var plan = Build(file, options);
        CheckNoExternalBlock(plan);
        Prepare(plan, options, cancellationToken);
        AddBlockMetadata(plan, options);
        byte[] header = Layout(plan, options);
        output.Write(Preamble(header.Length));
        output.Write(header);
        WriteAttached(output, plan, XisfNames.PreambleSize + header.LongLength, cancellationToken);
        output.Flush();
    }

    public static async Task WriteAsync(XisfFile file, Stream output, XisfWriteOptions options, CancellationToken cancellationToken)
    {
        var plan = Build(file, options);
        CheckNoExternalBlock(plan);
        await PrepareAsync(plan, options, cancellationToken).ConfigureAwait(false);
        AddBlockMetadata(plan, options);
        byte[] header = Layout(plan, options);
        await output.WriteAsync(Preamble(header.Length), cancellationToken).ConfigureAwait(false);
        await output.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await WriteAttachedAsync(output, plan, XisfNames.PreambleSize + header.LongLength, cancellationToken).ConfigureAwait(false);
        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes a distributed unit: the header file (<c>.xish</c>), whose blocks too large to be inline are written in a data blocks file
    /// (<c>.xisb</c>) named <paramref name="blocksFileName"/>, next to the header, and referenced as <c>path(@header_dir/name):id</c>.
    /// </summary>
    public static void WriteDistributed(XisfFile file, Stream headerOutput, Stream blocksOutput, string blocksFileName, XisfWriteOptions options,
        CancellationToken cancellationToken)
    {
        var plan = Build(file, options);
        Prepare(plan, options, cancellationToken);
        AddBlockMetadata(plan, options);
        var (header, index) = LayoutDistributed(plan, options, blocksFileName);
        headerOutput.Write(header);
        headerOutput.Flush();
        blocksOutput.Write(index);
        WriteAttached(blocksOutput, plan, index.LongLength, cancellationToken);
        blocksOutput.Flush();
    }

    /// <summary>The asynchronous version of <see cref="WriteDistributed"/>.</summary>
    public static async Task WriteDistributedAsync(XisfFile file, Stream headerOutput, Stream blocksOutput, string blocksFileName, XisfWriteOptions options,
        CancellationToken cancellationToken)
    {
        var plan = Build(file, options);
        await PrepareAsync(plan, options, cancellationToken).ConfigureAwait(false);
        AddBlockMetadata(plan, options);
        var (header, index) = LayoutDistributed(plan, options, blocksFileName);
        await headerOutput.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await headerOutput.FlushAsync(cancellationToken).ConfigureAwait(false);
        await blocksOutput.WriteAsync(index, cancellationToken).ConfigureAwait(false);
        await WriteAttachedAsync(blocksOutput, plan, index.LongLength, cancellationToken).ConfigureAwait(false);
        await blocksOutput.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gets the bytes of every block, compressed when asked, with their checksums.</summary>
    private static void Prepare(Plan plan, XisfWriteOptions options, CancellationToken cancellationToken)
    {
        foreach (var block in plan.Blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (block.Image is not null) ResolveImage(block, options, cancellationToken);
            else if (block.Unknown is not null) SetStored(block, block.Unknown, block.Unknown.ReadStored(cancellationToken));
            Finish(block, options);
            if (block.Source is not null && options.ChecksumAlgorithm != XisfChecksumAlgorithm.None)
            {
                if (CanReuseChecksum(block, options) && block.Source.VerifyWhole(cancellationToken))
                {
                    block.Checksum = block.Source.Info.Checksum;
                    continue;
                }
                using var hasher = new ChecksumHasher(options.ChecksumAlgorithm);
                Stream(block, chunk => hasher.Append(chunk), cancellationToken);
                block.Checksum = hasher.GetHexDigest();
            }
        }
    }

    private static async Task PrepareAsync(Plan plan, XisfWriteOptions options, CancellationToken cancellationToken)
    {
        foreach (var block in plan.Blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (block.Image is not null) await ResolveImageAsync(block, options, cancellationToken).ConfigureAwait(false);
            else if (block.Unknown is not null) SetStored(block, block.Unknown, await block.Unknown.ReadStoredAsync(cancellationToken).ConfigureAwait(false));
            Finish(block, options);
            if (block.Source is not null && options.ChecksumAlgorithm != XisfChecksumAlgorithm.None)
            {
                if (CanReuseChecksum(block, options) && await block.Source.VerifyWholeAsync(cancellationToken).ConfigureAwait(false))
                {
                    block.Checksum = block.Source.Info.Checksum;
                    continue;
                }
                using var hasher = new ChecksumHasher(options.ChecksumAlgorithm);
                await StreamAsync(block, (buffer, n) => { hasher.Append(buffer.AsSpan(0, n)); return ValueTask.CompletedTask; }, cancellationToken)
                    .ConfigureAwait(false);
                block.Checksum = hasher.GetHexDigest();
            }
        }
    }

    /// <summary>
    /// Whether a block streamed from a file is written with the bytes it is stored with (little-endian) and has a checksum of the
    /// algorithm asked for: its digest is then the one to write, once verified. Verifying it reads the block through once, instead of
    /// once to verify it and once more to compute the same digest. The digest is reused only when it was verified just now, so that it
    /// describes the bytes copied next; when the block was verified earlier (the file may have changed since), or the reading options do
    /// not verify checksums, the digest is computed again.
    /// </summary>
    private static bool CanReuseChecksum(Block block, XisfWriteOptions options) =>
        block.Source!.IsDirect && block.Source.Info.ChecksumAlgorithm == options.ChecksumAlgorithm && block.Source.Info.ByteOrder == XisfByteOrder.LittleEndian;

    /// <summary>Writes the blocks that are not inline at their positions, the output being at <paramref name="position"/>.</summary>
    private static void WriteAttached(Stream output, Plan plan, long position, CancellationToken cancellationToken)
    {
        foreach (var block in plan.Blocks.Where(b => !b.Inline))
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteZeros(output, block.Position - position);
            if (block.Data is not null) output.Write(block.Data);
            else Stream(block, chunk => output.Write(chunk), cancellationToken);
            position = block.Position + block.Size;
        }
    }

    private static async Task WriteAttachedAsync(Stream output, Plan plan, long position, CancellationToken cancellationToken)
    {
        foreach (var block in plan.Blocks.Where(b => !b.Inline))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await WriteZerosAsync(output, block.Position - position, cancellationToken).ConfigureAwait(false);
            if (block.Data is not null) await output.WriteAsync(block.Data, cancellationToken).ConfigureAwait(false);
            else await StreamAsync(block, (buffer, n) => output.WriteAsync(buffer.AsMemory(0, n), cancellationToken), cancellationToken).ConfigureAwait(false);
            position = block.Position + block.Size;
        }
    }

    private static byte[] Preamble(int headerLength)
    {
        var preamble = new byte[XisfNames.PreambleSize];
        XisfNames.Signature.CopyTo(preamble);
        BinaryPrimitives.WriteUInt32LittleEndian(preamble.AsSpan(8), (uint)headerLength);
        return preamble;
    }

    private static readonly byte[] Zeros = new byte[64 * 1024];

    private static void WriteZeros(Stream output, long count)
    {
        for (; count > 0; count -= Zeros.Length)
            output.Write(Zeros, 0, (int)Math.Min(count, Zeros.Length));
    }

    private static async Task WriteZerosAsync(Stream output, long count, CancellationToken cancellationToken)
    {
        for (; count > 0; count -= Zeros.Length)
            await output.WriteAsync(Zeros.AsMemory(0, (int)Math.Min(count, Zeros.Length)), cancellationToken).ConfigureAwait(false);
    }

    private delegate void ChunkAction(ReadOnlySpan<byte> chunk);

    /// <summary>Reads a streamed block in chunks, turns them little-endian, and gives them to an action.</summary>
    private static void Stream(Block block, ChunkAction action, CancellationToken cancellationToken)
    {
        using var cursor = block.Source!.OpenCursor(0, block.Size, cancellationToken);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(StoredBlock.ChunkSize);
        try
        {
            int n;
            while ((n = cursor.Read(buffer.AsSpan(0, StoredBlock.ChunkSize))) > 0)
            {
                ToLittleEndian(block, buffer.AsSpan(0, n));
                action(buffer.AsSpan(0, n));
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static async Task StreamAsync(Block block, Func<byte[], int, ValueTask> action, CancellationToken cancellationToken)
    {
        using var cursor = block.Source!.OpenCursor(0, block.Size, cancellationToken);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(StoredBlock.ChunkSize);
        try
        {
            int n;
            while ((n = await cursor.ReadAsync(buffer.AsMemory(0, StoredBlock.ChunkSize)).ConfigureAwait(false)) > 0)
            {
                ToLittleEndian(block, buffer.AsSpan(0, n));
                await action(buffer, n).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static void ToLittleEndian(Block block, Span<byte> chunk)
    {
        if (block.Source!.Info.ByteOrder == XisfByteOrder.BigEndian) Endian.SwapInPlace(chunk, block.ComponentSize);
    }

    // ---- The plan: the header, and the blocks it points to ----

    private static Plan Build(XisfFile file, XisfWriteOptions options)
    {
        var blocks = new List<Block>();
        Action<XElement, byte[], int> BlockAdder(XisfCompression? request) =>
            (element, data, itemSize) => blocks.Add(new Block(element) { Data = data, ItemSize = itemSize, Request = request });
        var AddBlock = BlockAdder(options.Compression);

        XNamespace xsi = XisfNames.SchemaInstanceNamespace;
        var root = new XElement(XisfNames.Ns + "xisf",
            new XAttribute("version", XisfNames.Version),
            new XAttribute(XNamespace.Xmlns + "xsi", XisfNames.SchemaInstanceNamespace),
            new XAttribute(xsi + "schemaLocation", XisfNames.SchemaLocation));
        if (options.Signing is not null) root.SetAttributeValue("id", options.Signing.RootId);
        var document = new XDocument(new XComment(Comment), root);

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var image in file.Images)
        {
            if (image.Id is { } imageId && !ids.Add(imageId))
                throw new InvalidOperationException($"Two images have the id '{Shorten(imageId)}': it must be unique in the unit (section 11.5.2).");
            CheckUniqueIds(image.Properties, image.Id is { } named ? $"The properties of the image '{XisfText.Shorten(named)}'" : "The properties of an image");
            var request = image.Compression ?? options.Compression;
            // The properties, the thumbnail and the profile of an image follow its compression.
            var element = ImageElement(image, blocks, BlockAdder(request));
            root.Add(element);
            blocks.Add(new Block(element) { Image = image, Request = request });
        }
        CheckUniqueIds(file.Properties, "The standalone properties");
        foreach (var property in file.Properties)
            root.Add(PropertyCodec.ToElement(property, AddBlock));
        foreach (var unknown in file.UnknownElements)
        {
            // Extensions are children of the root, of any content; a core element kept as unknown holds only what XISF defines.
            if (XisfNames.IsDefined(unknown))
                XisfNames.CheckCoreContent(unknown, includeSelf: false, $"The {XisfText.Shorten(unknown.Name.LocalName)} element at the root");
            var clone = CloneUnknown(unknown, file.UnknownBlocks, blocks);
            if (clone is not null) root.Add(clone);
        }

        var metadata = new XElement(XisfNames.Ns + "Metadata");
        CheckUniqueIds(file.Metadata, "The metadata properties");
        foreach (var property in Metadata(file.Metadata, options))
            metadata.Add(PropertyCodec.ToElement(property, AddBlock));
        root.Add(metadata);
        return new Plan(document, blocks, metadata);
    }

    private static IEnumerable<XisfProperty> Metadata(XisfPropertyCollection existing, XisfWriteOptions options)
    {
        var metadata = new XisfPropertyCollection();
        foreach (var property in existing)
        {
            // Section 11.3: a Table belongs to an image or to the root, not to the Metadata element.
            if (property.Type == XisfPropertyType.Table)
                throw new InvalidOperationException($"The metadata hold the table property '{Shorten(property.Id)}'; a table belongs to an image or to XisfFile.Properties (section 11.3).");
            metadata.AddRaw(property);
        }
        // Those of the file that was read describe its blocks, not the ones written now; they are written again when blocks are compressed
        // or have checksums.
        metadata.Remove(CompressionCodecsId);
        metadata.Remove(CompressionLevelId);
        metadata.Remove(ChecksumAlgorithmsId);
        // Section 11.4.2: the brief description "should not be longer than 256 characters".
        if (metadata.Find("XISF:BriefDescription") is { Type: XisfPropertyType.String, Value: string brief } && brief.Length > MaxBriefDescription)
            throw new InvalidOperationException(
                $"XISF:BriefDescription holds {brief.Length} characters, more than the {MaxBriefDescription} allowed (section 11.4.2): put the longer text in XISF:Description.");
        // Section 11.4.1: the creator application holds the name and the version of the program, in a form people can read.
        if (options.CreatorApplication is { } creator && string.IsNullOrWhiteSpace(creator))
            throw new InvalidOperationException("XisfWriteOptions.CreatorApplication is empty; it holds the name and version of the program (section 11.4.1).");
        var now = DateTimeOffset.UtcNow;
        metadata.Set(new XisfProperty("XISF:CreationTime", XisfPropertyType.TimePoint, now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMillisecond))));
        metadata.Set(new XisfProperty("XISF:CreatorApplication", options.CreatorApplication ?? "Eleris.XisfNet " + LibraryVersion));
        metadata.Set(new XisfProperty("XISF:CreatorModule", "Eleris.XisfNet " + LibraryVersion));
        metadata.Set(new XisfProperty("XISF:CreatorOS", OperatingSystemName));
        metadata.Set(new XisfProperty("XISF:BlockAlignmentSize", XisfPropertyType.UInt16, options.BlockAlignment));
        metadata.Set(new XisfProperty("XISF:MaxInlineBlockSize", XisfPropertyType.UInt16, options.MaxInlineBlockSize));
        return metadata;
    }

    private const string CompressionCodecsId = "XISF:CompressionCodecs";
    private const string CompressionLevelId = "XISF:CompressionLevel";
    private const string ChecksumAlgorithmsId = "XISF:ChecksumAlgorithms";
    private const int MaxBriefDescription = 256;

    /// <summary>
    /// Describes the blocks of the file in its metadata, as section 11.4.2 recommends: the checksum algorithm when blocks have checksums,
    /// the codecs used when blocks are compressed, and the level (on the scale of 1 to 100) when the compressed blocks share one codec and
    /// one level (the level "should not be defined" when blocks are compressed with different codecs or parameters).
    /// </summary>
    private static void AddBlockMetadata(Plan plan, XisfWriteOptions options)
    {
        if (plan.Blocks.Any(b => b.Checksum is not null))
            AddMetadata(plan, new XisfProperty(ChecksumAlgorithmsId, Checksums.Name(options.ChecksumAlgorithm)));
        var used = plan.Blocks.Where(b => b.Compression is not null).ToList();
        var copied = plan.Blocks.Where(b => b.StoredCompression is not null).Select(b => CodecName(b.StoredCompression!.Value.Compression)).ToList();
        if (used.Count == 0 && copied.Count == 0) return;
        var codecs = used.Select(b => CodecName(b.Compression!.Format())).Concat(copied).Distinct(StringComparer.Ordinal).ToList();
        AddMetadata(plan, new XisfProperty(CompressionCodecsId, string.Join(',', codecs)));
        // Blocks copied as they were stored have a level that is not known.
        var levels = used.Select(b => b.NeutralLevel).Distinct().ToList();
        if (codecs.Count == 1 && copied.Count == 0 && levels is [{ } level])
            AddMetadata(plan, new XisfProperty(CompressionLevelId, XisfPropertyType.Int32, level));
    }

    private static string CodecName(string compression) => compression.Split(':')[0].Trim();

    private static void AddMetadata(Plan plan, XisfProperty property) =>
        plan.Metadata.Add(PropertyCodec.ToElement(property, (_, _, _) => { }));

    internal static string LibraryVersion
    {
        get
        {
            string? version = typeof(XisfWriter).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (version is null) return typeof(XisfWriter).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
            int plus = version.IndexOf('+');
            return plus < 0 ? version : version[..plus];
        }
    }

    private static string OperatingSystemName =>
        OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsLinux() ? "Linux" : OperatingSystem.IsMacOS() ? "macOS"
        : OperatingSystem.IsFreeBSD() ? "FreeBSD" : "Unknown";

    private static XElement ImageElement(XisfImage image, List<Block> blocks, Action<XElement, byte[], int> addBlock)
    {
        CheckImage(image);
        var e = new XElement(XisfNames.Ns + "Image");
        foreach (var attribute in image.UnknownAttributes) e.SetAttributeValue(attribute.Name, attribute.Value);
        var invariant = CultureInfo.InvariantCulture;
        e.SetAttributeValue("geometry", string.Join(':', image.Dimensions.Append(image.ChannelCount).Select(d => d.ToString(invariant))));
        e.SetAttributeValue("sampleFormat", image.SampleFormat.ToString());
        // Section 11.5.1: bounds are required for real floating point images; complex images have no representable range.
        // The default range of an integer image "should not be specified": other bounds of an integer image are written.
        var bounds = image.Bounds ?? (SampleFormats.IsReal(image.SampleFormat) ? new XisfBounds(0, 1) : null);
        if (bounds is { } range && SampleFormats.IsDefaultRange(image.SampleFormat, range)) bounds = null;
        if (bounds is { } b) e.SetAttributeValue("bounds", XisfText.Format(b.Lower) + ":" + XisfText.Format(b.Upper));
        e.SetAttributeValue("colorSpace", SampleFormats.ColorSpaceName(image.ColorSpace));
        if (image.PixelStorage == XisfPixelStorage.Normal) e.SetAttributeValue("pixelStorage", "Normal");
        if (image.ImageType is not null) e.SetAttributeValue("imageType", image.ImageType);
        if (image.Offset != 0) e.SetAttributeValue("offset", XisfText.Format(image.Offset));
        if (image.Orientation != XisfImageOrientation.None) e.SetAttributeValue("orientation", SampleFormats.OrientationName(image.Orientation));
        if (image.Id is not null) e.SetAttributeValue("id", image.Id);
        // RFC 9562 writes the hexadecimal digits of a UUID in lowercase; they are read in any case.
        if (image.Uuid is not null) e.SetAttributeValue("uuid", image.Uuid.ToLowerInvariant());

        foreach (var keyword in image.FitsKeywords)
        {
            var (name, value, comment) = FitsKeywordRules.Attributes(keyword);
            e.Add(new XElement(XisfNames.Ns + "FITSKeyword", new XAttribute("name", name), new XAttribute("value", value), new XAttribute("comment", comment)));
        }
        foreach (var property in image.Properties)
            e.Add(PropertyCodec.ToElement(property, addBlock));
        OptionalElements.Write(e, image, addBlock);
        // When an unknown optional element (a second Thumbnail, a profile with something unknown) is left out, the ones of its kind
        // that follow are left out too: the next one would otherwise be the first of its kind, and be read in its place.
        // The kinds by local name, as the reader matches them (an element without namespace is an XISF one).
        var leftOut = new HashSet<string>(StringComparer.Ordinal);
        string owner = image.Id is { } named ? $"The image '{XisfText.Shorten(named)}'" : "An image";
        foreach (var unknown in image.UnknownElements)
        {
            XisfNames.CheckCoreContent(unknown, includeSelf: true, owner);
            // Section 11.12: a thumbnail holds no ColorFilterArray, Thumbnail or Reference to a thumbnail (references are expanded on read).
            if (XisfNames.Is(unknown, "Thumbnail") && unknown.Elements().FirstOrDefault(c => XisfNames.Is(c, "ColorFilterArray") || XisfNames.Is(c, "Thumbnail")) is { } child)
                throw new InvalidOperationException(
                    $"{owner} has a Thumbnail with a {child.Name.LocalName} element, which is not allowed (section 11.12): remove it from UnknownElements before saving.");
        }
        foreach (var unknown in image.UnknownElements)
        {
            bool kind = OptionalElements.IsKind(unknown);
            var clone = kind && leftOut.Contains(unknown.Name.LocalName) ? null : CloneUnknown(unknown, image.UnknownBlocks, blocks);
            if (clone is not null) e.Add(clone);
            else if (kind) leftOut.Add(unknown.Name.LocalName);
        }
        return e;
    }

    /// <summary>
    /// Refuses the attributes of an image that a conforming encoder cannot write (section 11.5): a reader keeps them as they were read, so a
    /// file that breaks these rules can be read, but not written back before they are corrected.
    /// </summary>
    private static void CheckImage(XisfImage image)
    {
        if (image.Id is { } id && !XisfImage.IsValidId(id))
            throw new InvalidOperationException($"The image id '{Shorten(id)}' is not valid: XISF requires [_a-zA-Z][_a-zA-Z0-9]* (section 11.5.2).");
        if (image.Uuid is { } uuid && !XisfImage.IsValidUuid(uuid))
            throw new InvalidOperationException($"The image uuid '{Shorten(uuid)}' is not a version 4 UUID in its canonical text form (section 11.5.2).");
        if (image.ImageType is { } type && !XisfImage.IsValidImageType(type))
            throw new InvalidOperationException(
                $"The image type '{Shorten(type)}' is not one of XISF 1.0 (section 11.5.2): {string.Join(", ", XisfImage.ImageTypes)}.");
        if (!XisfImage.IsValidOffset(image.Offset))
            throw new InvalidOperationException($"The image offset {image.Offset.ToString(CultureInfo.InvariantCulture)} must be a finite number of at least 0 (section 11.5.2).");
        // Section 11.5.3.5: the group identifiers follow a rule, and a subgroup belongs to a group.
        foreach (string groupId in new[] { "Image:GroupId", "Image:SubgroupId" })
            if (image.Properties.Find(groupId) is { Value: string group } && !GroupIdPattern().IsMatch(group))
                throw new InvalidOperationException($"{groupId} '{Shorten(group)}' is not valid: XISF requires [_a-zA-Z0-9][_a-zA-Z0-9-.]* (section 11.5.3.5).");
        if (image.Properties.Find("Image:SubgroupId") is not null && image.Properties.Find("Image:GroupId") is null)
            throw new InvalidOperationException("The image has an Image:SubgroupId without Image:GroupId, which is not allowed (section 11.5.3.5).");
    }

    [GeneratedRegex(@"^[_a-zA-Z0-9][_a-zA-Z0-9\-.]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex GroupIdPattern();

    /// <summary>
    /// Refuses two properties with one identifier in a collection: section 8.4.1 makes an identifier unique for the object it belongs
    /// to. A file read can have them (both are kept); a save writes only one of each.
    /// </summary>
    private static void CheckUniqueIds(XisfPropertyCollection properties, string owner)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in properties)
            if (!ids.Add(property.Id))
                throw new InvalidOperationException(XisfException.Bounded(
                    $"{owner} hold two properties with the identifier '{XisfText.Shorten(property.Id)}'; it must be unique (section 8.4.1)."));
    }

    private static string Shorten(string text) => XisfException.Bounded(XisfText.Shorten(text));

    /// <summary>
    /// Copies an element that the library does not interpret. Its attached blocks, and those of its descendants, are written again at
    /// their new place; an attached block that could not be read from the file cannot be: the whole element is left out, since what would
    /// be left of it could be read as something else (a Thumbnail without the child that made it unknown is then validated as one).
    /// </summary>
    private static XElement? CloneUnknown(XElement original, Dictionary<XElement, StoredBlock> stored, List<Block> blocks)
    {
        var clone = new XElement(original);
        var originals = original.DescendantsAndSelf().ToList();
        var clones = clone.DescendantsAndSelf().ToList();
        var planned = new List<Block>();
        for (int i = 0; i < originals.Count; i++)
        {
            LowercaseHex(clones[i]);
            string? location = (string?)originals[i].Attribute("location");
            if (location is null || !location.TrimStart().StartsWith("attachment", StringComparison.Ordinal)) continue;
            if (!stored.TryGetValue(originals[i], out var block)) return null;
            // The bytes are copied as they are stored: compressed or not, in their byte order. Their attributes are written again.
            foreach (string name in PropertyCodec.BlockAttributes)
                clones[i].Attribute(name)?.Remove();
            planned.Add(new Block(clones[i]) { Unknown = block });
        }
        blocks.AddRange(planned);
        return clone;
    }

    /// <summary>
    /// Writes the hexadecimal digits of a block copied as it was in lowercase, as section 10.3 requires ("a lowercase hexadecimal
    /// representation shall be used"); a reader accepts both cases, so the bytes and their checksum are the same.
    /// </summary>
    private static void LowercaseHex(XElement element)
    {
        bool hex = ((string?)element.Attribute("location"))?.Trim() == "inline:hex"
            || (XisfNames.Is(element, "Data") && ((string?)element.Attribute("encoding"))?.Trim() == "hex");
        if (!hex || element.HasElements) return;
        foreach (var text in element.Nodes().OfType<XText>()) text.Value = text.Value.ToLowerInvariant();
    }

    /// <summary>
    /// Refuses a monolithic file whose header points to an external block (<c>url(...)</c> or <c>path(...)</c>), which section 10.2 does
    /// not allow: the library writes none, but an element it does not interpret is copied with its locations.
    /// </summary>
    private static void CheckNoExternalBlock(Plan plan)
    {
        foreach (var e in plan.Document.Root!.DescendantsAndSelf())
        {
            string? location = ((string?)e.Attribute("location"))?.TrimStart();
            if (location is not null && (location.StartsWith("url(", StringComparison.Ordinal) || location.StartsWith("path(", StringComparison.Ordinal)))
                throw new InvalidOperationException(XisfException.Bounded(
                    $"The {XisfText.Shorten(e.Name.LocalName)} element points to an external block ('{XisfText.Shorten(location)}'), which a monolithic file cannot hold (section 10.2): save the file with SaveDistributed, or remove the element from UnknownElements."));
        }
    }

    // ---- The bytes of each block ----

    private static void ResolveImage(Block block, XisfWriteOptions options, CancellationToken cancellationToken)
    {
        var image = block.Image!;
        image.StoredData?.Resolve(cancellationToken);
        if (CanCopyStored(image))
        {
            SetStored(block, image.StoredData!, image.StoredData!.ReadStored(cancellationToken));
            return;
        }
        if (CanStream(image, block, options))
        {
            SetStream(block, image);
            return;
        }
        byte[] data = image.MemoryData is { } memory && image.DataLayout == image.PixelStorage
            ? memory
            : image.GetBytes(image.PixelStorage, cancellationToken);
        SetImageData(block, image, data);
    }

    private static async Task ResolveImageAsync(Block block, XisfWriteOptions options, CancellationToken cancellationToken)
    {
        var image = block.Image!;
        if (image.StoredData is { } stored) await stored.ResolveAsync(cancellationToken).ConfigureAwait(false);
        if (CanCopyStored(image))
        {
            SetStored(block, image.StoredData!, await image.StoredData!.ReadStoredAsync(cancellationToken).ConfigureAwait(false));
            return;
        }
        if (CanStream(image, block, options))
        {
            SetStream(block, image);
            return;
        }
        byte[] data = image.MemoryData is { } memory && image.DataLayout == image.PixelStorage
            ? memory
            : await image.GetBytesAsync(image.PixelStorage, cancellationToken).ConfigureAwait(false);
        SetImageData(block, image, data);
    }

    /// <summary>
    /// Whether the pixels are compressed with a codec this version cannot decompress, in the order to write: they are then copied as they
    /// are stored, with their compression.
    /// </summary>
    private static bool CanCopyStored(XisfImage image) =>
        image.StoredData is { IsAvailable: false, Compression: not null } && image.DataLayout == image.PixelStorage;

    /// <summary>Takes the bytes of a block as they were stored, with their compression and byte order.</summary>
    private static void SetStored(Block block, StoredBlock source, byte[] stored)
    {
        block.Data = stored;
        block.StoredByteOrder = source.Info.ByteOrder;
        if (source.Info.CompressionAttribute is { } compression) block.StoredCompression = (compression, source.Info.SubblocksAttribute);
        block.UncompressedSize = Math.Max(0, source.Compression?.UncompressedSize ?? 0);
    }

    /// <summary>Whether the pixels can be copied from their file in chunks: attached uncompressed, in the order to write, not inline.</summary>
    private static bool CanStream(XisfImage image, Block block, XisfWriteOptions options) =>
        image.StoredData is { IsDirect: true } stored && image.DataLayout == image.PixelStorage && block.Request is not { IsActive: true }
        && stored.DataSize > options.MaxInlineBlockSize;

    private static void SetStream(Block block, XisfImage image)
    {
        block.Source = image.StoredData;
        block.ComponentSize = SampleFormats.ComponentSize(image.SampleFormat);
        block.ItemSize = SampleFormats.Size(image.SampleFormat);
        block.Size = image.StoredData!.DataSize;
    }

    private static void SetImageData(Block block, XisfImage image, byte[] data)
    {
        if (!BitConverter.IsLittleEndian)
        {
            data = (byte[])data.Clone();
            Endian.SwapInPlace(data, SampleFormats.ComponentSize(image.SampleFormat));
        }
        block.Data = data;
        block.ItemSize = SampleFormats.Size(image.SampleFormat);
        block.Image = null;
    }

    /// <summary>Compresses a block in memory when asked, and computes its checksum.</summary>
    private static void Finish(Block block, XisfWriteOptions options)
    {
        block.Image = null;
        block.Unknown = null;
        if (block.Data is null) return;
        if (block.Request is { IsActive: true } request && block.StoredCompression is null) Compress(block, request, options.MaxSubblockSize);
        if (block.Compression is not null) block.UncompressedSize = block.Compression.UncompressedSize;
        block.Size = block.Data.Length;
        if (options.ChecksumAlgorithm != XisfChecksumAlgorithm.None) block.Checksum = Checksums.Compute(options.ChecksumAlgorithm, block.Data);
    }

    /// <summary>Compresses the bytes of a block, unless that does not make them smaller.</summary>
    private static void Compress(Block block, XisfCompression request, int maxSubblockSize)
    {
        IBlockCodec codec = BlockCodecs.Find(request.CodecName!)!;
        int level = BlockCodecs.NativeLevel(codec, request.Level);
        var result = BlockCompression.Compress(block.Data!, codec.Name, level, request.Shuffle, block.ItemSize, maxSubblockSize);
        if (result is not var (compressed, compression)) return;
        block.Data = compressed;
        block.Compression = compression;
        block.NeutralLevel = request.Level is not null && codec.MaxLevel != 0 ? request.Level : BlockCodecs.NeutralLevel(codec, level);
    }

    // ---- The header ----

    /// <summary>Writes the attributes of the blocks in the header, and places the attached blocks after it.</summary>
    private static byte[] Layout(Plan plan, XisfWriteOptions options)
    {
        SetBlockAttributes(plan, options);
        var attached = plan.Blocks.Where(b => !b.Inline).ToList();
        long headerLength = 0;
        for (int round = 0; ; round++)
        {
            if (round == 32) throw new InvalidOperationException("The positions of the blocks do not settle.");
            long offset = XisfNames.PreambleSize + headerLength;
            foreach (var block in attached)
            {
                block.Position = Align(offset, options);
                offset = checked(block.Position + block.Size);
                block.Element.SetAttributeValue("location", FormattableString.Invariant($"attachment:{block.Position}:{block.Size}"));
            }
            byte[] header = SignedHeader(plan, options);
            if (header.Length <= headerLength) return header;
            headerLength = header.Length;
        }
    }

    /// <summary>
    /// Writes the attributes of the blocks in the header, and places the blocks that are not inline in a data blocks file, after its
    /// block index. Each gets a random unique id from xoshiro256**, as section 9.4 recommends, seeded for each save: a header that does
    /// not go with its data blocks file finds no block, rather than wrong ones.
    /// </summary>
    private static (byte[] Header, byte[] Index) LayoutDistributed(Plan plan, XisfWriteOptions options, string blocksFileName)
    {
        SetBlockAttributes(plan, options);
        var attached = plan.Blocks.Where(b => !b.Inline).ToList();
        var ids = new HashSet<ulong>();
        var random = new Xoshiro256StarStar();
        long offset = BlocksFile.IndexEnd(attached.Count);
        var entries = new List<(ulong, long, long, long)>(attached.Count);
        foreach (var block in attached)
        {
            ulong id;
            do id = random.Next();
            while (id == 0 || !ids.Add(id));
            block.Id = id;
            block.Position = Align(offset, options);
            offset = checked(block.Position + block.Size);
            // Section 10.3: the index id is an unsigned integer, "represented as a hexadecimal number" with its 0x prefix.
            block.Element.SetAttributeValue("location", FormattableString.Invariant($"path({ExternalPaths.HeaderDirectory}/{blocksFileName}):0x{id:x16}"));
            entries.Add((id, block.Position, block.Size, block.UncompressedSize));
        }
        return (SignedHeader(plan, options), BlocksFile.Header(entries));
    }

    /// <summary>The header, followed by its signature when the options ask for one.</summary>
    private static byte[] SignedHeader(Plan plan, XisfWriteOptions options)
    {
        byte[] header = Serialize(plan.Document);
        return options.Signing is null ? header : [.. header, .. SignatureWriter.Sign(header, options.Signing)];
    }

    private static long Align(long offset, XisfWriteOptions options) =>
        checked((offset + options.BlockAlignment - 1) / options.BlockAlignment * options.BlockAlignment);

    /// <summary>
    /// Writes the checksum, compression and byte order of every block, and the bytes of the blocks small enough to be in the header. A block
    /// in the header is inline, unless its element has child elements, or is an image or a thumbnail, whose pixels cannot be inline (section
    /// 11.5): it is then embedded, in a <c>Data</c> child that carries the <c>compression</c> and <c>subblocks</c> attributes (section 10.6).
    /// </summary>
    private static void SetBlockAttributes(Plan plan, XisfWriteOptions options)
    {
        foreach (var block in plan.Blocks)
        {
            var e = block.Element;
            if (block.Checksum is not null) e.SetAttributeValue("checksum", Checksums.Name(options.ChecksumAlgorithm) + ":" + block.Checksum);
            if (block.StoredByteOrder == XisfByteOrder.BigEndian) e.SetAttributeValue("byteOrder", "big");
            (string Compression, string? Subblocks)? compression =
                block.Compression is not null ? (block.Compression.Format(), block.Compression.FormatSubblocks()) : block.StoredCompression;
            if (block.Data is not null && block.Size <= options.MaxInlineBlockSize)
            {
                block.Inline = true;
                string text = Convert.ToBase64String(block.Data);
                if (e.HasElements || XisfNames.Is(e, "Image") || XisfNames.Is(e, "Thumbnail"))
                {
                    // A Data element read with the element, where it meant nothing (its block was not embedded), would be taken for this one.
                    e.Elements().Where(child => XisfNames.Is(child, "Data")).Remove();
                    e.SetAttributeValue("location", "embedded");
                    var data = new XElement(XisfNames.Ns + "Data", new XAttribute("encoding", "base64"));
                    if (compression is { } c)
                    {
                        data.SetAttributeValue("compression", c.Compression);
                        data.SetAttributeValue("subblocks", c.Subblocks);
                    }
                    data.Add(text);
                    e.Add(data);
                    continue;
                }
                e.SetAttributeValue("location", "inline:base64");
                e.Add(new XText(text));
            }
            if (compression is { } d)
            {
                e.SetAttributeValue("compression", d.Compression);
                e.SetAttributeValue("subblocks", d.Subblocks);
            }
        }
    }

    private static ReadOnlySpan<byte> XmlDeclaration => "<?xml version=\"1.0\" encoding=\"UTF-8\"?>"u8;

    private static byte[] Serialize(XDocument document)
    {
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = false,
            NewLineHandling = NewLineHandling.Entitize,
            // The writer of the system declares "utf-8"; section 9.5 requires the header to begin with this exact declaration.
            OmitXmlDeclaration = true,
        };
        using var stream = new MemoryStream();
        stream.Write(XmlDeclaration);
        try
        {
            using (var writer = XmlWriter.Create(stream, settings))
                document.Save(writer);
        }
        catch (ArgumentException e)
        {
            throw new InvalidOperationException(XisfException.Bounded($"A name, value or comment of the file holds a character that XML 1.0 cannot hold: {e.Message}"), e);
        }
        if (stream.Length > uint.MaxValue) throw new InvalidOperationException("The XML header is larger than 4 GB.");
        return stream.ToArray();
    }
}
