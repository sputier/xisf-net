using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #1: the structure of a monolithic file, its header, and the files that are refused.</summary>
public class StructureTests
{
    private const string GrayImage = "<Image geometry=\"2:2:1\" sampleFormat=\"UInt8\" location=\"inline:base64\">AQIDBA==</Image>";

    [Fact]
    public void A_minimal_file_is_read_with_its_header()
    {
        byte[] bytes = Seeds.Monolithic(
            $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><!--\nmade by hand\n--><xisf version=\"1.0\" xmlns=\"{Raw.Ns}\" xmlns:x=\"urn:x\">{GrayImage}</xisf>");
        using var file = Raw.Read(bytes);

        Assert.Equal("1.0", file.Version);
        Assert.Equal(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8)), (uint)file.HeaderSize);
        Assert.Equal(["\nmade by hand\n"], file.HeaderComments);
        Assert.Equal(Raw.Ns, file.Namespaces[""]);
        Assert.Equal("urn:x", file.Namespaces["x"]);
        Assert.NotNull(file.HeaderDocument);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, Assert.Single(file.Images).ReadPixels<byte>());
    }

    [Fact]
    public void An_empty_file_is_refused()
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read([]));
        Assert.Contains("too short", e.Message);
    }

    [Fact]
    public void A_bad_signature_is_refused()
    {
        byte[] bytes = Raw.File(GrayImage);
        bytes[4] = (byte)'9';
        var e = Assert.Throws<XisfException>(() => Raw.Read(bytes));
        Assert.Contains("XISF0100", e.Message);
    }

    [Fact]
    public void A_truncated_header_is_refused()
    {
        byte[] bytes = Raw.File(GrayImage);
        var e = Assert.Throws<XisfException>(() => Raw.Read(bytes[..^10]));
        Assert.Contains("truncated", e.Message);
    }

    [Fact]
    public void A_header_length_of_zero_is_refused()
    {
        byte[] bytes = Raw.File(GrayImage);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 0);
        Assert.Throws<XisfException>(() => Raw.Read(bytes));
    }

    [Fact]
    public void A_header_larger_than_the_limit_is_refused_before_it_is_read()
    {
        byte[] bytes = Raw.File(GrayImage);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), uint.MaxValue);
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bytes));
        Assert.Equal("MaxHeaderSize", e.LimitName);

        var small = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(Raw.File(GrayImage), new XisfReadOptions { MaxHeaderSize = 50 }));
        Assert.Equal("MaxHeaderSize", small.LimitName);
    }

    [Theory]
    [InlineData("<xisf version=\"1.0\"><Image></xisf>")]
    [InlineData("not xml at all")]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE xisf [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">]><xisf version=\"1.0\">&b;</xisf>")]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE xisf SYSTEM \"http://example.com/evil.dtd\"><xisf version=\"1.0\"/>")]
    public void Invalid_XML_and_DTDs_are_refused(string xml)
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Seeds.Monolithic(xml)));
        Assert.Contains("XML", e.Message);
    }

    [Fact]
    public void The_root_element_and_the_version_are_checked()
    {
        Assert.Contains("root element", Assert.Throws<XisfException>(() => Raw.Read(Seeds.Monolithic("<fits version=\"1.0\"/>"))).Message);
        Assert.Contains("version", Assert.Throws<XisfException>(() => Raw.Read(Seeds.Monolithic($"<xisf xmlns=\"{Raw.Ns}\"/>"))).Message);
        Assert.Contains("2.0", Assert.Throws<XisfException>(() => Raw.Read(Seeds.Monolithic($"<xisf version=\"2.0\" xmlns=\"{Raw.Ns}\"/>"))).Message);
    }

    [Fact]
    public void A_header_padded_with_zeros_and_a_reserved_field_are_tolerated()
    {
        byte[] xml = Encoding.UTF8.GetBytes($"<xisf version=\"1.0\" xmlns=\"{Raw.Ns}\">{GrayImage}</xisf>");
        byte[] bytes = [.. Seeds.Preamble(xml.Length + 20, reserved: 7), .. xml, .. new byte[20]];

        using var file = Raw.Read(bytes);
        Assert.Single(file.Images);
    }

    [Fact]
    public void Elements_without_a_namespace_are_accepted()
    {
        using var file = Raw.Read(Seeds.Monolithic("<xisf version=\"1.0\"><Image geometry=\"1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">2a</Image></xisf>"));
        Assert.Equal(new byte[] { 42 }, file.Images[0].ReadPixels<byte>());
    }

    [Fact]
    public void Unknown_elements_and_attributes_are_kept_and_written_back()
    {
        byte[] bytes = Raw.File(
            "<Image geometry=\"1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\" future=\"yes\">2a<Fancy horizontal=\"72\" unit=\"inch\"/></Image>"
            + "<Other ref=\"a\"/><Future><Inner x=\"1\"/></Future>");
        using var file = Raw.Read(bytes);
        Assert.Equal(["Other", "Future"], file.UnknownElements.Select(e => e.Name.LocalName));
        Assert.Equal("Fancy", Assert.Single(file.Images[0].UnknownElements).Name.LocalName);

        // Section 9.5 (revision 1): core elements hold no element that XISF does not define; extensions are children of the root.
        Assert.Contains("9.5", Assert.Throws<InvalidOperationException>(() => Seeds.Save(file)).Message);
        file.Images[0].UnknownElements.Clear();
        string header = Raw.HeaderOf(Seeds.Save(file));
        Assert.Contains("future=\"yes\"", header);
        Assert.Contains("<Other ref=\"a\" />", header.Replace("\"/>", "\" />"));
        Assert.Contains("<Inner x=\"1\" />", header.Replace("\"/>", "\" />"));
    }

    [Fact]
    public void An_unknown_element_with_an_attached_block_is_written_with_its_block_at_its_new_place()
    {
        byte[] icc = Enumerable.Range(0, 5000).Select(i => (byte)(i * 7)).ToArray();
        byte[] bytes = Raw.File(GrayImage + "<ICCProfile location=\"attachment:4096:5000\"/>", (4096, icc));
        using var file = Raw.Read(bytes);
        byte[] saved = Seeds.Save(file);

        var root = XDocument.Parse(Raw.HeaderOf(saved)).Root!;
        string location = (string)root.Elements().Single(e => e.Name.LocalName == "ICCProfile").Attribute("location")!;
        string[] parts = location.Split(':');
        Assert.Equal("attachment", parts[0]);
        Assert.Equal(icc, saved.AsSpan(int.Parse(parts[1]), int.Parse(parts[2])).ToArray());
    }

    [Fact]
    public void A_file_opened_lazily_reads_its_pixels_until_it_is_disposed()
    {
        using var folder = new TempFolder();
        var image = XisfImage.Create<ushort>(Enumerable.Range(0, 4096).Select(i => (ushort)i).ToArray(), 64, 64);
        var created = new XisfFile();
        created.Images.Add(image);
        created.Save(folder.File("a.xisf"));

        var file = XisfFile.Open(folder.File("a.xisf"));
        Assert.Equal(XisfBlockLocation.Attachment, file.Images[0].DataBlock!.Location);
        Assert.Equal((ushort)4095, file.Images[0].ReadPixels<ushort>()[^1]);
        file.Dispose();
        Assert.Throws<ObjectDisposedException>(() => file.Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public async Task A_seekable_stream_is_opened_lazily_and_a_forward_only_one_is_read_whole()
    {
        var created = new XisfFile();
        created.Images.Add(XisfImage.Create<float>(new float[5000], 100, 50));
        byte[] bytes = Seeds.Save(created);

        using (var stream = new MemoryStream(bytes))
        using (var file = await XisfFile.OpenAsync(stream))
            Assert.Equal(5000, (await file.Images[0].ReadPixelsAsync<float>()).Length);

        using var forward = XisfFile.Read(new ForwardOnlyStream(new MemoryStream(bytes)));
        Assert.Equal(5000, forward.Images[0].ReadPixels<float>().Length);
        using var forwardAsync = await XisfFile.ReadAsync(new ForwardOnlyStream(new MemoryStream(bytes)));
        Assert.Equal(5000, forwardAsync.Images[0].ReadPixels<float>().Length);

        var e = Assert.Throws<XisfLimitExceededException>(() => XisfFile.Read(new ForwardOnlyStream(new MemoryStream(bytes)), new XisfReadOptions { MaxInputBytes = 1000 }));
        Assert.Equal("MaxInputBytes", e.LimitName);
        Assert.Throws<ArgumentException>(() => XisfFile.Open(new ForwardOnlyStream(new MemoryStream(bytes))));
    }

    [Fact]
    public void A_stream_is_read_from_its_current_position()
    {
        var created = new XisfFile();
        created.Images.Add(XisfImage.Create<byte>(new byte[] { 9, 8, 7 }, 3, 1));
        byte[] bytes = Seeds.Save(created, new XisfWriteOptions { MaxInlineBlockSize = 0 });
        var stream = new MemoryStream();
        stream.Write(new byte[100]);
        stream.Write(bytes);
        stream.Position = 100;

        using var file = XisfFile.Open(stream);
        Assert.Equal(new byte[] { 9, 8, 7 }, file.Images[0].ReadPixels<byte>());
    }

    [Fact]
    public void Read_options_that_no_file_could_satisfy_are_refused()
    {
        byte[] bytes = Raw.File(GrayImage);
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Read(bytes, new XisfReadOptions { MaxHeaderSize = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Read(bytes, new XisfReadOptions { MaxBlockSize = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Read(bytes, new XisfReadOptions { MaxPixelCount = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Read(bytes, new XisfReadOptions { MaxInputBytes = -1 }));
    }

    [Fact]
    public void Random_damage_never_escapes_as_another_exception()
    {
        var created = new XisfFile();
        var image = XisfImage.Create<ushort>(Enumerable.Range(0, 3000).Select(i => (ushort)i).ToArray(), 50, 20, 3);
        image.ColorSpace = XisfColorSpace.Rgb;
        image.Properties.Set("A:Vector", new double[] { 1, 2, 3 }).Set("A:Text", "text");
        image.FitsKeywords.Add(new XisfFitsKeyword("OBJECT", "'M42'"));
        created.Images.Add(image);
        byte[] bytes = Seeds.Save(created, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1, MaxInlineBlockSize = 16 });

        var random = new Random(1234);
        for (int round = 0; round < 400; round++)
        {
            byte[] damaged = (byte[])bytes.Clone();
            int changes = random.Next(1, 8);
            for (int i = 0; i < changes; i++)
                damaged[random.Next(damaged.Length)] = (byte)random.Next(256);
            if (round % 5 == 0) damaged = damaged[..random.Next(damaged.Length)];
            try
            {
                using var file = Raw.Read(damaged);
                foreach (var i in file.Images) i.ReadPixels<ushort>();
            }
            catch (Exception e) when (e is XisfException or NotSupportedException or InvalidOperationException)
            {
                // Refused with a precise exception: what is expected. InvalidOperationException: a damaged sampleFormat read as ushort.
            }
        }
    }
}
