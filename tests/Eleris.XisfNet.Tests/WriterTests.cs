using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #7: the monolithic writer, its layout, its metadata and the saves to a path.</summary>
public class WriterTests
{
    private static XisfFile Sample()
    {
        var file = new XisfFile();
        var image = XisfImage.Create<ushort>(Enumerable.Range(0, 30000).Select(i => (ushort)i).ToArray(), 100, 100, 3);
        image.ColorSpace = XisfColorSpace.Rgb;
        image.Id = "main";
        image.FitsKeywords.Add(new XisfFitsKeyword("OBJECT", "'M42'", "target"));
        image.Properties.Set("Observation:Object:Name", "M42").Set("PCL:Noise:Sigmas", new double[] { 1e-4, 2e-4, 3e-4 });
        file.Images.Add(image);
        file.Properties.Set("Processing:Steps", 3);
        file.Metadata.Set("XISF:Title", "Orion");
        return file;
    }

    [Fact]
    public void The_layout_follows_the_specification()
    {
        byte[] bytes = Seeds.Save(Sample(), new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1 });
        Assert.Equal("XISF0100"u8.ToArray(), bytes[..8]);
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8));
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12)));
        string xml = Encoding.UTF8.GetString(bytes, 16, (int)length);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?><!--", xml);
        Assert.EndsWith("</xisf>", xml);

        var root = XDocument.Parse(xml).Root!;
        Assert.Equal(XName.Get("xisf", Raw.Ns), root.Name);
        Assert.Equal("1.0", (string?)root.Attribute("version"));
        var image = root.Element(XName.Get("Image", Raw.Ns))!;
        Assert.Equal("100:100:3", (string?)image.Attribute("geometry"));
        Assert.Equal("UInt16", (string?)image.Attribute("sampleFormat"));
        Assert.Equal("RGB", (string?)image.Attribute("colorSpace"));
        Assert.Null(image.Attribute("pixelStorage"));
        string[] location = ((string)image.Attribute("location")!).Split(':');
        long position = long.Parse(location[1]);
        Assert.Equal(0, position % 4096);
        Assert.Equal(60000, long.Parse(location[2]));
        Assert.Equal(bytes.Length, position + 60000);
        Assert.All(bytes[(16 + (int)length)..(int)position], b => Assert.Equal(0, b));
        Assert.StartsWith("sha-1:", (string?)image.Attribute("checksum"));
        Assert.Equal("Metadata", root.Elements().Last().Name.LocalName);
    }

    [Fact]
    public void The_metadata_says_who_wrote_the_file_and_how()
    {
        var before = DateTimeOffset.UtcNow.AddSeconds(-1);
        using var read = Raw.RoundTrip(Sample(), new XisfWriteOptions { BlockAlignment = 16, MaxInlineBlockSize = 100, CreatorApplication = "Test 1.0" });
        var m = read.Metadata;
        Assert.InRange(m.GetValue<DateTimeOffset>("XISF:CreationTime"), before, DateTimeOffset.UtcNow.AddSeconds(1));
        Assert.Equal("Test 1.0", m.GetValue<string>("XISF:CreatorApplication"));
        Assert.StartsWith("Eleris.XisfNet ", m.GetValue<string>("XISF:CreatorModule"));
        Assert.False(string.IsNullOrEmpty(m.GetValue<string>("XISF:CreatorOS")));
        Assert.Equal(XisfPropertyType.UInt16, m.Find("XISF:BlockAlignmentSize")!.Type);
        Assert.Equal(16, m.GetValue<int>("XISF:BlockAlignmentSize"));
        Assert.Equal(100, m.GetValue<int>("XISF:MaxInlineBlockSize"));
        Assert.Equal("Orion", m.GetValue<string>("XISF:Title"));
        // Section 11.4.1: the name and the version of the program.
        Assert.Matches(@"^Eleris\.XisfNet \d+\.\d+", Raw.RoundTrip(new XisfFile()).Metadata.GetValue<string>("XISF:CreatorApplication"));
        Assert.Contains("11.4.1", Assert.Throws<InvalidOperationException>(() => Seeds.Save(new XisfFile(), new XisfWriteOptions { CreatorApplication = " " })).Message);
    }

    [Fact]
    public void The_checksum_algorithm_is_described_in_the_metadata_of_the_file()
    {
        // Section 11.4.2: XISF:ChecksumAlgorithms is defined when blocks have checksums.
        using var read = Raw.RoundTrip(Sample(), new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
        Assert.Equal("sha-256", read.Metadata.GetValue<string>("XISF:ChecksumAlgorithms"));
        using var none = Raw.RoundTrip(read, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.None });
        Assert.False(none.Metadata.TryGetValue<string>("XISF:ChecksumAlgorithms", out _));
    }

    [Fact]
    public void A_brief_description_longer_than_256_characters_is_refused()
    {
        // Section 11.4.2: it "should not be longer than 256 characters".
        var file = new XisfFile();
        file.Metadata.Set("XISF:BriefDescription", new string('a', 256));
        Seeds.Save(file);
        file.Metadata.Set("XISF:BriefDescription", new string('a', 257));
        Assert.Contains("11.4.2", Assert.Throws<InvalidOperationException>(() => Seeds.Save(file)).Message);
    }

    [Fact]
    public void Every_part_of_a_file_survives_a_round_trip()
    {
        var file = Sample();
        using var read = Raw.RoundTrip(file);
        var image = read.Images[0];
        Assert.Equal("main", image.Id);
        Assert.Equal(file.Images[0].ReadPixels<ushort>(), image.ReadPixels<ushort>());
        Assert.Equal(file.Images[0].FitsKeywords, image.FitsKeywords);
        Assert.Equal("M42", image.Properties.GetValue<string>("Observation:Object:Name"));
        Assert.Equal(new double[] { 1e-4, 2e-4, 3e-4 }, image.Properties.GetValue<double[]>("PCL:Noise:Sigmas"));
        Assert.Equal(3, read.Properties.GetValue<int>("Processing:Steps"));

        // Saved again without a change, the header is the same but for the creation time.
        byte[] first = Seeds.Save(read), second = Seeds.Save(Raw.Read(first));
        static string WithoutTime(byte[] b) => System.Text.RegularExpressions.Regex.Replace(Raw.HeaderOf(b), "CreationTime\" type=\"TimePoint\" value=\"[^\"]*\"", "");
        Assert.Equal(WithoutTime(first), WithoutTime(second));
    }

    [Fact]
    public void Several_images_are_written_each_with_its_block()
    {
        var file = new XisfFile();
        for (int i = 0; i < 5; i++) file.Images.Add(XisfImage.Create<byte>(Enumerable.Repeat((byte)i, 5000).ToArray(), 100, 50));
        using var read = Raw.RoundTrip(file, new XisfWriteOptions { BlockAlignment = 1 });
        Assert.Equal(5, read.Images.Count);
        for (int i = 0; i < 5; i++) Assert.All(read.Images[i].ReadPixels<byte>(), b => Assert.Equal(i, b));
    }

    [Fact]
    public async Task A_file_is_written_to_a_stream_that_cannot_seek_and_asynchronously()
    {
        var file = Sample();
        byte[] reference = Seeds.Save(file);

        var forward = new MemoryStream();
        file.Save(new ForwardOnlyStream(forward));
        Assert.Equal(reference.Length, forward.Length);

        var asynchronous = new MemoryStream();
        await file.SaveAsync(asynchronous, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha3_256 });
        using var read = Raw.Read(asynchronous.ToArray());
        Assert.Equal(file.Images[0].ReadPixels<ushort>(), read.Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public async Task An_opened_file_is_copied_from_its_file_while_written_with_a_checksum()
    {
        using var folder = new TempFolder();
        Sample().Save(folder.File("a.xisf"), new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha512 });
        using var opened = XisfFile.Open(folder.File("a.xisf"));
        opened.Save(folder.File("b.xisf"), new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
        await opened.SaveAsync(folder.File("c.xisf"), new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1 });

        foreach (string name in new[] { "b.xisf", "c.xisf" })
        {
            using var read = XisfFile.Read(folder.File(name));
            Assert.Equal(opened.Images[0].ReadPixels<ushort>(), read.Images[0].ReadPixels<ushort>());
        }
    }

    [Fact]
    public void A_damaged_source_is_not_copied_with_a_new_valid_checksum()
    {
        byte[] bytes = Seeds.Save(Sample(), new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1 });
        using var probe = Raw.Read(bytes);
        bytes[probe.Images[0].DataBlock!.Position + 10] ^= 1;
        using var opened = XisfFile.Open(new MemoryStream(bytes));
        Assert.Throws<XisfChecksumException>(() => Seeds.Save(opened, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 }));
        Assert.Throws<XisfChecksumException>(() => Seeds.Save(opened));
    }

    [Fact]
    public void Saving_to_a_path_replaces_the_file_only_once_it_is_complete()
    {
        using var folder = new TempFolder();
        string path = folder.File("image.xisf");
        File.WriteAllText(path, "old content");
        Sample().Save(path);
        using (var read = XisfFile.Read(path)) Assert.Single(read.Images);
        Assert.Single(Directory.GetFiles(folder.Path));

        // A cancelled save leaves the target as it was, and no temporary file.
        byte[] before = File.ReadAllBytes(path);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Sample().Save(path, cancellationToken: cancel.Token));
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public async Task CreateNew_never_replaces_a_file()
    {
        using var folder = new TempFolder();
        string path = folder.File("new.xisf");
        Sample().Save(path, mode: XisfSaveMode.CreateNew);
        var e = Assert.Throws<XisfFileExistsException>(() => Sample().Save(path, mode: XisfSaveMode.CreateNew));
        Assert.Equal(Path.GetFullPath(path), e.FileName);
        await Assert.ThrowsAsync<XisfFileExistsException>(() => Sample().SaveAsync(path, mode: XisfSaveMode.CreateNew));
        Assert.Single(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public async Task A_file_can_be_saved_over_the_file_it_was_opened_from()
    {
        using var folder = new TempFolder();
        string path = folder.File("self.xisf");
        Sample().Save(path);
        var expected = XisfFile.Read(path).Images[0].ReadPixels<ushort>();

        using (var opened = XisfFile.Open(path))
        {
            opened.Images[0].FitsKeywords.Add(new XisfFitsKeyword("OBSERVER", "'Me'"));
            opened.Save(path);
            Assert.Equal(expected, opened.Images[0].ReadPixels<ushort>());
        }
        using (var opened = await XisfFile.OpenAsync(path))
        {
            await opened.SaveAsync(path);
        }
        using var read = XisfFile.Read(path);
        Assert.Equal(expected, read.Images[0].ReadPixels<ushort>());
        Assert.Contains(read.Images[0].FitsKeywords, k => k.Name == "OBSERVER");
        Assert.Single(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void Text_that_XML_cannot_hold_in_an_attribute_is_refused_with_a_clear_message()
    {
        var file = Sample();
        file.Images[0].FitsKeywords.Add(new XisfFitsKeyword("BAD", "'x'", "\u0001"));
        var e = Assert.Throws<InvalidOperationException>(() => Seeds.Save(file));
        Assert.Contains("XML 1.0", e.Message);
    }

    [Fact]
    public void The_positions_settle_when_the_header_crosses_an_alignment_boundary()
    {
        // Headers of every length around one alignment step: the blocks always start after the header, at a multiple of 64.
        for (int extra = 0; extra < 140; extra++)
        {
            var file = new XisfFile();
            file.Images.Add(XisfImage.Create<byte>(new byte[200], 200, 1));
            file.Properties.Set("A:Pad", new string('x', extra));
            byte[] bytes = Seeds.Save(file, new XisfWriteOptions { BlockAlignment = 64, MaxInlineBlockSize = 0 });
            using var read = Raw.Read(bytes);
            Assert.Equal(0, read.Images[0].DataBlock!.Position % 64);
            Assert.True(read.Images[0].DataBlock!.Position >= 16 + read.HeaderSize);
        }
    }
}
