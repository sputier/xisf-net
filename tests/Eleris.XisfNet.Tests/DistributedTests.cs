using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #15: distributed units, header files (.xish) and data blocks files (.xisb), read and written safely.</summary>
public class DistributedTests
{
    private static readonly ushort[] Samples = Enumerable.Range(0, 6000).Select(i => (ushort)(i * 7)).ToArray();
    private static readonly byte[] SampleBytes = Bytes(Samples);
    private static readonly byte[] Small = [1, 0, 2, 0, 3, 0, 4, 0];

    private static byte[] Bytes(ushort[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++) BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2 * i), samples[i]);
        return bytes;
    }

    private static XisfFile Sample()
    {
        var file = new XisfFile();
        var image = XisfImage.Create<ushort>(Samples, 100, 20, 3);
        image.ColorSpace = XisfColorSpace.Rgb;
        image.Properties.Set("PCL:Noise:Sigmas", Enumerable.Range(0, 1000).Select(i => i * 0.5).ToArray());
        file.Images.Add(image);
        file.Images.Add(XisfImage.Create<float>(Enumerable.Range(0, 10000).Select(i => i / 10000f).ToArray(), 100, 100));
        file.Properties.Set("Processing:Steps", 3);
        return file;
    }

    private static void AssertSample(XisfFile file)
    {
        Assert.Equal(2, file.Images.Count);
        Assert.Equal(Samples, file.Images[0].ReadPixels<ushort>());
        Assert.Equal(Enumerable.Range(0, 1000).Select(i => i * 0.5).ToArray(), file.Images[0].Properties.Get<double[]>("PCL:Noise:Sigmas"));
        Assert.Equal(Enumerable.Range(0, 10000).Select(i => i / 10000f).ToArray(), file.Images[1].ReadPixels<float>());
        Assert.Equal(3, file.Properties.Get<int>("Processing:Steps"));
    }

    /// <summary>A header file: the inside of the xisf element, without attached blocks.</summary>
    private static byte[] Header(string body) => Raw.HeaderFile(body);

    private static string Image(string location, string extra = "") =>
        $"<Image geometry=\"2:2:1\" sampleFormat=\"UInt16\" location=\"{location}\"{extra}/>";

    /// <summary>A data blocks file of one index node: the given elements (a block of null data is a free element), the blocks after them.</summary>
    private static byte[] Xisb(params (ulong Id, byte[]? Data)[] blocks)
    {
        long position = 32 + 40L * blocks.Length;
        var placed = new List<(ulong, long, byte[]?)>();
        foreach (var (id, data) in blocks)
        {
            placed.Add((id, position, data));
            position += data?.Length ?? 0;
        }
        var file = new byte[position];
        "XISB0100"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(16), (uint)blocks.Length);
        for (int i = 0; i < placed.Count; i++)
        {
            var (id, at, data) = placed[i];
            if (data is null) continue;
            Element(file, 32 + 40 * i, id, at, data.Length, 0);
            data.CopyTo(file, at);
        }
        return file;
    }

    private static void Element(byte[] file, int at, ulong id, long position, long length, long uncompressed)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(at), id);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(at + 8), (ulong)position);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(at + 16), (ulong)length);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(at + 24), (ulong)uncompressed);
    }

    private static void Node(byte[] file, int at, uint count, ulong next)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at), count);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(at + 8), next);
    }

    private static ushort[] Pixels(byte[] data) => Enumerable.Range(0, data.Length / 2).Select(i => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2 * i))).ToArray();

    // ---- Writing, and reading back ----

    [Fact]
    public void A_unit_is_written_as_a_header_and_a_data_blocks_file_and_read_back()
    {
        using var folder = new TempFolder();
        string header = folder.File("m42.xish");
        Sample().SaveDistributed(header, new XisfWriteOptions(Checksum: XisfChecksumAlgorithm.Sha256));

        Assert.Equal(new[] { "m42.xisb", "m42.xish" }, Directory.GetFiles(folder.Path).Select(Path.GetFileName).Order().ToArray());
        byte[] xish = File.ReadAllBytes(header);
        // Section 9.3: a header file holds only the XML header, which begins with the XML declaration.
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", Encoding.UTF8.GetString(xish));
        var root = XDocument.Parse(Raw.HeaderOf(xish)).Root!;
        var locations = root.Descendants().Select(e => (string?)e.Attribute("location")).Where(l => l is not null && l.StartsWith("path(")).ToList();
        Assert.Equal(3, locations.Count); // two images and the vector property; the small ones are inline
        Assert.All(locations, l => Assert.Matches(@"^path\(@header_dir/m42\.xisb\):0x[0-9a-f]{16}$", l));
        Assert.Equal(3, locations.Distinct().Count());

        byte[] xisb = File.ReadAllBytes(folder.File("m42.xisb"));
        Assert.Equal("XISB0100"u8.ToArray(), xisb[..8]);
        Assert.Equal(3u, BinaryPrimitives.ReadUInt32LittleEndian(xisb.AsSpan(16)));
        Assert.Equal(0UL, BinaryPrimitives.ReadUInt64LittleEndian(xisb.AsSpan(24)));
        for (int i = 0; i < 3; i++)
            Assert.Equal(0, (long)BinaryPrimitives.ReadUInt64LittleEndian(xisb.AsSpan(32 + 40 * i + 8)) % 4096);

        using (var opened = XisfFile.Open(header))
        {
            AssertSample(opened);
            Assert.Equal(XisfBlockLocation.Path, opened.Images[0].DataBlock!.Location);
            Assert.Equal("@header_dir/m42.xisb", opened.Images[0].DataBlock!.Reference);
            Assert.NotNull(opened.Images[0].DataBlock!.BlockIndexId);
            Assert.Equal(Samples.Where((_, i) => i >= 2000 && i < 4000).ToArray(), opened.Images[0].ReadChannel<ushort>(1));
        }

        // Read keeps nothing open: both files can be deleted right after.
        var read = XisfFile.Read(header);
        File.Delete(folder.File("m42.xisb"));
        File.Delete(header);
        AssertSample(read);
    }

    [Fact]
    public void Disposing_the_file_closes_the_data_blocks_file()
    {
        using var folder = new TempFolder();
        Sample().SaveDistributed(folder.File("a.xish"));
        var opened = XisfFile.Open(folder.File("a.xish"));
        Assert.Equal(Samples, opened.Images[0].ReadPixels<ushort>());
        opened.Dispose();
        File.Delete(folder.File("a.xisb"));
        Assert.Throws<ObjectDisposedException>(() => opened.Images[1].ReadPixels<float>());
    }

    [Fact]
    public async Task A_unit_is_written_and_read_asynchronously()
    {
        using var folder = new TempFolder();
        await Sample().SaveDistributedAsync(folder.File("a.xish"), new XisfWriteOptions(BlockAlignment: 1, MaxInlineBlockSize: 0));
        using (var opened = await XisfFile.OpenAsync(folder.File("a.xish")))
        {
            Assert.Equal(Samples, await opened.Images[0].ReadPixelsAsync<ushort>());
            Assert.Equal(10000, (await opened.Images[1].ReadChannelAsync<float>(0)).Length);
        }
        AssertSample(await XisfFile.ReadAsync(folder.File("a.xish")));
    }

    public static TheoryData<XisfCompressionCodec, bool> Codecs() => new()
    {
        { XisfCompressionCodec.Zlib, false },
        { XisfCompressionCodec.Lz4, true },
        { XisfCompressionCodec.Lz4HC, true },
        { XisfCompressionCodec.Zstd, false },
        { XisfCompressionCodec.Zstd, true },
    };

    [Theory]
    [MemberData(nameof(Codecs))]
    public async Task Compressed_blocks_keep_their_compression_in_the_data_blocks_file(XisfCompressionCodec codec, bool shuffle)
    {
        using var folder = new TempFolder();
        var file = Sample();
        // The second image overrides the compression of the file: stored as it is.
        file.Images[1].Compression = XisfCompression.None;
        // Nothing inline: well compressed, the pixels would fit in the header.
        var options = new XisfWriteOptions(Checksum: XisfChecksumAlgorithm.Sha1, MaxInlineBlockSize: 0, Compression: new XisfCompression(codec, Shuffle: shuffle));
        await file.SaveDistributedAsync(folder.File("z.xish"), options);

        var root = XDocument.Parse(Raw.HeaderOf(File.ReadAllBytes(folder.File("z.xish")))).Root!;
        var images = root.Elements().Where(e => e.Name.LocalName == "Image").ToList();
        string name = (string?)images[0].Attribute("compression") ?? "";
        Assert.StartsWith(name.Split(':')[0] + ":12000", name);
        Assert.Equal(shuffle, name.Split(':')[0].EndsWith("+sh", StringComparison.Ordinal));
        Assert.StartsWith("path(@header_dir/z.xisb):", (string?)images[0].Attribute("location"));
        Assert.Null(images[1].Attribute("compression"));
        Assert.StartsWith("path(@header_dir/z.xisb):", (string?)images[1].Attribute("location"));

        byte[] xisb = File.ReadAllBytes(folder.File("z.xisb"));
        int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(xisb.AsSpan(16));
        var uncompressed = Enumerable.Range(0, count).Select(i => (long)BinaryPrimitives.ReadUInt64LittleEndian(xisb.AsSpan(32 + 40 * i + 24))).ToList();
        Assert.Contains(12000L, uncompressed);
        Assert.Contains(0L, uncompressed);

        using (var opened = XisfFile.Open(folder.File("z.xish")))
        {
            AssertSample(opened);
            Assert.Equal(name.Split(':')[0], opened.Metadata.Get<string>("XISF:CompressionCodecs"));
        }
        AssertSample(await XisfFile.ReadAsync(folder.File("z.xish")));
    }

    [Fact]
    public void A_unit_can_be_saved_over_itself()
    {
        using var folder = new TempFolder();
        Sample().SaveDistributed(folder.File("a.xish"));
        using var opened = XisfFile.Open(folder.File("a.xish"));
        opened.Properties.Set("Processing:Steps", 4);
        opened.SaveDistributed(folder.File("a.xish"));
        using var again = XisfFile.Open(folder.File("a.xish"));
        Assert.Equal(4, again.Properties.Get<int>("Processing:Steps"));
        Assert.Equal(Samples, again.Images[0].ReadPixels<ushort>());
        Assert.Equal(2, Directory.GetFiles(folder.Path).Length);
    }

    [Fact]
    public void A_distributed_unit_is_saved_as_a_monolithic_file_and_back()
    {
        using var folder = new TempFolder();
        Sample().SaveDistributed(folder.File("a.xish"));
        using (var opened = XisfFile.Open(folder.File("a.xish"))) opened.Save(folder.File("a.xisf"));
        using (var monolithic = XisfFile.Open(folder.File("a.xisf")))
        {
            AssertSample(monolithic);
            Assert.Equal(XisfBlockLocation.Attachment, monolithic.Images[0].DataBlock!.Location);
            monolithic.SaveDistributed(folder.File("b.xish"));
        }
        using var back = XisfFile.Open(folder.File("b.xish"));
        AssertSample(back);
    }

    [Fact]
    public async Task CreateNew_refuses_when_either_file_exists_and_leaves_nothing_behind()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("a.xisb"), "mine");
        Assert.Throws<XisfFileExistsException>(() => Sample().SaveDistributed(folder.File("a.xish"), mode: XisfSaveMode.CreateNew));
        File.WriteAllText(folder.File("b.xish"), "mine");
        await Assert.ThrowsAsync<XisfFileExistsException>(() => Sample().SaveDistributedAsync(folder.File("b.xish"), mode: XisfSaveMode.CreateNew));
        Assert.Equal(new[] { "a.xisb", "b.xish" }, Directory.GetFiles(folder.Path).Select(Path.GetFileName).Order().ToArray());
        Assert.Equal("mine", File.ReadAllText(folder.File("a.xisb")));

        Sample().SaveDistributed(folder.File("c.xish"), mode: XisfSaveMode.CreateNew);
        AssertSample(XisfFile.Read(folder.File("c.xish")));
    }

    [Fact]
    public void A_header_path_with_the_extension_of_the_data_blocks_file_is_refused()
    {
        using var folder = new TempFolder();
        Assert.Throws<ArgumentException>(() => Sample().SaveDistributed(folder.File("a.xisb")));
    }

    [Fact]
    public async Task A_cancelled_save_leaves_the_previous_unit_and_no_temporary_file()
    {
        using var folder = new TempFolder();
        Sample().SaveDistributed(folder.File("a.xish"));
        byte[] header = File.ReadAllBytes(folder.File("a.xish")), blocks = File.ReadAllBytes(folder.File("a.xisb"));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Sample().SaveDistributedAsync(folder.File("a.xish"), cancellationToken: cancelled.Token));
        Assert.Throws<OperationCanceledException>(() => Sample().SaveDistributed(folder.File("a.xish"), cancellationToken: cancelled.Token));
        Assert.Equal(2, Directory.GetFiles(folder.Path).Length);
        Assert.Equal(header, File.ReadAllBytes(folder.File("a.xish")));
        Assert.Equal(blocks, File.ReadAllBytes(folder.File("a.xisb")));
    }

    // ---- Every location form ----

    [Fact]
    public void Every_path_form_is_read()
    {
        using var folder = new TempFolder();
        Directory.CreateDirectory(folder.File("sub"));
        File.WriteAllBytes(folder.File("raw.bin"), Small);
        File.WriteAllBytes(folder.File(Path.Combine("sub", "raw.bin")), Small);
        File.WriteAllBytes(folder.File("data.xisb"), Xisb((0x1f, Small), (0, null), (0xabcdef0123, Small)));
        string absolute = new XText(folder.File("raw.bin")).ToString();
        File.WriteAllBytes(folder.File("u.xish"), Header(
            Image("path(@header_dir/raw.bin)") + Image("path(raw.bin)") + Image("path(sub/raw.bin)") + Image(@"path(@header_dir\sub\raw.bin)")
            + Image($"path({absolute})") + Image("path(@header_dir/data.xisb):0x1f") + Image("path(@header_dir/data.xisb):31")
            + Image("path(data.xisb):ABCDEF0123")));

        using var file = XisfFile.Open(folder.File("u.xish"));
        Assert.Equal(8, file.Images.Count);
        foreach (var image in file.Images) Assert.Equal(new ushort[] { 1, 2, 3, 4 }, image.ReadPixels<ushort>());
        Assert.Null(file.Images[0].DataBlock!.BlockIndexId);
        Assert.Equal(0x1fUL, file.Images[5].DataBlock!.BlockIndexId);
        Assert.Equal("path(@header_dir/data.xisb):0x1f", file.Images[5].DataBlock!.ToString());
        Assert.Equal(0x1fUL, file.Images[6].DataBlock!.BlockIndexId);
        Assert.Equal(0xabcdef0123UL, file.Images[7].DataBlock!.BlockIndexId);
    }

    [Fact]
    public void An_index_id_without_prefix_written_by_earlier_versions_is_still_found()
    {
        // Earlier versions of the library wrote the id in hexadecimal without 0x. Section 10.3 reads such an id as a decimal number: the
        // decimal id is looked up first, the hexadecimal reading when it is not in the index.
        using var folder = new TempFolder();
        byte[] other = [9, 0, 9, 0, 9, 0, 9, 0];
        File.WriteAllBytes(folder.File("old.xisb"), Xisb((0x10, Small), (0xab12, Small)));
        File.WriteAllBytes(folder.File("both.xisb"), Xisb((10, other), (0x10, Small)));
        string images = Image("path(@header_dir/old.xisb):10") + Image("path(@header_dir/old.xisb):ab12") + Image("path(@header_dir/both.xisb):10");
        const string ours = "<Metadata><Property id=\"XISF:CreatorModule\" type=\"String\">Eleris.XisfNet 0.1.0</Property></Metadata>";
        File.WriteAllBytes(folder.File("u.xish"), Header(images + ours));
        var file = XisfFile.Read(folder.File("u.xish"));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[0].ReadPixels<ushort>());
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[1].ReadPixels<ushort>());
        Assert.Equal(new ushort[] { 9, 9, 9, 9 }, file.Images[2].ReadPixels<ushort>());

        // Written by another program: 10 is the decimal id of section 10.3, and nothing else; absent from the index, it is an error.
        File.WriteAllBytes(folder.File("u.xish"), Header(Image("path(@header_dir/old.xisb):10")));
        using var foreign = XisfFile.Open(folder.File("u.xish"));
        Assert.Contains("no element with the id a", Assert.Throws<XisfException>(() => foreign.Images[0].ReadPixels<ushort>()).Message);
    }

    [Theory]
    [InlineData("0x")]
    [InlineData("0b1f")]
    [InlineData("0o9")]
    [InlineData("0x10000000000000000")]
    [InlineData("10000000000000000f")]
    [InlineData("18446744073709551616")]
    public void Malformed_index_ids_are_refused(string id)
    {
        var e = Assert.Throws<XisfException>(() => XisfFile.Read(new MemoryStream(Header(Image($"path(@header_dir/d.xisb):{id}")))));
        Assert.Contains("index id", e.Message);
    }

    [Fact]
    public void A_block_of_id_0_is_found_and_a_free_element_is_skipped_whatever_it_holds()
    {
        // Section 9.4: position 0 marks a free element; an id of 0 is an ordinary id.
        var xisb = new byte[300];
        "XISB0100"u8.CopyTo(xisb);
        Node(xisb, 16, 2, 0);
        Element(xisb, 32, 0, 200, Small.Length, 0);
        Element(xisb, 72, 5, 0, 77, 99);
        Small.CopyTo(xisb, 200);
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("d.xisb"), xisb);
        File.WriteAllBytes(folder.File("u.xish"), Header(Image("path(@header_dir/d.xisb):0x0") + Image("path(@header_dir/d.xisb):5")));
        using var file = XisfFile.Open(folder.File("u.xish"));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[0].ReadPixels<ushort>());
        Assert.Contains("no element with the id 5", Assert.Throws<XisfException>(() => file.Images[1].ReadPixels<ushort>()).Message);
    }

    [Fact]
    public void A_header_file_may_start_with_a_byte_order_mark_and_is_bounded_by_MaxHeaderSize()
    {
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("d.xisb"), Xisb((1, Small)));
        byte[] header = Header(Image("path(@header_dir/d.xisb):1"));
        File.WriteAllBytes(folder.File("u.xish"), [0xEF, 0xBB, 0xBF, .. header]);
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, XisfFile.Read(folder.File("u.xish")).Images[0].ReadPixels<ushort>());

        File.WriteAllBytes(folder.File("u.xish"), header);
        Assert.Single(XisfFile.Read(folder.File("u.xish"), new XisfReadOptions { MaxHeaderSize = header.Length }).Images);
        var e = Assert.Throws<XisfLimitExceededException>(() => XisfFile.Read(folder.File("u.xish"), new XisfReadOptions { MaxHeaderSize = header.Length - 1 }));
        Assert.Equal("MaxHeaderSize", e.LimitName);
    }

    [Fact]
    public void A_header_file_with_the_preamble_of_earlier_versions_is_read()
    {
        // Earlier versions of the library wrote a header file with the 16 bytes of a monolithic file before the XML (section 9.3 has none).
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("d.xisb"), Xisb((0x1f, Small)));
        File.WriteAllBytes(folder.File("u.xish"), Raw.File(Image("path(@header_dir/d.xisb):1f")));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, XisfFile.Read(folder.File("u.xish")).Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void A_header_file_cannot_have_attached_blocks()
    {
        // Section 10.1: attached blocks do not occur in a distributed unit.
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("u.xish"), Header(Image("attachment:0:8")));
        var e = Assert.Throws<XisfException>(() => XisfFile.Read(folder.File("u.xish")));
        Assert.Contains("header file cannot have attached blocks", e.Message);
    }

    [Fact]
    public void A_block_index_of_several_nodes_is_followed()
    {
        // Node 1 at 16: one free element, then next = node 2 at 200; node 2: the block 7.
        var xisb = new byte[300];
        "XISB0100"u8.CopyTo(xisb);
        Node(xisb, 16, 1, 200);
        Node(xisb, 200, 1, 0);
        Element(xisb, 216, 7, 100, Small.Length, 0);
        Small.CopyTo(xisb, 100);
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("d.xisb"), xisb);
        File.WriteAllBytes(folder.File("u.xish"), Header(Image("path(@header_dir/d.xisb):7")));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, XisfFile.Read(folder.File("u.xish")).Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void Properties_and_checksums_work_in_external_blocks()
    {
        using var folder = new TempFolder();
        byte[] text = Encoding.UTF8.GetBytes("Orion Nebula");
        File.WriteAllBytes(folder.File("d.xisb"), Xisb((1, text), (2, Small)));
        string sha1 = Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(Small));
        File.WriteAllBytes(folder.File("u.xish"), Header(
            "<Property id=\"Observation:Object:Name\" type=\"String\" location=\"path(@header_dir/d.xisb):1\"/>"
            + Image("path(@header_dir/d.xisb):2", $" checksum=\"sha-1:{sha1}\"")
            + Image("path(@header_dir/d.xisb):2", " checksum=\"sha-1:0000000000000000000000000000000000000000\"")));
        using var file = XisfFile.Open(folder.File("u.xish"));
        Assert.Equal("Orion Nebula", file.Properties.Get<string>("Observation:Object:Name"));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[0].ReadPixels<ushort>());
        Assert.Throws<XisfChecksumException>(() => file.Images[1].ReadPixels<ushort>());
    }

    [Fact]
    public void Compressed_external_blocks_are_decompressed_and_their_sizes_checked()
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true)) zlib.Write(Small);
        byte[] compressed = output.ToArray();
        var xisb = Xisb((1, compressed), (2, compressed));
        BinaryPrimitives.WriteUInt64LittleEndian(xisb.AsSpan(32 + 24), 8);   // block 1: uncompressed length 8, as the header says
        BinaryPrimitives.WriteUInt64LittleEndian(xisb.AsSpan(72 + 24), 9);   // block 2: 9, the header says 8
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("d.xisb"), xisb);
        File.WriteAllBytes(folder.File("u.xish"), Header(
            Image("path(@header_dir/d.xisb):1", " compression=\"zlib:8\"") + Image("path(@header_dir/d.xisb):2", " compression=\"zlib:8\"")));
        using var file = XisfFile.Open(folder.File("u.xish"));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[0].ReadPixels<ushort>());
        Assert.Contains("decompresses to 9", Assert.Throws<XisfException>(() => file.Images[1].ReadPixels<ushort>()).Message);
    }

    [Fact]
    public void An_external_block_of_the_wrong_size_for_its_image_is_refused()
    {
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("raw.bin"), new byte[7]);
        File.WriteAllBytes(folder.File("u.xish"), Header(Image("path(raw.bin)")));
        using var file = XisfFile.Open(folder.File("u.xish"));
        Assert.Contains("need 8 bytes", Assert.Throws<XisfException>(() => file.Images[0].ReadPixels<ushort>()).Message);
    }

    [Theory]
    [InlineData("path(raw.bin):xyz")]
    [InlineData("path(raw.bin):123456789012345678901")]
    [InlineData("path(raw.bin):0x10000000000000000")]
    [InlineData("path(raw.bin):-1")]
    [InlineData("path(raw.bin):")]
    [InlineData("path(raw.bin)x")]
    [InlineData("path(raw.bin")]
    public void A_malformed_external_location_is_refused(string location)
    {
        Assert.Throws<XisfException>(() => Raw.Read(Header(Image(location))));
    }

    // ---- url(...) ----

    /// <summary>A resource given by a resolver: seekable or not, and whether it was disposed.</summary>
    private sealed class ResourceStream(byte[] bytes, bool seekable) : MemoryStream(bytes, writable: false)
    {
        public override bool CanSeek => seekable;
        public bool Disposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class Resolver(Dictionary<string, byte[]> resources, bool seekable = true)
    {
        public List<Uri> Asked { get; } = [];
        public List<ResourceStream> Given { get; } = [];

        public ValueTask<Stream> Resolve(Uri uri, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Asked.Add(uri);
            var stream = new ResourceStream(resources[uri.AbsoluteUri], seekable);
            Given.Add(stream);
            return ValueTask.FromResult<Stream>(stream);
        }
    }

    private static readonly byte[] UrlUnit = Header(
        Image("url(https://example.com/data/d.xisb):2") + Image("url(https://example.com/raw.bin)") + Image("url(https://example.com/data/d.xisb):1"));

    private static Dictionary<string, byte[]> UrlResources() => new()
    {
        ["https://example.com/data/d.xisb"] = Xisb((1, Small), (2, [9, 0, 8, 0, 7, 0, 6, 0])),
        ["https://example.com/raw.bin"] = Small,
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_URL_is_fetched_only_through_the_resolver_and_once(bool seekable)
    {
        var resolver = new Resolver(UrlResources(), seekable);
        var file = XisfFile.Open(new MemoryStream(UrlUnit), new XisfReadOptions { UrlResolver = resolver.Resolve });
        Assert.Equal(new ushort[] { 9, 8, 7, 6 }, file.Images[0].ReadPixels<ushort>());
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[1].ReadPixels<ushort>());
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[2].ReadPixels<ushort>());
        Assert.Equal(2, resolver.Asked.Count);
        // A stream that can seek is kept and read in place until the file is disposed; one that cannot is copied, then disposed.
        Assert.All(resolver.Given, s => Assert.Equal(!seekable, s.Disposed));
        file.Dispose();
        Assert.All(resolver.Given, s => Assert.True(s.Disposed));
    }

    [Fact]
    public void Without_a_resolver_a_URL_block_is_unavailable_with_a_clear_message()
    {
        using var file = XisfFile.Open(new MemoryStream(UrlUnit));
        var e = Assert.Throws<XisfExternalBlockException>(() => file.Images[0].ReadPixels<ushort>());
        Assert.Equal("https://example.com/data/d.xisb", e.Reference);
        Assert.Contains("UrlResolver", e.Message);
        Assert.Throws<XisfExternalBlockException>(() => Raw.Read(UrlUnit));
    }

    [Theory]
    [InlineData("url(file:///etc/passwd)")]
    [InlineData(@"url(\\server\share\d.xisb)")]
    [InlineData("url(data/d.xisb)")]
    [InlineData("url()")]
    public void File_and_relative_URLs_are_refused_without_calling_the_resolver(string location)
    {
        var resolver = new Resolver(new Dictionary<string, byte[]>());
        using var file = XisfFile.Open(new MemoryStream(Header(Image(location))), new XisfReadOptions { UrlResolver = resolver.Resolve });
        Assert.Throws<XisfExternalBlockException>(() => file.Images[0].ReadPixels<ushort>());
        Assert.Empty(resolver.Asked);
    }

    [Fact]
    public void A_failing_resolver_is_reported_with_its_reference()
    {
        var failing = new XisfReadOptions { UrlResolver = (_, _) => throw new HttpRequestException("404") };
        using (var file = XisfFile.Open(new MemoryStream(UrlUnit), failing))
        {
            var e = Assert.Throws<XisfExternalBlockException>(() => file.Images[1].ReadPixels<ushort>());
            Assert.IsType<HttpRequestException>(e.InnerException);
            Assert.Equal("https://example.com/raw.bin", e.Reference);
        }
        using (var file = XisfFile.Open(new MemoryStream(UrlUnit), new XisfReadOptions { UrlResolver = (_, _) => ValueTask.FromResult<Stream>(null!) }))
            Assert.Throws<XisfExternalBlockException>(() => file.Images[1].ReadPixels<ushort>());
    }

    [Fact]
    public void A_URL_resource_that_cannot_seek_is_bound_by_MaxInputBytes()
    {
        var resolver = new Resolver(new Dictionary<string, byte[]> { ["https://example.com/raw.bin"] = new byte[5000] }, seekable: false);
        using var file = XisfFile.Open(new MemoryStream(Header(Image("url(https://example.com/raw.bin)"))),
            new XisfReadOptions(MaxInputBytes: 1000) { UrlResolver = resolver.Resolve });
        Assert.Equal("MaxInputBytes", Assert.Throws<XisfLimitExceededException>(() => file.Images[0].ReadPixels<ushort>()).LimitName);
    }

    [Fact]
    public async Task A_URL_is_resolved_asynchronously_and_the_token_reaches_the_resolver()
    {
        var resources = UrlResources();
        CancellationToken seen = default;
        var options = new XisfReadOptions
        {
            UrlResolver = async (uri, token) =>
            {
                seen = token;
                await Task.Yield();
                token.ThrowIfCancellationRequested();
                return new MemoryStream(resources[uri.AbsoluteUri]);
            },
        };
        using var source = new CancellationTokenSource();
        using (var file = await XisfFile.OpenAsync(new MemoryStream(UrlUnit), options))
        {
            Assert.Equal(new ushort[] { 9, 8, 7, 6 }, await file.Images[0].ReadPixelsAsync<ushort>(cancellationToken: source.Token));
            Assert.Equal(source.Token, seen);
            source.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => file.Images[1].ReadPixelsAsync<ushort>(cancellationToken: source.Token));
            // Synchronous reads wait for the asynchronous resolver.
            Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[1].ReadPixels<ushort>());
        }
        var read = await XisfFile.ReadAsync(new MemoryStream(UrlUnit), options);
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, read.Images[2].ReadPixels<ushort>());
    }

    // ---- Missing and corrupt data blocks files ----

    [Fact]
    public void A_missing_data_blocks_file_makes_its_blocks_unavailable_not_the_header()
    {
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("u.xish"), Header(Image("path(@header_dir/gone.xisb):1") + "<Property id=\"A\" type=\"Int32\" value=\"5\"/>"));
        using var file = XisfFile.Open(folder.File("u.xish"));
        Assert.Equal(5, file.Properties.Get<int>("A"));
        var e = Assert.Throws<XisfExternalBlockException>(() => file.Images[0].ReadPixels<ushort>());
        Assert.IsType<FileNotFoundException>(e.InnerException);
        Assert.Equal("@header_dir/gone.xisb", e.Reference);
        Assert.Throws<XisfExternalBlockException>(() => XisfFile.Read(folder.File("u.xish")));
    }

    public static TheoryData<string, byte[]> CorruptIndexes()
    {
        var data = new TheoryData<string, byte[]>();
        byte[] Make(int length, Action<byte[]> fill)
        {
            var b = new byte[length];
            "XISB0100"u8.CopyTo(b);
            fill(b);
            return b;
        }
        data.Add("signature", Make(100, b => b[3] = (byte)'X'));
        data.Add("too short", Make(20, _ => { }));
        data.Add("loops", Make(200, b => { Node(b, 16, 1, 100); Node(b, 100, 0, 16); }));
        data.Add("loops", Make(200, b => Node(b, 16, 0, 16)));
        data.Add("outside the file", Make(200, b => Node(b, 16, 0, 190)));
        data.Add("outside the file", Make(200, b => Node(b, 16, 0, 8)));
        data.Add("outside the file", Make(200, b => Node(b, 16, 0, ulong.MaxValue)));
        data.Add("truncated", Make(200, b => Node(b, 16, 5, 0)));
        data.Add("truncated", Make(200, b => Node(b, 16, uint.MaxValue, 0)));
        data.Add("beyond the end", Make(200, b => { Node(b, 16, 1, 0); Element(b, 32, 1, 150, 51, 0); }));
        data.Add("beyond the end", Make(200, b => { Node(b, 16, 1, 0); Element(b, 32, 1, long.MaxValue, long.MaxValue, 0); }));
        data.Add("beyond the end", Make(200, b => { Node(b, 16, 1, 0); BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(40), 8); BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(48), ulong.MaxValue); BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(56), 8); BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(32), 1); }));
        // Section 9.4: an element at position 0 is free, whatever its id: it describes no block.
        data.Add("no element with the id", Make(200, b => { Node(b, 16, 1, 0); Element(b, 32, 1, 0, 0, 0); }));
        data.Add("inside the file header", Make(200, b => { Node(b, 16, 1, 0); Element(b, 32, 1, 4, 8, 0); }));
        data.Add("no element with the id", Make(200, b => { Node(b, 16, 1, 0); Element(b, 32, 2, 100, 8, 0); }));
        data.Add("several elements", Make(200, b => { Node(b, 16, 2, 0); Element(b, 32, 1, 100, 8, 0); Element(b, 72, 1, 120, 8, 0); }));
        return data;
    }

    [Theory]
    [MemberData(nameof(CorruptIndexes))]
    public void A_corrupt_block_index_is_refused_precisely(string message, byte[] xisb)
    {
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("d.xisb"), xisb);
        File.WriteAllBytes(folder.File("u.xish"), Header(Image("path(d.xisb):1")));
        using var file = XisfFile.Open(folder.File("u.xish"));
        var e = Assert.ThrowsAny<XisfException>(() => file.Images[0].ReadPixels<ushort>());
        Assert.IsNotType<XisfExternalBlockException>(e);
        Assert.Contains(message, e.Message);
    }

    [Fact]
    public void The_size_of_a_block_index_is_bounded()
    {
        var xisb = Xisb([.. Enumerable.Range(1, 100).Select(i => ((ulong)i, (byte[]?)Small))]);
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("d.xisb"), xisb);
        File.WriteAllBytes(folder.File("u.xish"), Header(Image("path(d.xisb):1")));
        Assert.Single(XisfFile.Read(folder.File("u.xish")).Images);
        var e = Assert.Throws<XisfLimitExceededException>(() => XisfFile.Read(folder.File("u.xish"), new XisfReadOptions { MaxBlockIndexElements = 99 }));
        Assert.Equal("MaxBlockIndexElements", e.LimitName);
        Assert.Throws<ArgumentOutOfRangeException>(() => XisfFile.Read(folder.File("u.xish"), new XisfReadOptions { MaxBlockIndexElements = 0 }));
    }

    [Fact]
    public void External_blocks_count_in_the_memory_limits()
    {
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("d.xisb"), Xisb((1, new byte[3000]), (2, new byte[3000])));
        File.WriteAllBytes(folder.File("u.xish"), Header(
            "<Property id=\"A\" type=\"UI8Vector\" length=\"3000\" location=\"path(d.xisb):1\"/>"
            + "<Property id=\"B\" type=\"UI8Vector\" length=\"3000\" location=\"path(d.xisb):2\"/>"));
        Assert.Equal("MaxTotalDecodedBytes",
            Assert.Throws<XisfLimitExceededException>(() => XisfFile.Open(folder.File("u.xish"), new XisfReadOptions(MaxTotalDecodedBytes: 5000))).LimitName);
        Assert.Equal("MaxBlockSize",
            Assert.Throws<XisfLimitExceededException>(() => XisfFile.Open(folder.File("u.xish"), new XisfReadOptions(MaxBlockSize: 2000))).LimitName);
    }

    // ---- Paths that leave the directory of the header ----

    public static TheoryData<string> Escapes()
    {
        var data = new TheoryData<string>
        {
            "../outside.bin",
            "@header_dir/../outside.bin",
            "sub/../../outside.bin",
            "@header_dir/sub/../../outside.bin",
            @"..\outside.bin",
            "@header_dirx/raw.bin",
            "@header_dir",
            "@header_dir/",
            "",
            @"\\.\C:\outside.bin",
            @"\\?\C:\outside.bin",
            "//./C:/outside.bin",
            @"\??\C:\outside.bin",
        };
        if (OperatingSystem.IsWindows())
        {
            data.Add(@"\\server\share\outside.bin");
            data.Add("//server/share/outside.bin");
            data.Add("CON");
            data.Add("sub/NUL.xisb");
            data.Add("com1.bin");
            data.Add("raw.bin:stream");
            data.Add("C:outside.bin");
            data.Add(@"\outside.bin");
        }
        else
        {
            data.Add("/etc/passwd");
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Escapes))]
    public void A_path_that_leaves_the_directory_of_the_header_is_refused(string reference)
    {
        using var outer = new TempFolder();
        string headerDirectory = Path.Combine(outer.Path, "unit");
        Directory.CreateDirectory(Path.Combine(headerDirectory, "sub"));
        File.WriteAllBytes(Path.Combine(outer.Path, "outside.bin"), Small);
        File.WriteAllBytes(Path.Combine(headerDirectory, "raw.bin"), Small);
        string header = Path.Combine(headerDirectory, "u.xish");
        File.WriteAllBytes(header, Header(Image($"path({new XText(reference)})")));

        using var file = XisfFile.Open(header);
        var e = Assert.Throws<XisfExternalBlockException>(() => file.Images[0].ReadPixels<ushort>());
        Assert.Contains("refused", e.Message);
    }

    [Fact]
    public void An_absolute_path_outside_is_refused_unless_its_directory_is_allowed()
    {
        using var outer = new TempFolder();
        using var other = new TempFolder();
        File.WriteAllBytes(other.File("raw.bin"), Small);
        File.WriteAllBytes(outer.File("u.xish"), Header(Image($"path({new XText(other.File("raw.bin"))})") + Image("path(../" + Path.GetFileName(other.Path) + "/raw.bin)")));

        using (var file = XisfFile.Open(outer.File("u.xish")))
        {
            Assert.Throws<XisfExternalBlockException>(() => file.Images[0].ReadPixels<ushort>());
            Assert.Throws<XisfExternalBlockException>(() => file.Images[1].ReadPixels<ushort>());
        }
        var allowed = new XisfReadOptions { AllowedBlockDirectories = [other.Path] };
        using (var file = XisfFile.Open(outer.File("u.xish"), allowed))
        {
            Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[0].ReadPixels<ushort>());
            Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[1].ReadPixels<ushort>());
        }

        // From a stream, the header has no directory: only an allowed directory can be read.
        byte[] bytes = File.ReadAllBytes(outer.File("u.xish"));
        using (var file = XisfFile.Open(new MemoryStream(bytes), allowed))
            Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[0].ReadPixels<ushort>());
        using (var file = XisfFile.Open(new MemoryStream(bytes)))
            Assert.Throws<XisfExternalBlockException>(() => file.Images[0].ReadPixels<ushort>());

        Assert.Throws<ArgumentException>(() => XisfFile.Open(outer.File("u.xish"), new XisfReadOptions { AllowedBlockDirectories = ["relative/dir"] }));
    }

    [Fact]
    public void A_link_inside_the_directory_that_leads_out_of_it_is_refused()
    {
        using var outer = new TempFolder();
        string unit = Path.Combine(outer.Path, "unit"), secret = Path.Combine(outer.Path, "secret");
        Directory.CreateDirectory(unit);
        Directory.CreateDirectory(secret);
        File.WriteAllBytes(Path.Combine(secret, "raw.bin"), Small);
        File.WriteAllBytes(Path.Combine(unit, "inside.bin"), Small);
        if (!TryLink(Path.Combine(unit, "link"), secret))
        {
            // Only Windows may refuse both symbolic links and junctions; elsewhere a link must be possible, or the test proves nothing.
            Assert.True(OperatingSystem.IsWindows(), "A symbolic link could not be created.");
            return;
        }
        File.WriteAllBytes(Path.Combine(unit, "u.xish"), Header(Image("path(link/raw.bin)")));

        using (var file = XisfFile.Open(Path.Combine(unit, "u.xish")))
            Assert.Contains("link", Assert.Throws<XisfExternalBlockException>(() => file.Images[0].ReadPixels<ushort>()).Message);
        using (var file = XisfFile.Open(Path.Combine(unit, "u.xish"), new XisfReadOptions { AllowedBlockDirectories = [secret] }))
            Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[0].ReadPixels<ushort>());

        // A link that stays inside is followed.
        if (!TryLink(Path.Combine(unit, "same"), unit)) return;
        File.WriteAllBytes(Path.Combine(unit, "v.xish"), Header(Image("path(same/inside.bin)")));
        using var inside = XisfFile.Open(Path.Combine(unit, "v.xish"));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, inside.Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void A_link_to_a_file_outside_is_refused_and_a_dangling_link_is_unavailable()
    {
        using var outer = new TempFolder();
        string unit = Path.Combine(outer.Path, "unit");
        Directory.CreateDirectory(unit);
        File.WriteAllBytes(Path.Combine(outer.Path, "secret.bin"), Small);
        try
        {
            File.CreateSymbolicLink(Path.Combine(unit, "file.bin"), Path.Combine(outer.Path, "secret.bin"));
            File.CreateSymbolicLink(Path.Combine(unit, "dangling.bin"), Path.Combine(unit, "nothing.bin"));
        }
        catch (Exception e) when (OperatingSystem.IsWindows() && e is IOException or UnauthorizedAccessException)
        {
            return; // file symbolic links need a privilege on Windows; directory links are tested with junctions above
        }
        File.WriteAllBytes(Path.Combine(unit, "u.xish"), Header(Image("path(file.bin)") + Image("path(dangling.bin)")));
        using var file = XisfFile.Open(Path.Combine(unit, "u.xish"));
        Assert.Contains("link", Assert.Throws<XisfExternalBlockException>(() => file.Images[0].ReadPixels<ushort>()).Message);
        Assert.Throws<XisfExternalBlockException>(() => file.Images[1].ReadPixels<ushort>());
    }

    [Fact]
    public void A_path_the_system_cannot_handle_is_refused_and_does_not_prevent_a_save()
    {
        using var folder = new TempFolder();
        string longName = new('a', 300);
        File.WriteAllBytes(folder.File("u.xish"), Header(
            Image($"path({new string('a', 5000)})") + Image($"path({longName}/{longName}/{longName}.bin)") + Image("inline:hex", ">0100020003000400</Image><X")
                .Replace("/><X", "/>")));
        using var file = XisfFile.Open(folder.File("u.xish"));
        var tooLong = Assert.Throws<XisfExternalBlockException>(() => file.Images[0].ReadPixels<ushort>());
        Assert.Contains("longer than 4096", tooLong.Message);
        Assert.True(tooLong.Message.Length < 600, "The message holds the whole reference.");
        Assert.Equal(5000, tooLong.Reference.Length);
        Assert.Throws<XisfExternalBlockException>(() => file.Images[1].ReadPixels<ushort>());
        // A save checks whether the references point to its target: an unusable one is skipped, not thrown.
        file.Images.RemoveAt(0);
        file.Images.RemoveAt(0);
        file.Save(folder.File("copy.xisf"));
        Assert.Single(XisfFile.Read(folder.File("copy.xisf")).Images);
    }

    [Fact]
    public void The_number_of_external_files_open_at_once_is_bounded()
    {
        using var folder = new TempFolder();
        var body = new StringBuilder();
        for (int i = 0; i < 5; i++)
        {
            File.WriteAllBytes(folder.File($"img{i}.bin"), Small);
            body.Append(Image($"path(img{i}.bin)"));
        }
        File.WriteAllBytes(folder.File("u.xish"), Header(body.ToString()));
        var options = new XisfReadOptions { MaxExternalResources = 3 };
        using (var file = XisfFile.Open(folder.File("u.xish"), options))
        {
            for (int i = 0; i < 3; i++) file.Images[i].ReadPixels<ushort>();
            Assert.Equal("MaxExternalResources", Assert.Throws<XisfLimitExceededException>(() => file.Images[3].ReadPixels<ushort>()).LimitName);
        }
        // Read closes each file once its block is loaded.
        Assert.Equal(5, XisfFile.Read(folder.File("u.xish"), options).Images.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => XisfFile.Read(folder.File("u.xish"), new XisfReadOptions { MaxExternalResources = 0 }));

        if (OperatingSystem.IsWindows())
        {
            // The same file written with two cases is opened once.
            File.WriteAllBytes(folder.File("v.xish"), Header(Image("path(img0.bin)") + Image("path(IMG0.BIN)")));
            using var file = XisfFile.Open(folder.File("v.xish"), new XisfReadOptions { MaxExternalResources = 1 });
            Assert.Equal(file.Images[0].ReadPixels<ushort>(), file.Images[1].ReadPixels<ushort>());
        }
    }

    [Fact]
    public async Task Images_of_a_unit_are_read_from_several_threads()
    {
        using var folder = new TempFolder();
        Sample().SaveDistributed(folder.File("a.xish"));
        using var file = XisfFile.Open(folder.File("a.xish"));
        var reads = Enumerable.Range(0, 32).Select(i => Task.Run(() => i % 2 == 0
            ? file.Images[0].ReadPixels<ushort>().Length
            : file.Images[1].ReadPixels<float>().Length));
        Assert.All(await Task.WhenAll(reads), n => Assert.True(n is 6000 or 10000));
    }

    [Fact]
    public void A_resolver_stream_is_disposed_when_it_cannot_be_used()
    {
        var unreadable = new ResourceStream(Small, seekable: true);
        unreadable.Close();
        var tooBig = new ResourceStream(new byte[5000], seekable: false);
        var given = new Queue<Stream>([unreadable, tooBig]);
        var options = new XisfReadOptions(MaxInputBytes: 1000) { UrlResolver = (_, _) => ValueTask.FromResult(given.Dequeue()) };
        using var file = XisfFile.Open(new MemoryStream(Header(Image("url(https://example.com/a)") + Image("url(https://example.com/b)"))), options);
        Assert.Throws<XisfExternalBlockException>(() => file.Images[0].ReadPixels<ushort>());
        Assert.Throws<XisfLimitExceededException>(() => file.Images[1].ReadPixels<ushort>());
        Assert.True(tooBig.Disposed);
    }

    [Fact]
    public void A_damaged_block_index_is_read_once()
    {
        var xisb = new byte[200];
        "XISB0100"u8.CopyTo(xisb);
        Node(xisb, 16, 0, 16);
        var resolver = new Resolver(new Dictionary<string, byte[]> { ["https://example.com/d.xisb"] = xisb });
        using var file = XisfFile.Open(new MemoryStream(Header(Image("url(https://example.com/d.xisb):1") + Image("url(https://example.com/d.xisb):2"))),
            new XisfReadOptions { UrlResolver = resolver.Resolve });
        Assert.Contains("loops", Assert.Throws<XisfException>(() => file.Images[0].ReadPixels<ushort>()).Message);
        long position = resolver.Given.Single().Position;
        resolver.Given.Single().Position = 0;
        // The error is kept: the second block fails the same way, without reading the index again.
        Assert.Contains("loops", Assert.Throws<XisfException>(() => file.Images[1].ReadPixels<ushort>()).Message);
        Assert.Equal(0, resolver.Given.Single().Position);
        Assert.True(position > 0);
    }

    [Fact]
    public void A_unit_whose_blocks_are_all_inline_has_an_empty_index()
    {
        using var folder = new TempFolder();
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>([1, 2, 3, 4], 2, 2));
        file.SaveDistributed(folder.File("a.xish"));
        byte[] xisb = File.ReadAllBytes(folder.File("a.xisb"));
        Assert.Equal(32, xisb.Length);
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(xisb.AsSpan(16)));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, XisfFile.Read(folder.File("a.xish")).Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void A_header_with_the_data_blocks_file_of_another_save_finds_no_block()
    {
        using var folder = new TempFolder();
        Sample().SaveDistributed(folder.File("a.xish"));
        byte[] first = File.ReadAllBytes(folder.File("a.xish"));
        Sample().SaveDistributed(folder.File("a.xish"));
        File.WriteAllBytes(folder.File("a.xish"), first);
        // The vector property of the image is in the data blocks file: it is read by Open, and not found.
        Assert.Contains("no element with the id", Assert.Throws<XisfException>(() => XisfFile.Open(folder.File("a.xish"))).Message);
    }

    [Fact]
    public void When_the_header_cannot_be_put_in_place_the_previous_data_blocks_file_is_restored()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("a.xisb"), "previous");
        Directory.CreateDirectory(folder.File("a.xish"));
        var e = Record.Exception(() => Sample().SaveDistributed(folder.File("a.xish")));
        Assert.True(e is IOException or UnauthorizedAccessException, e?.ToString());
        Assert.Equal("previous", File.ReadAllText(folder.File("a.xisb")));
        Assert.Equal(new[] { "a.xisb" }, Directory.GetFiles(folder.Path).Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public void Two_URLs_that_differ_only_by_case_are_two_resources()
    {
        var resolver = new Resolver(new Dictionary<string, byte[]>
        {
            ["https://example.com/Block.bin"] = Small,
            ["https://example.com/block.bin"] = [9, 0, 8, 0, 7, 0, 6, 0],
        });
        using var file = XisfFile.Open(new MemoryStream(Header(Image("url(https://example.com/Block.bin)") + Image("url(https://example.com/block.bin)"))),
            new XisfReadOptions { UrlResolver = resolver.Resolve });
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[0].ReadPixels<ushort>());
        Assert.Equal(new ushort[] { 9, 8, 7, 6 }, file.Images[1].ReadPixels<ushort>());
    }

    [Fact]
    public void Property_values_in_many_files_do_not_hold_them_open()
    {
        using var folder = new TempFolder();
        var body = new StringBuilder();
        for (int i = 0; i < 6; i++)
        {
            File.WriteAllBytes(folder.File($"p{i}.bin"), Encoding.UTF8.GetBytes($"value {i}"));
            body.Append($"<Property id=\"P{i}\" type=\"String\" location=\"path(p{i}.bin)\"/>");
        }
        File.WriteAllBytes(folder.File("u.xish"), Header(body.ToString()));
        using var file = XisfFile.Open(folder.File("u.xish"), new XisfReadOptions { MaxExternalResources = 2 });
        Assert.Equal("value 5", file.Properties.Get<string>("P5"));
    }

    [Fact]
    public void A_data_blocks_file_name_with_parentheses_reads_back()
    {
        using var folder = new TempFolder();
        Sample().SaveDistributed(folder.File("m42 (final).xish"));
        Assert.True(File.Exists(folder.File("m42 (final).xisb")));
        AssertSample(XisfFile.Read(folder.File("m42 (final).xish")));
    }

    [Theory]
    [InlineData("a\\b.xish")]
    [InlineData("a:b.xish")]
    [InlineData(" a.xish")]
    public void A_data_blocks_file_name_that_would_not_read_back_the_same_is_refused(string name)
    {
        if (OperatingSystem.IsWindows() && name.Contains(':') || OperatingSystem.IsWindows() && name.Contains('\\'))
            return; // a colon is not part of a file name on Windows, and a backslash is a separator there
        using var folder = new TempFolder();
        Assert.Throws<ArgumentException>(() => Sample().SaveDistributed(Path.Combine(folder.Path, name)));
    }

    /// <summary>Creates a link to a directory: a symbolic link, or a junction on Windows when symbolic links need a privilege.</summary>
    private static bool TryLink(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!OperatingSystem.IsWindows()) return false;
        }
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        process.WaitForExit();
        return process.ExitCode == 0 && Directory.Exists(link);
    }
}
