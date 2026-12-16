using System.Globalization;
using System.Xml.Linq;
using Eleris.XisfNet.Blocks;

namespace Eleris.XisfNet;

/// <summary>
/// Reads and writes the optional child elements of an <c>Image</c>: <c>ColorFilterArray</c>, <c>Resolution</c>, <c>DisplayFunction</c>,
/// <c>RGBWorkingSpace</c>, <c>ICCProfile</c> and <c>Thumbnail</c>. An element that has an attribute or a child this version does not know, or
/// whose data is in another file, is not interpreted: it stays in <see cref="XisfImage.UnknownElements"/> and is written back as it was.
/// </summary>
internal static class OptionalElements
{
    /// <summary>An element whose value is in a data block, read once the header is parsed.</summary>
    internal sealed class PendingBlock(StoredBlock block, Action<byte[]> complete)
    {
        public StoredBlock Block => block;

        /// <summary>Builds the value from the bytes of the block, decoded and decompressed.</summary>
        public void Complete(byte[] bytes) => complete(bytes);
    }

    private static readonly string[] CfaAttributes = ["pattern", "width", "height", "name"];
    private static readonly string[] ResolutionAttributes = ["horizontal", "vertical", "unit"];
    private static readonly string[] DisplayAttributes = ["m", "s", "h", "l", "r", "name"];
    private static readonly string[] WorkingSpaceAttributes = ["x", "y", "Y", "gamma", "name"];
    private static readonly string[] ThumbnailAttributes = ["geometry", "sampleFormat", "colorSpace", "pixelStorage", "bounds"];

    // ---- Reading ----

    /// <summary>Whether an element is one of the optional elements of an image, which only the first of its kind is read as.</summary>
    public static bool IsKind(XElement element) =>
        XisfNames.IsXisf(element.Name)
        && element.Name.LocalName is "ColorFilterArray" or "Resolution" or "DisplayFunction" or "RGBWorkingSpace" or "ICCProfile" or "Thumbnail";

    /// <summary>
    /// Reads a child of an image if it is one of the optional elements and has nothing this version does not know. Returns false when the
    /// child is something else, to be kept as an unknown element.
    /// </summary>
    public static bool TryRead(XElement child, XisfImage image, HashSet<string> seen, string context, ByteSource? source, XisfReadOptions options,
        ReadBudget budget, List<StoredBlock> attachments, List<PendingBlock> blocks)
    {
        if (!XisfNames.IsXisf(child.Name)) return false;
        string name = child.Name.LocalName;
        string[] attributes;
        bool hasBlock = false;
        switch (name)
        {
            case "ColorFilterArray": attributes = CfaAttributes; break;
            case "Resolution": attributes = ResolutionAttributes; break;
            case "DisplayFunction": attributes = DisplayAttributes; break;
            case "RGBWorkingSpace": attributes = WorkingSpaceAttributes; break;
            case "ICCProfile": attributes = []; hasBlock = true; break;
            case "Thumbnail": attributes = ThumbnailAttributes; hasBlock = true; break;
            default: return false;
        }
        // A second element of a kind is not an error of a reader: only the first is interpreted, the others are kept as they are. When the
        // first cannot be interpreted (something unknown in it, its data in another file, a codec not available), the next ones are not
        // either: a save, which writes the typed element first, would otherwise read back as another element, or as one now refused.
        if (!seen.Add(name)) return false;
        if (!IsUnderstood(child, attributes, hasBlock)) return false;
        string where = $"{context}, {name}";

        switch (name)
        {
            case "ColorFilterArray": image.ColorFilterArray = ReadColorFilterArray(child, where); break;
            case "Resolution": image.Resolution = ReadResolution(child, where); break;
            case "DisplayFunction": image.DisplayFunction = ReadDisplayFunction(child, where); break;
            case "RGBWorkingSpace": image.RgbWorkingSpace = ReadWorkingSpace(child, where); break;
            case "ICCProfile":
                if (!ReadIccProfile(child, image, where, source, options, budget, attachments, blocks)) return false;
                break;
            default:
                if (!ReadThumbnail(child, image, where, source, options, budget, attachments, blocks)) return false;
                break;
        }
        return true;
    }

    /// <summary>
    /// Whether an element has only the attributes this version knows, and no child that is not its data. A location in another file is not
    /// understood either: the element is not read with the header, and must reach the unknown ones intact.
    /// </summary>
    private static bool IsUnderstood(XElement element, string[] attributes, bool hasBlock)
    {
        foreach (var a in element.Attributes())
        {
            if (a.IsNamespaceDeclaration) continue;
            if (a.Name.NamespaceName != "") return false;
            string n = a.Name.LocalName;
            if (!attributes.Contains(n, StringComparer.Ordinal) && !(hasBlock && PropertyCodec.BlockAttributes.Contains(n, StringComparer.Ordinal))) return false;
        }
        if (hasBlock)
        {
            string? location = ((string?)element.Attribute("location"))?.TrimStart();
            if (location is not null && (location.StartsWith("url(", StringComparison.Ordinal) || location.StartsWith("path(", StringComparison.Ordinal))) return false;
            return element.Elements().All(e => XisfNames.Is(e, "Data"));
        }
        return !element.HasElements;
    }

    /// <summary>An attribute value for a message: a hostile header can hold values of megabytes.</summary>
    private static string Short(string text) => text.Length <= 64 ? text : text[..64] + "...";

    private static string Required(XElement element, string attribute, string context) =>
        (string?)element.Attribute(attribute) ?? throw new XisfException($"{context}: the {attribute} attribute is missing.");

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private static double Number(XElement element, string attribute, string context)
    {
        string text = Required(element, attribute, context);
        if (!TryNumber(text, out double value)) throw new XisfException($"{context}: {attribute} '{Short(text)}' is not a finite number.");
        return value;
    }

    private static int PositiveInt(XElement element, string attribute, string context)
    {
        string text = Required(element, attribute, context);
        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value < 1)
            throw new XisfException($"{context}: {attribute} '{Short(text)}' is not a positive integer.");
        return value;
    }

    /// <summary>A list of numbers separated by colons, such as <c>0.5:0.5:0.5:0.5</c>.</summary>
    private static double[] Numbers(XElement element, string attribute, int count, string context)
    {
        string text = Required(element, attribute, context);
        string[] parts = text.Split(':');
        var values = new double[count];
        if (parts.Length != count) throw new XisfException($"{context}: {attribute} '{Short(text)}' must hold {count} numbers separated by colons.");
        for (int i = 0; i < count; i++)
            if (!TryNumber(parts[i], out values[i]))
                throw new XisfException($"{context}: {attribute} '{Short(text)}' holds '{Short(parts[i])}', which is not a finite number.");
        return values;
    }

    private static XisfColorFilterArray ReadColorFilterArray(XElement e, string context)
    {
        string pattern = Required(e, "pattern", context);
        int width = PositiveInt(e, "width", context), height = PositiveInt(e, "height", context);
        string? problem = XisfColorFilterArray.Check(pattern, width, height);
        if (problem is not null) throw new XisfException($"{context}: {problem}");
        return new XisfColorFilterArray(pattern, width, height, (string?)e.Attribute("name"));
    }

    private static XisfResolution ReadResolution(XElement e, string context)
    {
        double horizontal = Number(e, "horizontal", context), vertical = Number(e, "vertical", context);
        if (horizontal <= 0) throw new XisfException($"{context}: the horizontal resolution {horizontal.ToString(CultureInfo.InvariantCulture)} must be greater than 0.");
        if (vertical <= 0) throw new XisfException($"{context}: the vertical resolution {vertical.ToString(CultureInfo.InvariantCulture)} must be greater than 0.");
        var unit = XisfResolutionUnit.Inch;
        string? unitText = (string?)e.Attribute("unit");
        if (unitText is not null)
        {
            unit = unitText.Trim().ToLowerInvariant() switch
            {
                "inch" => XisfResolutionUnit.Inch,
                "cm" => XisfResolutionUnit.Centimeter,
                _ => throw new XisfException($"{context}: the unit '{Short(unitText)}' is neither 'inch' nor 'cm'."),
            };
        }
        return new XisfResolution(horizontal, vertical, unit);
    }

    private static XisfChannelValues Channels(XElement e, string attribute, string context)
    {
        double[] v = Numbers(e, attribute, 4, context);
        return new XisfChannelValues(v[0], v[1], v[2], v[3]);
    }

    private static XisfDisplayFunction ReadDisplayFunction(XElement e, string context)
    {
        var m = Channels(e, "m", context);
        var s = Channels(e, "s", context);
        var h = Channels(e, "h", context);
        var l = Channels(e, "l", context);
        var r = Channels(e, "r", context);
        string? problem = XisfDisplayFunction.Check(m, s, h, l, r);
        if (problem is not null) throw new XisfException($"{context}: {problem}");
        return new XisfDisplayFunction(m, s, h, l, r, (string?)e.Attribute("name"));
    }

    private static XisfRgbValues Triple(XElement e, string attribute, string context)
    {
        double[] v = Numbers(e, attribute, 3, context);
        var values = new XisfRgbValues(v[0], v[1], v[2]);
        string? problem = XisfRgbWorkingSpace.Check(attribute, values);
        if (problem is not null) throw new XisfException($"{context}: {problem}");
        return values;
    }

    private static XisfRgbWorkingSpace ReadWorkingSpace(XElement e, string context)
    {
        var x = Triple(e, "x", context);
        var y = Triple(e, "y", context);
        var luminance = Triple(e, "Y", context);
        string gammaText = Required(e, "gamma", context);
        XisfGamma gamma;
        if (string.Equals(gammaText.Trim(), "sRGB", StringComparison.OrdinalIgnoreCase)) gamma = XisfGamma.Srgb;
        else if (TryNumber(gammaText, out double exponent) && exponent > 0) gamma = XisfGamma.FromExponent(exponent);
        else throw new XisfException($"{context}: the gamma '{Short(gammaText)}' is neither 'sRGB' nor a number greater than 0.");
        return new XisfRgbWorkingSpace(x, y, luminance, gamma, (string?)e.Attribute("name"));
    }

    /// <summary>The block of an element, or null when its data cannot be decoded by this version (a codec not available): it is then kept as it is.</summary>
    private static StoredBlock? ReadBlock(XElement e, string context, ByteSource? source, XisfReadOptions options, ReadBudget budget,
        List<StoredBlock> attachments)
    {
        var block = StoredBlock.Parse(e, context, source, options, budget)
            ?? throw new XisfException($"{context}: the element has no location attribute: where its data is is not said.");
        // Data in another file of a distributed unit is not read with the header: the element is kept as it is, its property null.
        if (!block.IsAvailable || block.IsExternal) return null;
        if (block.Info.Location == XisfBlockLocation.Attachment) attachments.Add(block);
        // The size announced, or that of the data once decompressed, must be allowed before anything is read.
        block.CheckSizeForMemory(block.DataSize);
        return block;
    }

    private static bool ReadIccProfile(XElement e, XisfImage image, string context, ByteSource? source, XisfReadOptions options, ReadBudget budget,
        List<StoredBlock> attachments, List<PendingBlock> blocks)
    {
        var block = ReadBlock(e, context, source, options, budget, attachments);
        if (block is null) return false;
        if (block.DataSize == 0) throw new XisfException($"{context}: the profile has no data.");
        blocks.Add(new PendingBlock(block, bytes => image.IccProfile = new XisfIccProfile(bytes)));
        return true;
    }

    private static bool ReadThumbnail(XElement e, XisfImage image, string context, ByteSource? source, XisfReadOptions options, ReadBudget budget,
        List<StoredBlock> attachments, List<PendingBlock> blocks)
    {
        string geometry = Required(e, "geometry", context);
        string[] parts = geometry.Split(':');
        if (parts.Length != 3) throw new XisfException($"{context}: the geometry '{Short(geometry)}' is not width:height:channel-count: a thumbnail has two dimensions.");
        var numbers = new int[3];
        long samples = 1;
        for (int i = 0; i < 3; i++)
        {
            if (!int.TryParse(parts[i].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]) || numbers[i] < 1)
                throw new XisfException($"{context}: the geometry '{Short(geometry)}' has a size that is not a positive integer: '{Short(parts[i])}'.");
            if (numbers[i] > options.MaxPixelCount / samples)
                throw new XisfLimitExceededException($"{context}: the geometry '{Short(geometry)}' has more samples than MaxPixelCount ({options.MaxPixelCount}).",
                    nameof(options.MaxPixelCount));
            samples *= numbers[i];
        }
        int width = numbers[0], height = numbers[1], channels = numbers[2];

        string formatText = Required(e, "sampleFormat", context);
        if (!SampleFormats.TryParse(formatText, out var format) || format is not (XisfSampleFormat.UInt8 or XisfSampleFormat.UInt16))
            throw new XisfException($"{context}: the sample format '{Short(formatText)}' is not UInt8 or UInt16, the formats of a thumbnail.");

        var space = XisfColorSpace.Gray;
        string? spaceText = (string?)e.Attribute("colorSpace");
        if (spaceText is not null)
        {
            if (!SampleFormats.TryParseColorSpace(spaceText, out space))
                throw new XisfException($"{context}: the color space '{Short(spaceText)}' is not Gray, RGB or CIELab.");
            if (channels < SampleFormats.NominalChannels(space))
                throw new XisfException($"{context}: the color space {Short(spaceText)} needs at least {SampleFormats.NominalChannels(space)} channels, but the geometry has {channels}.");
        }

        var storage = XisfPixelStorage.Planar;
        string? storageText = (string?)e.Attribute("pixelStorage");
        if (storageText is not null)
        {
            storage = storageText.Trim().ToLowerInvariant() switch
            {
                "planar" => XisfPixelStorage.Planar,
                "normal" => XisfPixelStorage.Normal,
                _ => throw new XisfException($"{context}: the pixel storage '{Short(storageText)}' is neither 'Planar' nor 'Normal'."),
            };
        }

        XisfBounds? bounds = null;
        string? boundsText = (string?)e.Attribute("bounds");
        if (boundsText is not null)
        {
            string[] b = boundsText.Split(':');
            if (b.Length != 2 || !TryNumber(b[0], out double low) || !TryNumber(b[1], out double high))
                throw new XisfException($"{context}: the bounds '{Short(boundsText)}' are not lower:upper.");
            if (low >= high) throw new XisfException($"{context}: the lower bound {b[0].Trim()} must be below the upper bound {b[1].Trim()}.");
            bounds = new XisfBounds(low, high);
        }

        var block = ReadBlock(e, context, source, options, budget, attachments);
        if (block is null) return false;
        int size = SampleFormats.Size(format);
        long expected = samples * size;
        if (expected > Array.MaxLength)
            throw new XisfLimitExceededException($"{context}: the thumbnail holds {expected} bytes, more than an array can hold.", nameof(options.MaxBlockSize));
        block.CheckSizeForMemory(expected);
        if (block.DataSize != expected)
            throw new XisfException($"{context}: the geometry '{Short(geometry)}' of {format} samples needs {expected} bytes, but the data block holds {block.DataSize}.");

        blocks.Add(new PendingBlock(block, bytes =>
        {
            if (bytes.Length != expected)
                throw new XisfException($"{context}: the geometry '{Short(geometry)}' of {format} samples needs {expected} bytes, but the data block holds {bytes.Length}.");
            if (Endian.MustSwap(block.Info.ByteOrder)) Endian.SwapInPlace(bytes, size);
            image.Thumbnail = XisfThumbnail.FromBytes(bytes, width, height, channels, format, space, storage, bounds);
        }));
        return true;
    }

    // ---- Writing ----

    /// <summary>Adds the optional elements of an image to its element; the data of the profile and of the thumbnail go to <paramref name="addBlock"/>.</summary>
    public static void Write(XElement imageElement, XisfImage image, Action<XElement, byte[], int> addBlock)
    {
        if (image.ColorFilterArray is { } cfa)
        {
            var e = new XElement(XisfNames.Ns + "ColorFilterArray",
                new XAttribute("pattern", cfa.Pattern), new XAttribute("width", Int(cfa.Width)), new XAttribute("height", Int(cfa.Height)));
            if (cfa.Name is not null) e.SetAttributeValue("name", cfa.Name);
            imageElement.Add(e);
        }
        if (image.Resolution is { } resolution)
        {
            imageElement.Add(new XElement(XisfNames.Ns + "Resolution",
                new XAttribute("horizontal", Number(resolution.Horizontal)), new XAttribute("vertical", Number(resolution.Vertical)),
                new XAttribute("unit", resolution.Unit == XisfResolutionUnit.Inch ? "inch" : "cm")));
        }
        if (image.DisplayFunction is { } display)
        {
            var e = new XElement(XisfNames.Ns + "DisplayFunction",
                new XAttribute("m", Channels(display.Midtones)), new XAttribute("s", Channels(display.Shadows)),
                new XAttribute("h", Channels(display.Highlights)), new XAttribute("l", Channels(display.LowRange)),
                new XAttribute("r", Channels(display.HighRange)));
            if (display.Name is not null) e.SetAttributeValue("name", display.Name);
            imageElement.Add(e);
        }
        if (image.RgbWorkingSpace is { } space)
        {
            // Section 8.5.4.1: the luminance coefficients are not free parameters; an encoder derives them from the primaries and D50.
            var luminance = XisfRgbWorkingSpace.DeriveLuminance(space.X, space.Y)
                ?? throw new InvalidOperationException("The chromaticity coordinates of the RGB working space do not define a valid RGB working space (section 8.5.4.1).");
            var e = new XElement(XisfNames.Ns + "RGBWorkingSpace",
                new XAttribute("x", Triple(space.X)), new XAttribute("y", Triple(space.Y)), new XAttribute("Y", Triple(luminance)),
                new XAttribute("gamma", space.Gamma.ToString()));
            if (space.Name is not null) e.SetAttributeValue("name", space.Name);
            imageElement.Add(e);
        }
        if (image.IccProfile is { } profile)
        {
            var e = new XElement(XisfNames.Ns + "ICCProfile");
            imageElement.Add(e);
            addBlock(e, EmbeddedProfile(profile.Bytes), 1);
        }
        if (image.Thumbnail is { } thumbnail)
        {
            var e = new XElement(XisfNames.Ns + "Thumbnail",
                new XAttribute("geometry", $"{Int(thumbnail.Width)}:{Int(thumbnail.Height)}:{Int(thumbnail.ChannelCount)}"),
                new XAttribute("sampleFormat", thumbnail.SampleFormat.ToString()),
                new XAttribute("colorSpace", SampleFormats.ColorSpaceName(thumbnail.ColorSpace)));
            if (thumbnail.PixelStorage == XisfPixelStorage.Normal) e.SetAttributeValue("pixelStorage", "Normal");
            // Section 11.12: a thumbnail has no bounds attribute; its range is the whole range of its sample format.
            imageElement.Add(e);
            int size = SampleFormats.Size(thumbnail.SampleFormat);
            byte[] data = thumbnail.SampleBytes;
            if (!BitConverter.IsLittleEndian)
            {
                data = (byte[])data.Clone();
                Endian.SwapInPlace(data, size);
            }
            addBlock(e, data, size);
        }
    }

    /// <summary>
    /// The bytes of a profile with its embedded profile flag set: section 11.7 requires it, and allows no other change. The flags are the
    /// big-endian 32-bit field at byte 44 of the 128-byte header of an ICC profile; the embedded profile flag is its lowest bit. A profile
    /// too short to have that header is written as it is.
    /// </summary>
    internal static byte[] EmbeddedProfile(byte[] profile)
    {
        const int flags = 44, header = 128;
        if (profile.Length < header || (profile[flags + 3] & 1) != 0) return profile;
        byte[] copy = (byte[])profile.Clone();
        copy[flags + 3] |= 1;
        return copy;
    }

    private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static string Channels(XisfChannelValues v) =>
        string.Join(':', new[] { v.Red, v.Green, v.Blue, v.Luminance }.Select(Number));

    private static string Triple(XisfRgbValues v) => string.Join(':', new[] { v.Red, v.Green, v.Blue }.Select(Number));
}
