using System.Buffers.Binary;
using System.Numerics;
using System.Xml.Linq;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Rules of the XISF 1.0 specification (revision 2) checked one by one, with the section that states them.</summary>
public class ConformanceTests
{
    private static XElement ImageElement(byte[] file) => XDocument.Parse(Raw.HeaderOf(file)).Root!.Element(XName.Get("Image", Raw.Ns))!;

    private static XisfFile WithImage(XisfImage image)
    {
        var file = new XisfFile();
        file.Images.Add(image);
        return file;
    }

    [Fact]
    public void The_pixels_of_a_small_image_are_embedded_never_inline()
    {
        // Section 11.5: "An Image element cannot serialize pixel data as an inline XISF data block."
        var image = XisfImage.Create<ushort>([1, 2, 3, 4], 2, 2);
        var element = ImageElement(Seeds.Save(WithImage(image)));
        Assert.Equal("embedded", (string?)element.Attribute("location"));
        var data = element.Element(XName.Get("Data", Raw.Ns))!;
        Assert.Equal("base64", (string?)data.Attribute("encoding"));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, Raw.RoundTrip(WithImage(image)).Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void The_compression_of_an_embedded_block_is_on_its_Data_element()
    {
        // Section 10.6: for an embedded block, "the compression attribute shall be an attribute of the child Data element".
        var image = XisfImage.Create<ushort>(new ushort[1000], 1000, 1);
        var options = new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256, Compression = XisfCompression.Zstd };
        var element = ImageElement(Seeds.Save(WithImage(image), options));
        Assert.Equal("embedded", (string?)element.Attribute("location"));
        Assert.Null(element.Attribute("compression"));
        var data = element.Element(XName.Get("Data", Raw.Ns))!;
        Assert.StartsWith("zstd+sh:2000:2", (string?)data.Attribute("compression"));
        Assert.StartsWith("sha-256:", (string?)element.Attribute("checksum"));
        Assert.Equal(new ushort[1000], Raw.RoundTrip(WithImage(image), options).Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void The_checksum_and_byte_order_of_an_embedded_block_are_also_read_from_its_Data_element()
    {
        // The specification does not say where they go for an embedded block: both places are read.
        byte[] pixels = [0, 1, 0, 2];
        string sha1 = Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(pixels));
        string body = "<Image geometry=\"2:1:1\" sampleFormat=\"UInt16\" location=\"embedded\">"
            + $"<Data encoding=\"hex\" byteOrder=\"big\" checksum=\"sha1:{sha1}\">00010002</Data></Image>";
        using var file = Raw.Read(Raw.File(body));
        Assert.Equal(new ushort[] { 1, 2 }, file.Images[0].ReadPixels<ushort>());
        Assert.Equal(XisfChecksumAlgorithm.Sha1, file.Images[0].DataBlock!.ChecksumAlgorithm);

        string damaged = body.Replace(sha1, new string('0', 40), StringComparison.Ordinal);
        Assert.Throws<XisfChecksumException>(() => Raw.Read(Raw.File(damaged)));
    }

    [Fact]
    public void A_compressed_block_without_subblocks_of_its_uncompressed_length_is_stored_as_it_is()
    {
        // Section 10.6.1: a block without subblocks attribute is one subblock; equal lengths mean uncompressed data.
        byte[] pixels = [5, 0, 6, 0, 7, 0, 8, 0];
        string body = $"<Image geometry=\"4:1:1\" sampleFormat=\"UInt16\" location=\"inline:base64\" compression=\"lz4:8\">{Convert.ToBase64String(pixels)}</Image>";
        Assert.Equal(new ushort[] { 5, 6, 7, 8 }, Raw.Read(Raw.File(body)).Images[0].ReadPixels<ushort>());
        body = body.Replace("lz4:8", "zlib:8", StringComparison.Ordinal);
        Assert.Equal(new ushort[] { 5, 6, 7, 8 }, Raw.Read(Raw.File(body)).Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void The_header_begins_with_the_declaration_the_specification_requires()
    {
        // Section 9.5: the header begins with <?xml version="1.0" encoding="UTF-8"?>, root xisf version 1.0 in the XISF namespace.
        string xml = Raw.HeaderOf(Seeds.Save(new XisfFile()));
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", xml);
        var root = XDocument.Parse(xml).Root!;
        Assert.Equal("1.0", (string?)root.Attribute("version"));
        Assert.Equal("http://www.pixinsight.com/xisf http://pixinsight.com/xisf/xisf-1.0.xsd",
            (string?)root.Attribute(XName.Get("schemaLocation", "http://www.w3.org/2001/XMLSchema-instance")));
        // Section 11.4: the mandatory metadata properties.
        var metadata = root.Element(XName.Get("Metadata", Raw.Ns))!.Elements().ToDictionary(e => (string)e.Attribute("id")!, e => (string)e.Attribute("type")!);
        Assert.Equal("TimePoint", metadata["XISF:CreationTime"]);
        Assert.Equal("String", metadata["XISF:CreatorApplication"]);
        Assert.Equal("UInt16", metadata["XISF:BlockAlignmentSize"]);
        Assert.Equal("UInt16", metadata["XISF:MaxInlineBlockSize"]);
    }

    [Fact]
    public void Complex_images_get_no_default_bounds_and_real_ones_do()
    {
        // Section 11.5.1: bounds are required for Float32 and Float64; the representable range of complex images is undefined.
        var complex = XisfImage.Create<Complex>(new Complex[4], 2, 2);
        Assert.Null(complex.Bounds);
        Assert.Null(ImageElement(Seeds.Save(WithImage(complex))).Attribute("bounds"));
        var real = XisfImage.Create<float>(new float[4], 2, 2);
        Assert.Equal("0:1", (string?)ImageElement(Seeds.Save(WithImage(real))).Attribute("bounds"));
    }

    [Fact]
    public void The_default_range_of_an_integer_image_is_not_written_as_bounds()
    {
        // Section 11.5.1: when the bounds of an integer image are its default range, 0 to 2^k - 1, they "should not be specified".
        var bytes = XisfImage.Create<byte>(new byte[4], 2, 2);
        bytes.Bounds = new XisfBounds(0, 255);
        Assert.Null(ImageElement(Seeds.Save(WithImage(bytes))).Attribute("bounds"));
        var words = XisfImage.Create<ushort>(new ushort[4], 2, 2);
        words.Bounds = new XisfBounds(0, 65535);
        Assert.Null(ImageElement(Seeds.Save(WithImage(words))).Attribute("bounds"));
        words.Bounds = new XisfBounds(0, 4095);
        Assert.Equal("0:4095", (string?)ImageElement(Seeds.Save(WithImage(words))).Attribute("bounds"));
        var wide = XisfImage.Create<ulong>(new ulong[4], 2, 2);
        wide.Bounds = new XisfBounds(0, ulong.MaxValue);
        Assert.Null(ImageElement(Seeds.Save(WithImage(wide))).Attribute("bounds"));
    }

    [Theory]
    [InlineData("Image:GroupId", "-group", "11.5.3.5")]
    [InlineData("Image:GroupId", "a b", "11.5.3.5")]
    [InlineData("Image:SubgroupId", "sub", "without Image:GroupId")]
    public void Group_identifiers_outside_the_rules_are_refused_at_save(string id, string value, string message)
    {
        var image = XisfImage.Create<byte>([1], 1, 1);
        image.Properties.Set(id, value);
        Assert.Contains(message, Assert.Throws<InvalidOperationException>(() => Seeds.Save(WithImage(image))).Message);
        image.Properties.Set("Image:GroupId", "_Night-1.2");
        image.Properties.Set("Image:SubgroupId", "0.R");
        Seeds.Save(WithImage(image));
    }

    public static TheoryData<Action<XisfImage>, string> InvalidImages() => new()
    {
        { i => i.Id = "1st", "id '1st'" },
        { i => i.Id = "a-b", "id 'a-b'" },
        { i => i.Uuid = "not-a-uuid", "uuid" },
        { i => i.Uuid = "1b4e28ba-2fa1-11d2-883f-0016d3cca427", "version 4" },
        { i => i.Uuid = "0a2b2f8e-6f0e-4c2a-7a52-1c1fd31f4a77", "version 4" },
        { i => i.ImageType = "light", "image type 'light'" },
        { i => i.ImageType = "Flatdark", "image type" },
        { i => i.Offset = -1, "offset" },
        { i => i.Offset = double.NaN, "offset" },
    };

    [Theory]
    [MemberData(nameof(InvalidImages))]
    public void Image_attributes_outside_the_specification_are_refused_when_set(Action<XisfImage> change, string message)
    {
        // Section 11.5.2; issue #43: refused when set, as ColorSpace and Orientation are, not only by a save.
        var image = XisfImage.Create<byte>([1], 1, 1);
        var e = Assert.ThrowsAny<ArgumentException>(() => change(image));
        Assert.Equal("value", e.ParamName);
        Assert.Contains(message, e.Message);
        Assert.Null(image.Id);
        Assert.Null(image.Uuid);
        Assert.Null(image.ImageType);
        Assert.Equal(0, image.Offset);
    }

    public static TheoryData<string, string> InvalidImageAttributes() => new()
    {
        { "id=\"1st\"", "id '1st'" },
        { "uuid=\"not-a-uuid\"", "uuid" },
        { "uuid=\"1b4e28ba-2fa1-11d2-883f-0016d3cca427\"", "version 4" },
        { "imageType=\"light\"", "image type 'light'" },
        { "offset=\"-1\"", "offset" },
        { "offset=\"NaN\"", "offset" },
    };

    [Theory]
    [MemberData(nameof(InvalidImageAttributes))]
    public void Image_attributes_outside_the_specification_are_read_as_written_and_not_written(string attribute, string message)
    {
        // A reader keeps them as read; a save refuses them until they are corrected.
        using var file = Raw.Read(Raw.File($"<Image {attribute} geometry=\"1:1\" sampleFormat=\"UInt8\" location=\"embedded\"><Data encoding=\"hex\">01</Data></Image>"));
        var e = Assert.Throws<InvalidOperationException>(() => Seeds.Save(file));
        Assert.Contains(message, e.Message);
    }

    [Fact]
    public void Image_attributes_of_the_specification_are_written()
    {
        var image = XisfImage.Create<byte>([1], 1, 1);
        image.Id = "_Light_01";
        image.Uuid = "0a2b2f8e-6f0e-4c2a-9a52-1c1fd31f4a77";
        image.Offset = 100;
        var element = ImageElement(Seeds.Save(WithImage(image)));
        Assert.Equal("_Light_01", (string?)element.Attribute("id"));
        Assert.Equal("0a2b2f8e-6f0e-4c2a-9a52-1c1fd31f4a77", (string?)element.Attribute("uuid"));
        image.Uuid = "0A2B2F8E-6F0E-4C2A-BA52-1C1FD31F4A77";
        Assert.Equal("0a2b2f8e-6f0e-4c2a-ba52-1c1fd31f4a77", (string?)ImageElement(Seeds.Save(WithImage(image))).Attribute("uuid"));
        Assert.Equal("100", (string?)element.Attribute("offset"));
        foreach (string type in new[] { "Bias", "Dark", "Flat", "Light", "MasterBias", "MasterDark", "MasterFlat", "MasterLight", "DefectMap",
            "RejectionMapHigh", "RejectionMapLow", "BinaryRejectionMapHigh", "BinaryRejectionMapLow", "SlopeMap", "WeightMap" })
        {
            image.ImageType = type;
            Assert.Equal(type, (string?)ImageElement(Seeds.Save(WithImage(image))).Attribute("imageType"));
        }
    }

    [Fact]
    public void Image_ids_are_unique_in_a_unit()
    {
        // Revision 1, section 11.5: "The id attribute of an Image core element must be unique within the XISF unit."
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<byte>([1], 1, 1));
        file.Images.Add(XisfImage.Create<byte>([2], 1, 1));
        file.Images[0].Id = file.Images[1].Id = "same";
        Assert.Contains("unique", Assert.Throws<InvalidOperationException>(() => Seeds.Save(file)).Message);

        // Read as they are: a reader of a file that breaks the rule does not lose it.
        string twice = "<Image id=\"x\" geometry=\"1:1\" sampleFormat=\"UInt8\" location=\"embedded\"><Data encoding=\"hex\">01</Data></Image>";
        Assert.Equal(2, Raw.Read(Raw.File(twice + twice)).Images.Count);
    }

    [Fact]
    public void Fits_keywords_are_written_as_section_11_6_wants_them()
    {
        // Names in upper case and not padded; COMMENT and HISTORY have an empty value.
        var image = XisfImage.Create<byte>([1], 1, 1);
        image.FitsKeywords.Add(new XisfFitsKeyword("exptime ", "300", "Exposure time"));
        image.FitsKeywords.Add(new XisfFitsKeyword("HISTORY", "calibrated"));
        image.FitsKeywords.Add(new XisfFitsKeyword("COMMENT", "", "a comment"));
        var keywords = ImageElement(Seeds.Save(WithImage(image))).Elements(XName.Get("FITSKeyword", Raw.Ns))
            .Select(e => ((string)e.Attribute("name")!, (string)e.Attribute("value")!, (string)e.Attribute("comment")!)).ToList();
        Assert.Equal(("EXPTIME", "300", "Exposure time"), keywords[0]);
        Assert.Equal(("HISTORY", "", "calibrated"), keywords[1]);
        Assert.Equal(("COMMENT", "", "a comment"), keywords[2]);
    }

    [Theory]
    [InlineData("'M42 ''Orion'''", "'M42 ''Orion'''")]
    [InlineData("  '  padded  '  ", "'  padded  '")]
    [InlineData("''", "''")]
    [InlineData("T", "T")]
    [InlineData("F", "F")]
    [InlineData("-42", "-42")]
    [InlineData("300.", "300.")]
    [InlineData(".5", ".5")]
    [InlineData("-1.5E+03", "-1.5E+03")]
    [InlineData("2.0D-5", "2.0D-5")]
    [InlineData("1.5e-05", "1.5e-05")]
    [InlineData("1.2e-05", "1.2e-05")] // The lowercase exponent of PixInsight.
    [InlineData("(1.5, -2)", "(1.5, -2)")]
    [InlineData("'Nébuleuse'", "'Nébuleuse'")]
    [InlineData("", "")]
    public void Fits_values_are_written_without_padding(string value, string written)
    {
        // Section 11.6: values comply with FITS 4.0 and "encoders should not pad keyword values".
        var image = XisfImage.Create<byte>([1], 1, 1);
        image.FitsKeywords.Add(new XisfFitsKeyword("KEY", value));
        var keyword = ImageElement(Seeds.Save(WithImage(image))).Element(XName.Get("FITSKeyword", Raw.Ns))!;
        Assert.Equal(written, (string?)keyword.Attribute("value"));
    }

    [Theory]
    [InlineData("KEY", "M42", "not a FITS value")]
    [InlineData("KEY", "'open", "not a FITS value")]
    [InlineData("KEY", "'a'b'", "not a FITS value")]
    [InlineData("KEY", "'tab\there'", "not a FITS value")]
    [InlineData("KEY", "true", "not a FITS value")]
    [InlineData("KEY", "NaN", "not a FITS value")]
    [InlineData("KEY", "1.5.2", "not a FITS value")]
    [InlineData("KEY", "(1, 2", "not a FITS value")]
    [InlineData("TOOLONGNAME", "1", "at most 8 characters")]
    [InlineData("DATE OBS", "1", "at most 8 characters")]
    [InlineData("KEY.1", "1", "at most 8 characters")]
    [InlineData("NAXIS01", "1", "leading zero")]
    [InlineData("CTYPE01A", "'RA'", "leading zero")]
    [InlineData("PC1_01", "1", "leading zero")]
    public void Fits_keywords_outside_the_rules_of_FITS_are_refused_at_save(string name, string value, string message)
    {
        var image = XisfImage.Create<byte>([1], 1, 1);
        image.FitsKeywords.Add(new XisfFitsKeyword(name, value));
        var error = Assert.Throws<InvalidOperationException>(() => Seeds.Save(WithImage(image)));
        Assert.Contains(message, error.Message);
        Assert.Contains("11.6", error.Message);
    }

    [Fact]
    public void A_long_fits_value_is_checked_in_linear_time()
    {
        // A value comes from a file: one of a million digits followed by a letter is refused at once, not after quadratic backtracking.
        var image = XisfImage.Create<byte>([1], 1, 1);
        image.FitsKeywords.Add(new XisfFitsKeyword("KEY", new string('1', 1_000_000) + "x"));
        image.FitsKeywords.Add(new XisfFitsKeyword("KEY2", "(" + new string('1', 1_000_000) + " , " + new string(' ', 1_000_000) + "x)"));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Throws<InvalidOperationException>(() => Seeds.Save(WithImage(image)));
        image.FitsKeywords.RemoveAt(0);
        Assert.Throws<InvalidOperationException>(() => Seeds.Save(WithImage(image)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"{watch.Elapsed}");
    }

    [Theory]
    [InlineData("\u0131")]
    [InlineData("\u017F")]
    public void A_name_with_a_letter_beyond_ASCII_is_refused_even_when_its_upper_case_is_ASCII(string letter)
    {
        var image = XisfImage.Create<byte>([1], 1, 1);
        image.FitsKeywords.Add(new XisfFitsKeyword("KEY" + letter, "1"));
        Assert.Contains("11.6", Assert.Throws<InvalidOperationException>(() => Seeds.Save(WithImage(image))).Message);
    }

    [Theory]
    [InlineData("NAXIS1")]
    [InlineData("NAXIS10")]
    [InlineData("PC1_2")]
    [InlineData("FILTER01")]
    [InlineData("PSFFLX00")] // Index 00 on keywords that are not indexed keywords of the standard, as PixInsight writes them.
    [InlineData("NOISE00")]
    [InlineData("CCD-TEMP")]
    [InlineData("X_BAYER")]
    public void Fits_names_of_the_rules_are_written(string name)
    {
        var image = XisfImage.Create<byte>([1], 1, 1);
        image.FitsKeywords.Add(new XisfFitsKeyword(name, "1"));
        Assert.Equal(name, (string?)ImageElement(Seeds.Save(WithImage(image))).Element(XName.Get("FITSKeyword", Raw.Ns))!.Attribute("name"));
    }

    [Fact]
    public void A_blank_keyword_is_commentary_and_a_keyword_read_outside_the_rules_is_kept_until_a_save()
    {
        var image = XisfImage.Create<byte>([1], 1, 1);
        image.FitsKeywords.Add(new XisfFitsKeyword("", "text", "more"));
        var blank = ImageElement(Seeds.Save(WithImage(image))).Element(XName.Get("FITSKeyword", Raw.Ns))!;
        Assert.Equal(("", "", "text more"), ((string)blank.Attribute("name")!, (string)blank.Attribute("value")!, (string)blank.Attribute("comment")!));

        using var read = Raw.Read(Raw.File("<Image geometry=\"1:1\" sampleFormat=\"UInt8\" location=\"embedded\"><FITSKeyword name=\"OBJECT\" value=\"M42\" comment=\"\"/><Data encoding=\"hex\">01</Data></Image>"));
        Assert.Equal("M42", read.Images[0].FitsKeywords[0].Value);
        Assert.Throws<InvalidOperationException>(() => Seeds.Save(read));
    }

    [Fact]
    public void A_thumbnail_is_rgb_or_gray_with_at_most_one_alpha_channel()
    {
        // Section 11.12.
        Assert.Throws<ArgumentException>(() => XisfThumbnail.Create<byte>(new byte[3], 1, 1, 3, XisfColorSpace.CieLab));
        Assert.Throws<ArgumentException>(() => XisfThumbnail.Create<byte>(new byte[3], 1, 1, 3, XisfColorSpace.Gray));
        Assert.Throws<ArgumentException>(() => XisfThumbnail.Create<byte>(new byte[5], 1, 1, 5, XisfColorSpace.Rgb));
        Assert.Equal(2, XisfThumbnail.Create<byte>(new byte[2], 1, 1, 2, XisfColorSpace.Gray).ChannelCount);
        Assert.Equal(4, XisfThumbnail.Create<byte>(new byte[4], 1, 1, 4, XisfColorSpace.Rgb).ChannelCount);
    }

    [Fact]
    public void A_header_file_is_its_xml_header_alone()
    {
        // Section 9.3: an XISF header file holds the header only; it is read from its first byte.
        using var folder = new TempFolder();
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(Enumerable.Range(0, 5000).Select(i => (ushort)i).ToArray(), 100, 50));
        file.SaveDistributed(folder.File("u.xish"));
        byte[] header = File.ReadAllBytes(folder.File("u.xish"));
        Assert.Equal((byte)'<', header[0]);
        var root = XDocument.Parse(System.Text.Encoding.UTF8.GetString(header)).Root!;
        string location = (string)root.Element(XName.Get("Image", Raw.Ns))!.Attribute("location")!;
        Assert.Matches(@"^path\(@header_dir/u\.xisb\):0x[0-9a-f]{16}$", location);

        // Section 9.4: the uncompressed length of an uncompressed block is 0; the reserved fields are 0.
        byte[] xisb = File.ReadAllBytes(folder.File("u.xisb"));
        Assert.Equal(0UL, BinaryPrimitives.ReadUInt64LittleEndian(xisb.AsSpan(8)));
        Assert.Equal(0U, BinaryPrimitives.ReadUInt32LittleEndian(xisb.AsSpan(20)));
        Assert.Equal(ulong.Parse(location[^16..], System.Globalization.NumberStyles.HexNumber), BinaryPrimitives.ReadUInt64LittleEndian(xisb.AsSpan(32)));
        Assert.Equal(10000UL, BinaryPrimitives.ReadUInt64LittleEndian(xisb.AsSpan(48)));
        Assert.Equal(0UL, BinaryPrimitives.ReadUInt64LittleEndian(xisb.AsSpan(56)));
        Assert.Equal(0UL, BinaryPrimitives.ReadUInt64LittleEndian(xisb.AsSpan(64)));
        Assert.Equal(file.Images[0].ReadPixels<ushort>(), XisfFile.Read(folder.File("u.xish")).Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void Empty_vectors_and_matrices_are_inline_blocks_with_an_empty_content()
    {
        // Revision 1, sections 11.1.8 and 11.1.9.
        var file = new XisfFile();
        file.Properties.Set("A:Vector", Array.Empty<double>()).Set("A:Matrix", new int[0, 3]);
        var options = new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1, Compression = XisfCompression.Zstd };
        var root = XDocument.Parse(Raw.HeaderOf(Seeds.Save(file, options))).Root!;
        foreach (var e in root.Elements(XName.Get("Property", Raw.Ns)))
        {
            Assert.Equal("inline:base64", (string?)e.Attribute("location"));
            Assert.Equal("", e.Value);
            Assert.Null(e.Attribute("compression"));
        }
        var read = Raw.Read(Seeds.Save(file, options)).Properties;
        Assert.Empty(read.GetValue<double[]>("A:Vector"));
        Assert.Equal(0, read.GetValue<int[,]>("A:Matrix").GetLength(0));
    }

    [Fact]
    public void Data_that_is_neither_xisf_nor_xml_is_refused()
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read("ABCDEFGHIJKLMNOPQRSTUVWXYZ"u8.ToArray()));
        Assert.Contains("XISF0100", e.Message);
    }
}
