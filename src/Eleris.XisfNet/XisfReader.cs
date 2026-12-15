using System.Buffers.Binary;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Eleris.XisfNet.Blocks;
using Eleris.XisfNet.Signatures;

namespace Eleris.XisfNet;

/// <summary>Reads the structure of a monolithic file: the preamble, the XML header, and the elements it describes.</summary>
internal static class XisfReader
{
    private static readonly HashSet<string> ImageAttributes =
    [
        "geometry", "sampleFormat", "bounds", "colorSpace", "pixelStorage", "imageType", "offset", "orientation", "id", "uuid",
        "location", "byteOrder", "checksum", "compression", "subblocks",
    ];

    /// <summary>The header, parsed, with the properties whose values wait for their blocks.</summary>
    private sealed class Parsed(XisfFile file, List<PropertyCodec.Pending> pending, List<OptionalElements.PendingBlock> blocks)
    {
        public XisfFile File => file;
        public List<PropertyCodec.Pending> Pending => pending;

        /// <summary>The optional elements of images whose data waits for their blocks.</summary>
        public List<OptionalElements.PendingBlock> Blocks => blocks;
    }

    /// <summary>
    /// Reads the header of a monolithic file or of the header file (<c>.xish</c>) of a distributed unit, and the values of its properties.
    /// The file returned owns the external resources of the unit (<see cref="XisfFile.Resources"/>), opened when a block needs them.
    /// </summary>
    /// <param name="source">The bytes of the file.</param>
    /// <param name="headerDirectory">The full path of the directory of the header, against which <c>path(...)</c> locations are
    /// resolved; null when the header comes from a stream.</param>
    /// <param name="options">The limits and checks of the reading.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public static XisfFile Read(ByteSource source, string? headerDirectory, XisfReadOptions options, CancellationToken cancellationToken)
    {
        var resources = new BlockResources(headerDirectory, options);
        try
        {
            Span<byte> start = stackalloc byte[XisfNames.PreambleSize];
            int startLength = (int)Math.Min(source.Length, XisfNames.PreambleSize);
            source.ReadExactly(0, start[..startLength]);
            var (offset, length, headerFile) = Locate(source, start[..startLength], options);
            var header = new byte[length];
            source.ReadExactly(offset, header);
            var parsed = Parse(header, offset, headerFile, source, resources, options);
            foreach (var p in parsed.Pending)
            {
                cancellationToken.ThrowIfCancellationRequested();
                byte[]? bytes = null;
                if (p.Block is not null)
                {
                    p.Block.Resolve(cancellationToken);
                    p.Block.ChargeForLoad();
                    bytes = p.Block.ReadAll(cancellationToken);
                    // The value is in memory: a file that holds only it is not kept open (MaxExternalResources).
                    resources.ReleaseWholeFiles();
                }
                p.Complete(bytes);
            }
            foreach (var p in parsed.Blocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                p.Block.ChargeForLoad();
                p.Complete(p.Block.ReadAll(cancellationToken));
            }
            parsed.File.Resources = resources;
            return parsed.File;
        }
        catch
        {
            resources.Dispose();
            throw;
        }
    }

    public static async Task<XisfFile> ReadAsync(ByteSource source, string? headerDirectory, XisfReadOptions options, CancellationToken cancellationToken)
    {
        var resources = new BlockResources(headerDirectory, options);
        try
        {
            var start = new byte[(int)Math.Min(source.Length, XisfNames.PreambleSize)];
            await source.ReadExactlyAsync(0, start, cancellationToken).ConfigureAwait(false);
            var (offset, length, headerFile) = Locate(source, start, options);
            var header = new byte[length];
            await source.ReadExactlyAsync(offset, header, cancellationToken).ConfigureAwait(false);
            var parsed = Parse(header, offset, headerFile, source, resources, options);
            foreach (var p in parsed.Pending)
            {
                cancellationToken.ThrowIfCancellationRequested();
                byte[]? bytes = null;
                if (p.Block is not null)
                {
                    await p.Block.ResolveAsync(cancellationToken).ConfigureAwait(false);
                    p.Block.ChargeForLoad();
                    bytes = await p.Block.ReadAllAsync(cancellationToken).ConfigureAwait(false);
                    resources.ReleaseWholeFiles();
                }
                p.Complete(bytes);
            }
            foreach (var p in parsed.Blocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                p.Block.ChargeForLoad();
                p.Complete(await p.Block.ReadAllAsync(cancellationToken).ConfigureAwait(false));
            }
            parsed.File.Resources = resources;
            return parsed.File;
        }
        catch
        {
            resources.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Finds the XML header from the first bytes of the data (at most 16). A monolithic file (section 9.2) starts with the signature
    /// <c>XISF0100</c>, the length of its header and a reserved field. An XISF header file (<c>.xish</c>, section 9.3) holds only the XML
    /// header, from its first byte. Header files written by earlier development versions of this library had the preamble of a monolithic file:
    /// they start with the signature, and are read as before.
    /// </summary>
    private static (long Offset, int Length, bool HeaderFile) Locate(ByteSource source, ReadOnlySpan<byte> start, XisfReadOptions options)
    {
        // The smallest header is longer than the preamble of a monolithic file.
        if (source.Length < XisfNames.PreambleSize)
            throw new XisfException($"The data holds {source.Length} bytes: too short to be an XISF file, which starts with 16 bytes of signature and header length, or with an XML header.");
        if (start[..8].SequenceEqual(XisfNames.Signature))
        {
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(start[8..]);
            if (length == 0) throw new XisfException("The header length is 0: the file has no XML header.");
            if (length > options.MaxHeaderSize)
                throw new XisfLimitExceededException($"The XML header holds {length} bytes, more than MaxHeaderSize ({options.MaxHeaderSize}).", nameof(options.MaxHeaderSize));
            if (length > source.Length - XisfNames.PreambleSize)
                throw new XisfException($"The header length is {length} bytes, but the file ends after {source.Length - XisfNames.PreambleSize}: it is truncated.");
            return (XisfNames.PreambleSize, (int)length, false);
        }
        if (!LooksLikeXml(start))
            throw new XisfException(
                "The data does not start with the signature XISF0100 nor with an XML declaration: it is neither a monolithic XISF 1.0 file nor an XISF header file.");
        if (source.Length > options.MaxHeaderSize)
            throw new XisfLimitExceededException($"The XISF header file holds {source.Length} bytes, more than MaxHeaderSize ({options.MaxHeaderSize}).",
                nameof(options.MaxHeaderSize));
        return (0, (int)source.Length, true);
    }

    /// <summary>Whether data starts as an XML document: a byte order mark or white space, then <c>&lt;</c>.</summary>
    private static bool LooksLikeXml(ReadOnlySpan<byte> start)
    {
        if (start.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) start = start[3..];
        foreach (byte b in start)
        {
            if (b == (byte)'<') return true;
            if (b is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')) return false;
        }
        return false;
    }

    /// <summary>The header parsed: the document of the root element, and the top-level elements after it (a detached signature).</summary>
    private sealed record Xml(XDocument Document, List<XElement> After, int End);

    /// <summary>
    /// Parses the header. XISF puts a detached signature after the root element (section 9.5), so a signed header has two top-level
    /// elements: it is read as a fragment, and anything but whitespace, comments and processing instructions around the elements refused.
    /// </summary>
    private static Xml ParseXml(byte[] header, int maxDepth)
    {
        // Some writers pad the header with zeros; they are not XML.
        int end = header.Length;
        while (end > 0 && header[end - 1] == 0) end--;
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = header.Length,
            ConformanceLevel = ConformanceLevel.Fragment,
            CloseInput = true,
        };
        try
        {
            // A first pass refuses deep nesting before a tree is built: building and copying a deep tree costs time and stack.
            using (var probe = XmlReader.Create(new MemoryStream(header, 0, end, writable: false), settings))
                while (probe.Read())
                    if (probe.Depth > maxDepth)
                        throw new XisfLimitExceededException($"The elements of the XML header are nested deeper than MaxXmlDepth ({maxDepth}) levels.",
                            nameof(XisfReadOptions.MaxXmlDepth));
            using var reader = XmlReader.Create(new MemoryStream(header, 0, end, writable: false), settings);
            var document = new XDocument();
            var after = new List<XElement>();
            reader.Read();
            while (!reader.EOF)
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.XmlDeclaration:
                        document.Declaration = new XDeclaration(reader.GetAttribute("version"), reader.GetAttribute("encoding"), reader.GetAttribute("standalone"));
                        reader.Read();
                        break;
                    case XmlNodeType.Whitespace:
                        reader.Read();
                        break;
                    case XmlNodeType.Comment:
                    case XmlNodeType.ProcessingInstruction:
                        var node = XNode.ReadFrom(reader);
                        if (after.Count == 0) document.Add(node);
                        break;
                    case XmlNodeType.Element:
                        var element = (XElement)XNode.ReadFrom(reader);
                        if (document.Root is null) document.Add(element);
                        else if (Signatures.SignatureAlgorithms.IsSignature(element)) after.Add(element);
                        else throw new XisfException($"The XML header has a second top-level element, '{element.Name}', after its root element.");
                        break;
                    default:
                        throw new XisfException($"The XML header holds {reader.NodeType} outside its root element.");
                }
            }
            if (document.Root is null) throw new XisfException("The XML header has no root element.");
            return new Xml(document, after, end);
        }
        catch (XmlException e)
        {
            throw new XisfException($"The XML header is not valid XML: {e.Message}", e);
        }
    }

    private static Parsed Parse(byte[] header, long offset, bool headerFile, ByteSource source, BlockResources resources, XisfReadOptions options)
    {
        var xml = ParseXml(header, options.MaxXmlDepth);
        var document = xml.Document;
        var root = document.Root!;
        if (root.Name.LocalName != "xisf" || !XisfNames.IsXisf(root.Name))
            throw new XisfException($"The root element of the XML header is '{root.Name}', not 'xisf'.");
        string? version = (string?)root.Attribute("version");
        if (version is null) throw new XisfException("The xisf element has no version attribute.");
        if (version.Trim() != XisfNames.Version) throw new XisfException($"The XISF version '{version}' is not supported: this library reads version 1.0.");

        var budget = new ReadBudget(options.MaxTotalDecodedBytes);
        var file = new XisfFile();
        file.SetHeader(header.Length,
            document.Nodes().OfType<XComment>().Select(c => c.Value).ToList(),
            root.Attributes().Where(a => a.IsNamespaceDeclaration)
                .ToDictionary(a => a.Name.NamespaceName == "" ? "" : a.Name.LocalName, a => a.Value, StringComparer.Ordinal),
            document);

        // The signature, before anything of the header is interpreted: a file that must be signed is refused before its blocks are read.
        var signatures = xml.After.Concat(root.Elements().Where(SignatureAlgorithms.IsSignature)).ToList();
        if (signatures.Count > 0) file.SetSignature(header.AsMemory(0, xml.End), options, signatures);
        if (options.RequireValidSignature)
        {
            var result = file.VerifySignature(options.SignatureVerification);
            if (!result.IsValid) throw new XisfSignatureException(result);
        }

        // The References are resolved on a copy: the document of the file stays as read, and the elements below come from the copy.
        bool referenced = ReferenceResolver.HasReferences(root);
        var content = referenced ? ReferenceResolver.Resolve(root, options.MaxReferenceExpansion, options.MaxXmlDepth) : root;

        // A decimal-looking index id is read as hexadecimal too only in units this library wrote: its earlier development versions wrote
        // ids in hexadecimal without 0x. For any other writer, section 10.3 makes such an id decimal, and no other reading is tried.
        resources.LegacyIndexIds = content.Elements().Where(e => XisfNames.Is(e, "Metadata")).SelectMany(e => e.Elements())
            .Any(e => XisfNames.Is(e, "Property") && (string?)e.Attribute("id") == "XISF:CreatorModule"
                && ((string?)e.Attribute("value") ?? e.Value).StartsWith("Eleris.XisfNet", StringComparison.Ordinal));

        var pending = new List<PropertyCodec.Pending>();
        var blocks = new List<OptionalElements.PendingBlock>();
        var attachments = new List<StoredBlock>();
        int imageIndex = 0;
        foreach (var element in content.Elements())
        {
            if (XisfNames.Is(element, "Image"))
            {
                file.Images.Add(ParseImage(element, imageIndex++, source, resources, options, budget, attachments, pending, blocks));
            }
            else if (XisfNames.Is(element, "Property"))
            {
                pending.Add(PropertyCodec.Parse(element, "Standalone properties", source, resources, options, budget, attachments, file.Properties.AddRaw));
            }
            else if (XisfNames.Is(element, "Metadata"))
            {
                foreach (var child in element.Elements().Where(e => XisfNames.Is(e, "Property")))
                    pending.Add(PropertyCodec.Parse(child, "Metadata", source, resources, options, budget, attachments, file.Metadata.AddRaw));
            }
            else if (SignatureAlgorithms.IsSignature(element))
            {
                // An enveloped signature: it signs this header only, and is not written back.
            }
            else
            {
                file.UnknownElements.Add(element);
                CollectUnknownBlocks(element, source, options, budget, attachments, file.UnknownBlocks);
            }
        }
        // Section 10.1: attached blocks do not occur in a distributed unit; an XISF header file has nothing after its header to attach.
        if (headerFile && attachments.Count > 0)
            throw new XisfException($"{attachments[0].Context}: an XISF header file cannot have attached blocks (location 'attachment:...'); they belong to monolithic files.");
        CheckAttachments(attachments, offset + header.Length, allowShared: referenced);
        return new Parsed(file, pending, blocks);
    }

    private static XisfImage ParseImage(XElement element, int index, ByteSource source, BlockResources resources, XisfReadOptions options, ReadBudget budget,
        List<StoredBlock> attachments, List<PropertyCodec.Pending> pending, List<OptionalElements.PendingBlock> blocks)
    {
        string? id = (string?)element.Attribute("id");
        string context = id is null ? $"Image {index}" : $"Image {index} ('{id}')";

        string geometry = (string?)element.Attribute("geometry") ?? throw new XisfException($"{context}: the geometry attribute is missing.");
        string[] parts = geometry.Split(':');
        if (parts.Length < 2) throw new XisfException($"{context}: the geometry '{geometry}' is not dimension:...:channel-count.");
        var numbers = new int[parts.Length];
        long samples = 1;
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]) || numbers[i] < 1)
                throw new XisfException($"{context}: the geometry '{geometry}' has a size that is not a positive integer: '{parts[i]}'.");
            samples *= numbers[i];
            if (samples > options.MaxPixelCount)
                throw new XisfLimitExceededException($"{context}: the geometry '{geometry}' has more samples than MaxPixelCount ({options.MaxPixelCount}).",
                    nameof(options.MaxPixelCount));
        }
        int channels = numbers[^1];
        int[] dimensions = numbers[..^1];

        string formatText = (string?)element.Attribute("sampleFormat") ?? throw new XisfException($"{context}: the sampleFormat attribute is missing.");
        if (!SampleFormats.TryParse(formatText, out var format))
            throw new XisfException($"{context}: the sample format '{formatText}' is not a format of XISF 1.0.");

        var storage = XisfPixelStorage.Planar;
        string? storageText = (string?)element.Attribute("pixelStorage");
        if (storageText is not null)
        {
            storage = storageText.Trim().ToLowerInvariant() switch
            {
                "planar" => XisfPixelStorage.Planar,
                "normal" => XisfPixelStorage.Normal,
                _ => throw new XisfException($"{context}: the pixel storage '{storageText}' is neither 'Planar' nor 'Normal'."),
            };
        }

        var block = StoredBlock.Parse(element, context, source, options, budget, resources)
            ?? throw new XisfException($"{context}: the image has no location attribute: where its pixels are is not said.");
        if (block.Info.Location == XisfBlockLocation.Attachment) attachments.Add(block);
        long bytes = samples * SampleFormats.Size(format);
        // The size of an uncompressed block in another file is known when the block is resolved: it is checked then.
        block.ExpectedDataSize = bytes;
        if (block.DataSize >= 0 && block.DataSize != bytes)
            throw new XisfException($"{context}: the geometry '{geometry}' of {format} samples needs {bytes} bytes, but the data block holds {block.DataSize}.");

        var image = XisfImage.FromFile(dimensions, channels, format, storage, block);
        image.Id = id;

        string? space = (string?)element.Attribute("colorSpace");
        if (space is not null)
        {
            if (!SampleFormats.TryParseColorSpace(space, out var colorSpace))
                throw new XisfException($"{context}: the color space '{space}' is not Gray, RGB or CIELab.");
            if (channels < SampleFormats.NominalChannels(colorSpace))
                throw new XisfException($"{context}: the color space {space} needs at least {SampleFormats.NominalChannels(colorSpace)} channels, but the geometry has {channels}.");
            image.SetColorSpaceUnchecked(colorSpace);
        }

        string? bounds = (string?)element.Attribute("bounds");
        if (bounds is not null)
        {
            string[] b = bounds.Split(':');
            if (b.Length != 2 || !TryParseDouble(b[0], out double low) || !TryParseDouble(b[1], out double high))
                throw new XisfException($"{context}: the bounds '{bounds}' are not lower:upper.");
            image.Bounds = new XisfBounds(low, high);
        }

        string? offset = (string?)element.Attribute("offset");
        if (offset is not null)
        {
            if (!TryParseDouble(offset, out double value)) throw new XisfException($"{context}: the offset '{offset}' is not a number.");
            image.Offset = value;
        }

        string? orientation = (string?)element.Attribute("orientation");
        if (orientation is not null)
        {
            if (!SampleFormats.TryParseOrientation(orientation, out var o))
                throw new XisfException($"{context}: the orientation '{orientation}' is not one of 0, flip, 90, 90;flip, -90, -90;flip, 180, 180;flip.");
            image.Orientation = o;
        }

        image.ImageType = (string?)element.Attribute("imageType");
        image.Uuid = (string?)element.Attribute("uuid");
        foreach (var attribute in element.Attributes())
            if (!attribute.IsNamespaceDeclaration && !(attribute.Name.NamespaceName == "" && ImageAttributes.Contains(attribute.Name.LocalName)))
                image.UnknownAttributes.Add(new XAttribute(attribute));

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var child in element.Elements())
        {
            if (XisfNames.Is(child, "FITSKeyword"))
            {
                image.FitsKeywords.Add(new XisfFitsKeyword(
                    (string?)child.Attribute("name") ?? throw new XisfException($"{context}: a FITSKeyword element has no name attribute."),
                    (string?)child.Attribute("value") ?? "",
                    (string?)child.Attribute("comment") ?? ""));
            }
            else if (XisfNames.Is(child, "Property"))
            {
                pending.Add(PropertyCodec.Parse(child, context, source, resources, options, budget, attachments, image.Properties.AddRaw));
            }
            else if (XisfNames.Is(child, "Data") && block.Info.Location == XisfBlockLocation.Embedded)
            {
                // The pixels of an embedded block: already read.
            }
            else if (OptionalElements.TryRead(child, image, seen, context, source, options, budget, attachments, blocks))
            {
                // An optional element of the image, now typed.
            }
            else
            {
                image.UnknownElements.Add(child);
                CollectUnknownBlocks(child, source, options, budget, attachments, image.UnknownBlocks);
            }
        }
        return image;
    }

    private static bool TryParseDouble(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// Records the attached blocks of an element that the library does not interpret, and of its descendants, so that they can be written
    /// back. A location that cannot be read is ignored: the element is kept, and is not written back with its block.
    /// </summary>
    private static void CollectUnknownBlocks(XElement element, ByteSource source, XisfReadOptions options, ReadBudget budget, List<StoredBlock> attachments,
        Dictionary<XElement, StoredBlock> blocks)
    {
        foreach (var e in element.DescendantsAndSelf())
        {
            if (e.Attribute("location") is null) continue;
            try
            {
                var block = StoredBlock.Parse(e, $"Element {e.Name.LocalName}", source, options, budget);
                if (block?.Info.Location != XisfBlockLocation.Attachment) continue;
                attachments.Add(block);
                blocks[e] = block;
            }
            catch (XisfException)
            {
                // Not ours to judge: the element stays as it is.
            }
        }
    }

    /// <summary>
    /// Refuses attached blocks that start inside the header or overlap each other. With <paramref name="allowShared"/> (the header has
    /// References), two blocks at the same position and of the same size are one block shared by the copies of an element.
    /// </summary>
    private static void CheckAttachments(List<StoredBlock> attachments, long headerEnd, bool allowShared)
    {
        var sorted = attachments.Where(b => b.Info.Size > 0).OrderBy(b => b.Info.Position).ToList();
        foreach (var b in attachments)
            if (b.Info.Position < headerEnd && b.Info.Size > 0)
                throw new XisfException($"{b.Context}: the attached block at {b.Info.Position} starts inside the header, which ends at {headerEnd}.");
        for (int i = 1; i < sorted.Count; i++)
        {
            var previous = sorted[i - 1].Info;
            if (allowShared && sorted[i].Info.Position == previous.Position && sorted[i].Info.Size == previous.Size
                && sorted[i].Info.Compression == previous.Compression && sorted[i].Info.Checksum == previous.Checksum) continue;
            if (sorted[i].Info.Position < previous.Position + previous.Size)
                throw new XisfException($"{sorted[i].Context}: the attached block at {sorted[i].Info.Position} overlaps the block of {sorted[i - 1].Context} ({previous.Position} to {previous.Position + previous.Size}).");
        }
    }
}
