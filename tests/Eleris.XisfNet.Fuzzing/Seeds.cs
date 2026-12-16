using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Eleris.XisfNet.Fuzzing;

/// <summary>
/// The seed corpus: small valid units that cover the format, written by the library itself, written by hand where the writer does not
/// produce a construct (embedded blocks, sub-blocks, references, big-endian data), and read from the <c>Corpus</c> folder (files written
/// by the reference Python implementation, minimised findings).
/// </summary>
public static class Seeds
{
    public const string Ns = "http://www.pixinsight.com/xisf";

    /// <summary>All the seeds: generated ones, then the files of <paramref name="corpusDirectory"/> when it exists.</summary>
    public static List<(string Name, FuzzInput Input)> All(string? corpusDirectory)
    {
        var seeds = new List<(string, FuzzInput)>();
        seeds.AddRange(Written());
        seeds.AddRange(Handmade());
        seeds.AddRange(Distributed());
        if (corpusDirectory is not null && Directory.Exists(corpusDirectory)) seeds.AddRange(FromDirectory(corpusDirectory));
        return seeds;
    }

    /// <summary>The files of a folder, and those of its subfolders; a subfolder that holds a <c>.xish</c> file is one distributed unit.</summary>
    public static IEnumerable<(string Name, FuzzInput Input)> FromDirectory(string directory)
    {
        foreach (string file in Directory.GetFiles(directory).Order(StringComparer.Ordinal))
            if (file.EndsWith(".xisf", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".xish", StringComparison.OrdinalIgnoreCase))
                yield return (Path.GetFileName(file), FuzzInput.Load(file));
        foreach (string sub in Directory.GetDirectories(directory).Order(StringComparer.Ordinal))
        {
            // A folder with a header file is a distributed unit; any other folder is a folder of inputs.
            if (Directory.GetFiles(sub).Any(f => f.EndsWith(".xish", StringComparison.OrdinalIgnoreCase)))
                yield return (Path.GetFileName(sub), FuzzInput.Load(sub));
            else
                foreach (var nested in FromDirectory(sub)) yield return (Path.GetFileName(sub) + "/" + nested.Name, nested.Input);
        }
    }

    // ---- Written by the library ----

    /// <summary>An array of <paramref name="count"/> values computed from their index.</summary>
    public static T[] Samples<T>(int count, Func<int, T> make) => Enumerable.Range(0, count).Select(make).ToArray();

    private static XisfImage Image(XisfSampleFormat format, int width, int height, int channels, XisfPixelStorage layout = XisfPixelStorage.Planar)
    {
        int n = width * height * channels;
        return format switch
        {
            XisfSampleFormat.UInt8 => XisfImage.Create<byte>(Samples(n, i => (byte)(i * 7 % 251)), [width, height], channels, layout),
            XisfSampleFormat.UInt16 => XisfImage.Create<ushort>(Samples(n, i => (ushort)(i * 977 % 65521)), [width, height], channels, layout),
            XisfSampleFormat.UInt32 => XisfImage.Create<uint>(Samples(n, i => (uint)i * 2654435761u), [width, height], channels, layout),
            XisfSampleFormat.UInt64 => XisfImage.Create<ulong>(Samples(n, i => (ulong)i * 0x9E3779B97F4A7C15ul), [width, height], channels, layout),
            XisfSampleFormat.Float32 => XisfImage.Create<float>(Samples(n, i => i == 1 ? float.NaN : MathF.Sin(i * 0.1f)), [width, height], channels, layout),
            XisfSampleFormat.Float64 => XisfImage.Create<double>(Samples(n, i => i == 2 ? double.NegativeInfinity : Math.Cos(i * 0.01)), [width, height], channels, layout),
            XisfSampleFormat.Complex32 => XisfImage.Create<XisfComplex32>(Samples(n, i => new XisfComplex32(i, -i)), [width, height], channels, layout),
            _ => XisfImage.Create<Complex>(Samples(n, i => new Complex(i * 0.5, 1)), [width, height], channels, layout),
        };
    }

    /// <summary>The bytes of a file saved by the library.</summary>
    public static byte[] Save(XisfFile file, XisfWriteOptions? options = null)
    {
        using var stream = new MemoryStream();
        file.Save(stream, options);
        return stream.ToArray();
    }

    private static FuzzInput One(string name, XisfFile file, XisfWriteOptions? options = null) => new(name + ".xisf", Save(file, options));

    private static XisfFile FileOf(params XisfImage[] images)
    {
        var file = new XisfFile();
        foreach (var image in images) file.Images.Add(image);
        return file;
    }

    /// <summary>A property of every type, with a comment or a format on some.</summary>
    private static IEnumerable<XisfProperty> AllProperties(string prefix, bool large)
    {
        yield return new XisfProperty(prefix + "Bool", true, "a boolean");
        yield return new XisfProperty(prefix + "I8", (sbyte)-5);
        yield return new XisfProperty(prefix + "UI8", (byte)250);
        yield return new XisfProperty(prefix + "I16", (short)-30000);
        yield return new XisfProperty(prefix + "UI16", (ushort)60000);
        yield return new XisfProperty(prefix + "I32", int.MinValue);
        yield return new XisfProperty(prefix + "UI32", uint.MaxValue);
        yield return new XisfProperty(prefix + "I64", long.MinValue);
        yield return new XisfProperty(prefix + "UI64", ulong.MaxValue);
        yield return new XisfProperty(prefix + "F32", 1.5f, format: "precision:3");
        yield return new XisfProperty(prefix + "F64", double.Epsilon);
        yield return new XisfProperty(prefix + "C32", new XisfComplex32(1, -2));
        yield return new XisfProperty(prefix + "C64", new Complex(3, 4));
        yield return new XisfProperty(prefix + "Text", "M42 <Orion> & \"co\" 星");
        yield return new XisfProperty(prefix + "Time", new DateTimeOffset(2025, 8, 22, 11, 8, 7, 123, TimeSpan.FromHours(2)));
        int n = large ? 900 : 3;
        yield return new XisfProperty(prefix + "I8V", Samples(n, i => (sbyte)i));
        yield return new XisfProperty(prefix + "UI8V", Samples(n, i => (byte)i));
        yield return new XisfProperty(prefix + "I16V", Samples(n, i => (short)-i));
        yield return new XisfProperty(prefix + "UI16V", Samples(n, i => (ushort)i));
        yield return new XisfProperty(prefix + "I32V", Samples(n, i => -i));
        yield return new XisfProperty(prefix + "UI32V", Samples(n, i => (uint)i));
        yield return new XisfProperty(prefix + "I64V", Samples(n, i => (long)i << 40));
        yield return new XisfProperty(prefix + "UI64V", Samples(n, i => (ulong)i));
        yield return new XisfProperty(prefix + "F32V", Samples(n, i => i * 0.25f));
        yield return new XisfProperty(prefix + "F64V", Samples(n, i => i * 0.125));
        yield return new XisfProperty(prefix + "C32V", Samples(n, i => new XisfComplex32(i, i)));
        yield return new XisfProperty(prefix + "C64V", Samples(n, i => new Complex(i, -i)));
        yield return new XisfProperty(prefix + "I8M", new sbyte[2, 3] { { 1, 2, 3 }, { -1, -2, -3 } });
        yield return new XisfProperty(prefix + "UI8M", new byte[1, 2] { { 1, 2 } });
        yield return new XisfProperty(prefix + "I16M", new short[2, 1] { { 1 }, { 2 } });
        yield return new XisfProperty(prefix + "UI16M", new ushort[1, 1] { { 7 } });
        yield return new XisfProperty(prefix + "I32M", new int[2, 2] { { 1, 2 }, { 3, 4 } });
        yield return new XisfProperty(prefix + "UI32M", new uint[1, 3] { { 1, 2, 3 } });
        yield return new XisfProperty(prefix + "I64M", new long[1, 1] { { -9 } });
        yield return new XisfProperty(prefix + "UI64M", new ulong[1, 1] { { 9 } });
        yield return new XisfProperty(prefix + "F32M", new float[2, 2] { { 1, 0 }, { 0, 1 } });
        yield return new XisfProperty(prefix + "F64M", large ? new double[30, 30] : new double[2, 2] { { 1, 2 }, { 3, 4 } });
        yield return new XisfProperty(prefix + "C32M", new XisfComplex32[1, 1] { { new(1, 1) } });
        yield return new XisfProperty(prefix + "C64M", new Complex[1, 2] { { 1, Complex.ImaginaryOne } });
        // The 128-bit types and tables (optional in XISF 1.0).
        yield return new XisfProperty(prefix + "I128", Int128.MinValue);
        yield return new XisfProperty(prefix + "UI128", UInt128.MaxValue);
        yield return new XisfProperty(prefix + "F128", XisfFloat128.NaN);
        yield return new XisfProperty(prefix + "C128", new XisfComplex128(XisfFloat128.PositiveInfinity, XisfFloat128.Zero));
        yield return new XisfProperty(prefix + "I128V", Samples(n, i => (Int128)i << 70));
        yield return new XisfProperty(prefix + "UI128M", new UInt128[1, 2] { { 1, UInt128.MaxValue } });
        var table = new XisfTable(new XisfTableStructure(
            new XisfTableField("Name", XisfPropertyType.String, "the name"),
            new XisfTableField("Value", XisfPropertyType.Float64),
            new XisfTableField("Count", XisfPropertyType.Int32)))
        { Caption = "a table" };
        for (int i = 0; i < (large ? 50 : 2); i++) table.AddRow($"row {i}", i * 0.5, i);
        yield return new XisfProperty(prefix + "Table", table);
    }

    private static IEnumerable<(string, FuzzInput)> Written()
    {
        // Every sample format, gray and color, both storages, uncompressed.
        foreach (var format in Enum.GetValues<XisfSampleFormat>())
        {
            yield return ($"gray-{format}", One($"gray-{format}", FileOf(Image(format, 7, 5, 1))));
            yield return ($"rgb-{format}", One($"rgb-{format}", FileOf(Image(format, 6, 4, 3, XisfPixelStorage.Normal))));
        }

        // Every codec, with and without byte shuffling, every checksum.
        var checksums = Enum.GetValues<XisfChecksumAlgorithm>();
        int k = 0;
        foreach (var codec in new[] { XisfCompressionCodec.Zlib, XisfCompressionCodec.Lz4, XisfCompressionCodec.Lz4Hc, XisfCompressionCodec.Zstd })
        {
            foreach (bool shuffle in new[] { false, true })
            {
                foreach (var format in new[] { XisfSampleFormat.UInt16, XisfSampleFormat.Float32 })
                {
                    var image = Image(format, 40, 30, 3);
                    var options = new XisfWriteOptions { ChecksumAlgorithm = checksums[k++ % checksums.Length], Compression = new XisfCompression(codec, Shuffle: shuffle) };
                    yield return ($"{codec}-{shuffle}-{format}", One($"{codec}-{(shuffle ? "sh-" : "")}{format}", FileOf(image), options));
                }
            }
        }

        // Compression sub-blocks: the writer makes them for blocks over 1 GiB; the limit, internal, is lowered through reflection.
        foreach (var codec in new[] { XisfCompressionCodec.Zstd, XisfCompressionCodec.Lz4, XisfCompressionCodec.Zlib, XisfCompressionCodec.Lz4Hc })
        {
            var options = WithSubblocks(new XisfWriteOptions { Compression = new XisfCompression(codec, Shuffle: codec != XisfCompressionCodec.Zlib), ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1, MaxInlineBlockSize = 0 }, 700);
            var ramp = XisfImage.Create<ushort>(Samples(40 * 30, i => (ushort)(i / 3)), 40, 30);
            yield return ($"subblocks-{codec}", One($"subblocks-{codec}", FileOf(ramp), options));
        }

        // Inline blocks (small images), attached blocks without alignment.
        yield return ("inline", One("inline", FileOf(Image(XisfSampleFormat.UInt8, 4, 3, 1), Image(XisfSampleFormat.Float64, 2, 2, 1)),
            new XisfWriteOptions { MaxInlineBlockSize = 65535 }));
        yield return ("unaligned", One("unaligned", FileOf(Image(XisfSampleFormat.UInt16, 9, 9, 2), Image(XisfSampleFormat.UInt8, 3, 3, 1)),
            new XisfWriteOptions { BlockAlignment = 1, MaxInlineBlockSize = 0, ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 }));

        // Properties of every type: on the file, in the metadata, on an image; inline and attached, compressed.
        var withProperties = FileOf(Image(XisfSampleFormat.UInt16, 8, 8, 1));
        foreach (var p in AllProperties("File:", large: false)) withProperties.Properties.Set(p);
        foreach (var p in AllProperties("Image:", large: true)) withProperties.Images[0].Properties.Set(p);
        withProperties.Metadata.Set("Observation:Object:Name", "M 42");
        withProperties.Images[0].FitsKeywords.Add(new XisfFitsKeyword("OBJECT", "'M 42'", "the object"));
        withProperties.Images[0].FitsKeywords.Add(new XisfFitsKeyword("HISTORY", "", "a step"));
        yield return ("properties", One("properties", withProperties));
        yield return ("properties-zstd", One("properties-zstd", withProperties,
            new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1, Compression = XisfCompression.Zstd, MaxInlineBlockSize = 64 }));
        yield return ("properties-attached", One("properties-attached", withProperties, new XisfWriteOptions { MaxInlineBlockSize = 0 }));

        // Optional elements: every one, with a thumbnail and an ICC profile in blocks.
        var optional = Image(XisfSampleFormat.UInt16, 16, 12, 3);
        optional.ColorSpace = XisfColorSpace.Rgb;
        optional.Bounds = new XisfBounds(0, 65535);
        optional.ImageType = "Light";
        optional.Offset = 100;
        optional.Orientation = XisfImageOrientation.Rotate90Flip;
        optional.Id = "Light_001";
        optional.Uuid = "9b4bbd3a-49b9-4b7e-bf0a-24e3d1e40a7c";
        optional.ColorFilterArray = new XisfColorFilterArray("RGGB", 2, 2, "Bayer");
        optional.Resolution = new XisfResolution(72, 96, XisfResolutionUnit.Centimeter);
        optional.DisplayFunction = new XisfDisplayFunction(new XisfChannelValues(0.25), new XisfChannelValues(0.01), new XisfChannelValues(0.99),
            new XisfChannelValues(0), new XisfChannelValues(1), "stretch");
        optional.RgbWorkingSpace = XisfRgbWorkingSpace.Srgb;
        optional.IccProfile = new XisfIccProfile(Samples(300, i => (byte)i));
        optional.Thumbnail = XisfThumbnail.Create<byte>(Samples(8 * 6 * 3, i => (byte)i), 8, 6, 3);
        yield return ("optional", One("optional", FileOf(optional)));
        yield return ("optional-lz4", One("optional-lz4", FileOf(optional), new XisfWriteOptions { Compression = XisfCompression.Lz4Hc, ChecksumAlgorithm = XisfChecksumAlgorithm.Sha3_512 }));

        // Several dimensions, one sample, many channels.
        yield return ("volume", One("volume", FileOf(XisfImage.Create<float>(Samples(4 * 3 * 2 * 2, i => (float)i), [4, 3, 2], 2))));
        yield return ("one", One("one", FileOf(XisfImage.Create<byte>([42], 1, 1))));
        yield return ("channels", One("channels", FileOf(XisfImage.Create<ushort>(Samples(3 * 2 * 9, i => (ushort)i), [3, 2], 9))));
        yield return ("thumbnail16", One("thumbnail16", FileOf(WithThumbnail16(Image(XisfSampleFormat.UInt8, 5, 5, 1))),
            new XisfWriteOptions { MaxInlineBlockSize = 0 }));
    }

    private static XisfWriteOptions WithSubblocks(XisfWriteOptions options, int size)
    {
        var property = typeof(XisfWriteOptions).GetProperty("MaxSubblockSize", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("XisfWriteOptions.MaxSubblockSize is gone: update the seeds of sub-blocks.");
        var copy = options with { };
        property.SetValue(copy, size);
        return copy;
    }

    private static XisfImage WithThumbnail16(XisfImage image)
    {
        image.Thumbnail = XisfThumbnail.Create<ushort>(Samples(4 * 4, i => (ushort)(i * 1000)), 4, 4, 1, layout: XisfPixelStorage.Normal);
        return image;
    }

    // ---- Distributed units ----

    private static IEnumerable<(string, FuzzInput)> Distributed()
    {
        yield return ("dist-plain", SaveDistributed("plain", FileOf(Image(XisfSampleFormat.UInt16, 12, 10, 3), Image(XisfSampleFormat.Float32, 6, 6, 1)),
            new XisfWriteOptions { MaxInlineBlockSize = 0 }));
        var props = FileOf(Image(XisfSampleFormat.UInt8, 20, 10, 1));
        foreach (var p in AllProperties("P:", large: true)) props.Properties.Set(p);
        props.Images[0].IccProfile = new XisfIccProfile(Samples(500, i => (byte)(i * 3)));
        props.Images[0].Thumbnail = XisfThumbnail.Create<byte>(Samples(9, i => (byte)i), 3, 3);
        yield return ("dist-zstd", SaveDistributed("zstd", props,
            new XisfWriteOptions { MaxInlineBlockSize = 16, Compression = XisfCompression.Zstd, ChecksumAlgorithm = XisfChecksumAlgorithm.Sha512, BlockAlignment = 16 }));

        // A header that points to a whole file (no index id) and to a data blocks file of two index nodes with free elements.
        byte[] pixels = Samples(64, i => (byte)i);
        byte[] whole = pixels;
        var nodes = BlocksFileWithTwoNodes([(0x1111, pixels), (0x2222, Samples(16, i => (byte)(255 - i)))]);
        string xml = Xml(
            "<Image geometry=\"8:8:1\" sampleFormat=\"UInt8\" location=\"path(pixels.raw)\"/>"
            + "<Image geometry=\"8:8:1\" sampleFormat=\"UInt8\" location=\"path(@header_dir/blocks.xisb):0x1111\"/>"
            + "<Property id=\"Other\" type=\"UI8Vector\" length=\"16\" location=\"path(blocks.xisb):8738\"/>");
        // A header file is the XML header alone (XISF 1.0, section 9.3).
        yield return ("dist-handmade", new FuzzInput("unit.xish", new Dictionary<string, byte[]>
        {
            ["unit.xish"] = Encoding.UTF8.GetBytes(xml),
            ["pixels.raw"] = whole,
            ["blocks.xisb"] = nodes,
        }));
    }

    private static FuzzInput SaveDistributed(string name, XisfFile file, XisfWriteOptions options)
    {
        string directory = Path.Combine(Path.GetTempPath(), "xisfnet-fuzz-seed-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            file.SaveDistributed(Path.Combine(directory, name + ".xish"), options);
            return new FuzzInput(name + ".xish", Directory.GetFiles(directory).ToDictionary(f => Path.GetFileName(f), File.ReadAllBytes));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>A data blocks file whose index has two nodes: the first with a free element and the first block, the second with the rest.</summary>
    private static byte[] BlocksFileWithTwoNodes(IReadOnlyList<(ulong Id, byte[] Data)> blocks)
    {
        using var stream = new MemoryStream();
        var writer = new BinaryWriter(stream);
        writer.Write("XISB0100"u8);
        writer.Write(0L);
        long firstNode = stream.Position;
        long secondNode = firstNode + 16 + 2 * 40;
        long data = secondNode + 16 + (blocks.Count - 1) * 40L;
        var positions = new List<long>();
        foreach (var (_, bytes) in blocks)
        {
            positions.Add(data);
            data += bytes.Length;
        }
        // First node: a free element, then the first block.
        writer.Write(2u);
        writer.Write(0u);
        writer.Write((ulong)secondNode);
        writer.Write(new byte[40]);
        WriteElement(writer, blocks[0].Id, positions[0], blocks[0].Data.Length);
        writer.Write((uint)(blocks.Count - 1));
        writer.Write(0u);
        writer.Write(0ul);
        for (int i = 1; i < blocks.Count; i++) WriteElement(writer, blocks[i].Id, positions[i], blocks[i].Data.Length);
        foreach (var (_, bytes) in blocks) writer.Write(bytes);
        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteElement(BinaryWriter writer, ulong id, long position, long length)
    {
        writer.Write(id);
        writer.Write((ulong)position);
        writer.Write((ulong)length);
        writer.Write(0ul);
        writer.Write(0ul);
    }

    // ---- Written by hand ----

    /// <summary>The XML of a header around <paramref name="body"/>.</summary>
    public static string Xml(string body) => $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><xisf version=\"1.0\" xmlns=\"{Ns}\">{body}</xisf>";

    /// <summary>The 16 bytes that open a monolithic file: the signature, the length of the XML header, a reserved field.</summary>
    public static byte[] Preamble(int headerLength, uint reserved = 0)
    {
        var preamble = new byte[16];
        "XISF0100"u8.CopyTo(preamble);
        BinaryPrimitives.WriteUInt32LittleEndian(preamble.AsSpan(8), (uint)headerLength);
        BinaryPrimitives.WriteUInt32LittleEndian(preamble.AsSpan(12), reserved);
        return preamble;
    }

    /// <summary>A file of the monolithic layout: the preamble, the XML header, and blocks at given positions.</summary>
    public static byte[] Monolithic(string xml, params (long Position, byte[] Data)[] blocks)
    {
        byte[] header = Encoding.UTF8.GetBytes(xml);
        long length = 16 + header.Length;
        foreach (var (position, data) in blocks) length = Math.Max(length, position + data.Length);
        var file = new byte[length];
        Preamble(header.Length).CopyTo(file, 0);
        header.CopyTo(file, 16);
        foreach (var (position, data) in blocks) data.CopyTo(file, position);
        return file;
    }

    /// <summary>A zlib stream of the bytes.</summary>
    public static byte[] Zlib(ReadOnlySpan<byte> data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal)) zlib.Write(data);
        return output.ToArray();
    }

    /// <summary>Bytes of a seeded random generator: the same for the same seed, and no codec makes them smaller.</summary>
    public static byte[] Noise(int length, int seed)
    {
        var data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    /// <summary>Planar samples (channel after channel) as the samples of the normal storage (the channels of a pixel together).</summary>
    public static T[] Interleave<T>(T[] planar, int channels)
    {
        int pixels = planar.Length / channels;
        var normal = new T[planar.Length];
        for (int c = 0; c < channels; c++)
            for (int i = 0; i < pixels; i++)
                normal[i * channels + c] = planar[c * pixels + i];
        return normal;
    }

    private static string Sha1(byte[] data) => "sha-1:" + Convert.ToHexStringLower(SHA1.HashData(data));

    private static IEnumerable<(string, FuzzInput)> Handmade()
    {
        byte[] gray = Samples(8 * 4, i => (byte)(i * 5));
        ushort[] words = Samples(6 * 4, i => (ushort)(i * 1111));
        byte[] wordBytes = MemoryMarshal.AsBytes(words.AsSpan()).ToArray();
        byte[] bigEndian = new byte[wordBytes.Length];
        for (int i = 0; i < wordBytes.Length; i += 2) (bigEndian[i], bigEndian[i + 1]) = (wordBytes[i + 1], wordBytes[i]);

        // Inline (hex, base64) and embedded blocks, big-endian data, a checksum.
        yield return ("inline-hex", new("inline-hex.xisf", Monolithic(Xml(
            $"<Image geometry=\"8:4:1\" sampleFormat=\"UInt8\" location=\"inline:hex\" checksum=\"{Sha1(gray)}\">{Convert.ToHexString(gray)}</Image>"))));
        yield return ("embedded", new("embedded.xisf", Monolithic(Xml(
            $"<Image geometry=\"6:4:1\" sampleFormat=\"UInt16\" byteOrder=\"big\" location=\"embedded\"><Data encoding=\"base64\">{Convert.ToBase64String(bigEndian)}</Data></Image>"
            + $"<Property id=\"Emb\" type=\"UI16Vector\" length=\"24\" location=\"embedded\"><Data encoding=\"hex\">{Convert.ToHexString(wordBytes)}</Data></Property>"))));

        // An embedded compressed block, and an attached block in two zlib sub-blocks.
        byte[] packed = Zlib(wordBytes);
        yield return ("embedded-zlib", new("embedded-zlib.xisf", Monolithic(Xml(
            $"<Image geometry=\"6:4:1\" sampleFormat=\"UInt16\" location=\"embedded\"><Data encoding=\"base64\" compression=\"zlib:{wordBytes.Length}\">{Convert.ToBase64String(packed)}</Data></Image>"))));
        byte[] first = Zlib(wordBytes.AsSpan(0, 20)), second = Zlib(wordBytes.AsSpan(20));
        byte[] both = [.. first, .. second];
        yield return ("subblocks", new("subblocks.xisf", Monolithic(Xml(
            $"<Image geometry=\"6:4:1\" sampleFormat=\"UInt16\" location=\"attachment:4096:{both.Length}\" compression=\"zlib:{wordBytes.Length}\" "
            + $"subblocks=\"{first.Length},20:{second.Length},{wordBytes.Length - 20}\" checksum=\"{Sha1(both)}\"/>"), (4096, both))));
        byte[] shuffled = new byte[wordBytes.Length];
        for (int i = 0; i < words.Length; i++) (shuffled[i], shuffled[words.Length + i]) = (wordBytes[2 * i], wordBytes[2 * i + 1]);
        byte[] shuffledPacked = Zlib(shuffled);
        yield return ("zlib-sh", new("zlib-sh.xisf", Monolithic(Xml(
            $"<Image geometry=\"6:4:1\" sampleFormat=\"UInt16\" location=\"attachment:2048:{shuffledPacked.Length}\" compression=\"zlib+sh:{wordBytes.Length}:2\"/>"),
            (2048, shuffledPacked))));

        // References: an image whose properties are shared, a Reference to a Reference, a shared attached block.
        yield return ("references", new("references.xisf", Monolithic(Xml(
            "<Property uid=\"p1\" id=\"Shared\" type=\"String\">one</Property>"
            + "<Metadata><Reference ref=\"p1\"/><Property id=\"XISF:CreatorApplication\" type=\"String\">fuzz</Property></Metadata>"
            + "<Image uid=\"img\" geometry=\"8:4:1\" sampleFormat=\"UInt8\" location=\"attachment:4096:32\"><Reference ref=\"p2\"/></Image>"
            + "<Reference ref=\"img\"/>"
            + "<Unknown uid=\"p2\" xmlns=\"urn:other\"/><Reference uid=\"p3\" ref=\"p1\"/>"
            + "<Property uid=\"vec\" id=\"V\" type=\"F32Vector\" length=\"2\" location=\"inline:base64\">AACAPwAAAEA=</Property>"),
            (4096, gray))));

        // Unknown elements with blocks, comments, processing instructions, namespaces, a header padded with zeros.
        string unknown = Xml(
            "<!-- a comment --><?pi data?><x:Extra xmlns:x=\"urn:x\" location=\"attachment:4096:8\" x:attr=\"1\"><x:Child location=\"inline:hex\">0102</x:Child></x:Extra>"
            + "<Image geometry=\"2:2:2\" sampleFormat=\"Float32\" pixelStorage=\"Normal\" colorSpace=\"Gray\" bounds=\"0:1\" offset=\"0.5\" orientation=\"-90;flip\" "
            + "imageType=\"Flat\" id=\"_a\" extra=\"kept\" location=\"inline:base64\">AACAPwAAAEAAAEBAAACAQAAAoEAAAMBAAADgQAAAAEE=</Image>");
        byte[] padded = Monolithic(unknown + new string('\0', 0), (4096, Samples(8, i => (byte)i)));
        yield return ("unknown", new("unknown.xisf", padded));

        // Optional elements written by hand, with attributes in other forms.
        yield return ("optional-hand", new("optional-hand.xisf", Monolithic(Xml(
            "<Image geometry=\"4:2:3\" sampleFormat=\"UInt8\" colorSpace=\"RGB\" location=\"inline:hex\">" + new string('7', 48)
            + "<ColorFilterArray pattern=\"GRBG\" width=\"2\" height=\"2\"/><Resolution horizontal=\"300\" vertical=\"300\" unit=\"inch\"/>"
            + "<DisplayFunction m=\"0.5:0.5:0.5:0.5\" s=\"0:0:0:0\" h=\"1:1:1:1\" l=\"0:0:0:0\" r=\"1:1:1:1\"/>"
            + "<RGBWorkingSpace x=\"0.64:0.3:0.15\" y=\"0.33:0.6:0.06\" Y=\"0.2126:0.7152:0.0722\" gamma=\"2.2\"/>"
            + "<ICCProfile location=\"inline:base64\">AAECAwQFBgc=</ICCProfile>"
            + "<Thumbnail geometry=\"2:1:3\" sampleFormat=\"UInt8\" colorSpace=\"RGB\" location=\"inline:hex\">010203040506</Thumbnail>"
            + "</Image>"))));
    }
}
