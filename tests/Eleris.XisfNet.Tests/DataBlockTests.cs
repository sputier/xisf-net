using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Eleris.XisfNet.Blocks;
using Eleris.XisfNet.Compression;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #3: the locations, byte orders, checksums and compression of data blocks.</summary>
public class DataBlockTests
{
    private static readonly byte[] Pixels = [1, 0, 2, 0, 3, 0, 4, 0];

    private static string Image(string location, string extra = "", string content = "") =>
        $"<Image geometry=\"2:2:1\" sampleFormat=\"UInt16\" location=\"{location}\" {extra}>{content}</Image>";

    [Fact]
    public void Inline_blocks_in_base64_and_hexadecimal_are_read()
    {
        using var base64 = Raw.Read(Raw.File(Image("inline:base64", content: Convert.ToBase64String(Pixels))));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, base64.Images[0].ReadPixels<ushort>());
        Assert.Equal(XisfBlockLocation.Inline, base64.Images[0].DataBlock!.Location);
        Assert.Equal("base64", base64.Images[0].DataBlock!.Encoding);

        using var hex = Raw.Read(Raw.File(Image("inline:hex", content: "01 00 02 00\n03 00 04 00")));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, hex.Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void Embedded_blocks_are_read_from_their_Data_element()
    {
        using var file = Raw.Read(Raw.File(Image("embedded", content: $"<Data encoding=\"base64\">{Convert.ToBase64String(Pixels)}</Data>")));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[0].ReadPixels<ushort>());
        Assert.Equal(XisfBlockLocation.Embedded, file.Images[0].DataBlock!.Location);
        Assert.Empty(file.Images[0].UnknownElements);

        Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("embedded"))));
        Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("embedded", content: "<Data>AQ==</Data>"))));
    }

    [Fact]
    public void Attached_blocks_are_read_at_their_position()
    {
        using var file = Raw.Read(Raw.File(Image("attachment:2048:8"), (2048, Pixels)));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[0].ReadPixels<ushort>());
        Assert.Equal(2048, file.Images[0].DataBlock!.Position);
        Assert.Equal(8, file.Images[0].DataBlock!.Size);
    }

    [Fact]
    public void Big_endian_blocks_are_read_in_the_order_of_the_machine()
    {
        byte[] big = [0, 1, 0, 2, 0, 3, 1, 0];
        using var file = Raw.Read(Raw.File(Image("attachment:2048:8", "byteOrder=\"big\""), (2048, big)));
        Assert.Equal(new ushort[] { 1, 2, 3, 256 }, file.Images[0].ReadPixels<ushort>());
        Assert.Equal(XisfByteOrder.BigEndian, file.Images[0].DataBlock!.ByteOrder);

        // Written back little-endian, the default of XISF.
        byte[] saved = Raw.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0 });
        Assert.DoesNotContain("byteOrder", Raw.HeaderOf(saved));
        Assert.Equal(new ushort[] { 1, 2, 3, 256 }, Raw.Read(saved).Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void Big_endian_complex_samples_swap_each_half()
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteSingleBigEndian(bytes, 1.5f);
        BinaryPrimitives.WriteSingleBigEndian(bytes.AsSpan(4), -2.25f);
        using var file = Raw.Read(Raw.File(
            "<Image geometry=\"1:1\" sampleFormat=\"Complex32\" byteOrder=\"big\" location=\"attachment:1024:8\"/>", (1024, bytes)));
        Assert.Equal(new XisfComplex32(1.5f, -2.25f), file.Images[0].ReadPixels<XisfComplex32>()[0]);
    }

    [Fact]
    public void A_bad_byte_order_location_or_encoding_is_refused()
    {
        Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("inline:hex", "byteOrder=\"middle\"", "0100020003000400"))));
        Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("somewhere"))));
        Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("inline:base32", content: "AAAA"))));
        Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("inline:base64", content: "!!!"))));
        Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("inline:hex", content: "0g"))));
        Assert.Throws<XisfException>(() => Raw.Read(Raw.File("<Image geometry=\"2:2:1\" sampleFormat=\"UInt16\"/>")));
    }

    [Theory]
    [InlineData("attachment:4000:8")]
    [InlineData("attachment:2048:9999")]
    [InlineData("attachment:9223372036854775807:8")]
    [InlineData("attachment:18446744073709551615:8")]
    [InlineData("attachment:2048:18446744073709551615")]
    [InlineData("attachment:-1:8")]
    [InlineData("attachment:2048")]
    public void A_block_outside_the_file_or_with_an_overflowing_size_is_refused(string location)
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image(location), (2048, Pixels))));
        Assert.Contains("Image 0", e.Message);
    }

    [Fact]
    public void A_block_inside_the_header_is_refused()
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("attachment:20:8"), (2048, Pixels))));
        Assert.Contains("inside the header", e.Message);
    }

    [Fact]
    public void Overlapping_attachments_are_refused()
    {
        byte[] bytes = Raw.File(Image("attachment:2048:8", "id=\"a\"") + Image("attachment:2052:8", "id=\"b\""), (2048, new byte[16]));
        var e = Assert.Throws<XisfException>(() => Raw.Read(bytes));
        Assert.Contains("overlaps", e.Message);

        byte[] property = Raw.File(Image("attachment:2048:8") + "<Property id=\"P\" type=\"UI8Vector\" length=\"4\" location=\"attachment:2050:4\"/>",
            (2048, new byte[16]));
        Assert.Contains("overlaps", Assert.Throws<XisfException>(() => Raw.Read(property)).Message);
    }

    [Fact]
    public void A_block_whose_size_does_not_match_the_geometry_is_refused()
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("attachment:2048:6"), (2048, Pixels))));
        Assert.Contains("needs 8 bytes", e.Message);
    }

    public static TheoryData<XisfChecksumAlgorithm> Algorithms => new()
    {
        XisfChecksumAlgorithm.Sha1, XisfChecksumAlgorithm.Sha256, XisfChecksumAlgorithm.Sha512, XisfChecksumAlgorithm.Sha3_256, XisfChecksumAlgorithm.Sha3_512,
    };

    [Theory]
    [MemberData(nameof(Algorithms))]
    public void Checksums_are_written_and_verified(XisfChecksumAlgorithm algorithm)
    {
        var file = new XisfFile();
        var samples = Enumerable.Range(0, 3000).Select(i => (float)i).ToArray();
        file.Images.Add(XisfImage.Create<float>(samples, 100, 30));
        file.Images[0].Properties.Set("Test:Vector", new int[] { 1, 2, 3 });
        byte[] bytes = Raw.Save(file, new XisfWriteOptions { ChecksumAlgorithm = algorithm });

        using var read = Raw.Read(bytes);
        Assert.Equal(algorithm, read.Images[0].DataBlock!.ChecksumAlgorithm);
        Assert.Equal(algorithm, read.Images[0].Properties.Find("Test:Vector")!.DataBlock!.ChecksumAlgorithm);
        Assert.Equal(samples, read.Images[0].ReadPixels<float>());

        // One damaged byte of the pixels: the checksum says so.
        var block = read.Images[0].DataBlock!;
        bytes[block.Position + 100] ^= 0x40;
        var e = Assert.Throws<XisfChecksumException>(() => Raw.Read(bytes));
        Assert.Equal(algorithm, e.Algorithm);
        Assert.Equal(block.Checksum, e.Expected);
        Assert.NotEqual(e.Expected, e.Actual);

        // Lazily: when the pixels are read, and not when the check is turned off.
        using var lazy = XisfFile.Open(new MemoryStream(bytes));
        Assert.Throws<XisfChecksumException>(() => lazy.Images[0].ReadPixels<float>());
        Assert.Throws<XisfChecksumException>(() => lazy.Images[0].ReadChannel<float>(0));
        using var unchecked_ = XisfFile.Open(new MemoryStream(bytes), new XisfReadOptions { VerifyChecksums = false });
        Assert.NotEqual(samples, unchecked_.Images[0].ReadPixels<float>());
    }

    [Theory]
    [InlineData("sha-1", "SHA1")]
    [InlineData("sha1", "SHA1")]
    [InlineData("SHA-256", "SHA256")]
    [InlineData("sha256", "SHA256")]
    [InlineData("sha512", "SHA512")]
    public void Checksum_names_with_and_without_hyphen_are_read(string name, string system)
    {
        byte[] digest = system switch { "SHA1" => SHA1.HashData(Pixels), "SHA256" => SHA256.HashData(Pixels), _ => SHA512.HashData(Pixels) };
        string checksum = $"checksum=\"{name}:{Convert.ToHexString(digest)}\"";
        using var file = Raw.Read(Raw.File(Image("attachment:2048:8", checksum), (2048, Pixels)));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[0].ReadPixels<ushort>());
    }

    [Theory]
    [InlineData("md5:0123")]
    [InlineData("sha-1:abc")]
    [InlineData("sha-1")]
    [InlineData("sha-256:zz00000000000000000000000000000000000000000000000000000000000000")]
    public void A_malformed_checksum_attribute_is_refused(string checksum)
    {
        Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("attachment:2048:8", $"checksum=\"{checksum}\""), (2048, Pixels))));
    }

    [Fact]
    public void The_managed_SHA3_gives_the_digests_of_FIPS_202()
    {
        Assert.Equal("a7ffc6f8bf1ed76651c14756a061d662f580ff4de43b49fa82d80a4b80f8434a", Managed(XisfChecksumAlgorithm.Sha3_256, []));
        Assert.Equal("3a985da74fe225b2045c172d6bd390bd855f086e3e9d525b46bfe24511431532", Managed(XisfChecksumAlgorithm.Sha3_256, "abc"u8.ToArray()));
        Assert.Equal("b751850b1a57168a5693cd924b6b096e08f621827444f70d884f5d0240d2712e10e116e9192af3c91a7ec57647e3934057340b4cf408d5a56592f8274eec53f0",
            Managed(XisfChecksumAlgorithm.Sha3_512, "abc"u8.ToArray()));

        // Messages around the rate of the sponge (136 and 72 bytes), appended in pieces, against the system when it has SHA-3.
        if (!Checksums.SystemHasSha3) return;
        var random = new Random(5);
        foreach (int length in new[] { 1, 71, 72, 73, 135, 136, 137, 1000, 100_000 })
        {
            var data = new byte[length];
            random.NextBytes(data);
            Assert.Equal(Convert.ToHexStringLower(SHA3_256.HashData(data)), Managed(XisfChecksumAlgorithm.Sha3_256, data));
            Assert.Equal(Convert.ToHexStringLower(SHA3_512.HashData(data)), Managed(XisfChecksumAlgorithm.Sha3_512, data));
        }
    }

    private static string Managed(XisfChecksumAlgorithm algorithm, byte[] data)
    {
        using var hasher = new ChecksumHasher(algorithm, forceManagedSha3: true);
        for (int i = 0; i < data.Length; i += 50) hasher.Append(data.AsSpan(i, Math.Min(50, data.Length - i)));
        return hasher.GetHexDigest();
    }

    private static byte[] Zlib(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal)) zlib.Write(data);
        return output.ToArray();
    }

    [Fact]
    public void Zlib_blocks_are_decompressed()
    {
        var samples = Enumerable.Range(0, 400).Select(i => (ushort)(i % 7)).ToArray();
        byte[] raw = new byte[800];
        Buffer.BlockCopy(samples, 0, raw, 0, 800);
        byte[] compressed = Zlib(raw);
        string attributes = $"compression=\"zlib:800\" checksum=\"sha-1:{Convert.ToHexStringLower(SHA1.HashData(compressed))}\"";
        byte[] bytes = Raw.File($"<Image geometry=\"20:20:1\" sampleFormat=\"UInt16\" location=\"attachment:4096:{compressed.Length}\" {attributes}/>",
            (4096, compressed));

        using var file = XisfFile.Open(new MemoryStream(bytes));
        Assert.Equal("zlib:800", file.Images[0].DataBlock!.CompressionAttribute);
        Assert.Equal(samples, file.Images[0].ReadPixels<ushort>());
        Assert.Equal(samples.Take(400).ToArray(), file.Images[0].ReadChannel<ushort>(0));
    }

    [Fact]
    public void Zlib_sub_blocks_are_decompressed_one_after_the_other()
    {
        byte[] raw = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();
        byte[] first = Zlib(raw[..40]), second = Zlib(raw[40..]);
        byte[] stored = [.. first, .. second];
        string attributes = $"compression=\"zlib:64\" subblocks=\"{first.Length},40:{second.Length},24\"";
        using var file = Raw.Read(Raw.File($"<Image geometry=\"8:8:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:{stored.Length}\" {attributes}/>",
            (2048, stored)));
        Assert.Equal(raw, file.Images[0].ReadPixels<byte>());
    }

    [Theory]
    [InlineData("zlib:9", "the geometry")]
    [InlineData("zlib:abc", "not a valid size")]
    [InlineData("zlib+sh:8", "codec:uncompressed-size")]
    [InlineData("zlib:8:2", "codec:uncompressed-size")]
    [InlineData(":8", "codec:uncompressed-size")]
    [InlineData("zlib", "codec:uncompressed-size")]
    public void A_malformed_compression_attribute_is_refused(string compression, string message)
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("attachment:2048:8", $"compression=\"{compression}\""), (2048, Pixels))));
        Assert.Contains(message, e.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Damaged_compressed_data_is_refused()
    {
        byte[] compressed = Zlib(new byte[100]);
        compressed[3] ^= 0xFF;
        using var file = XisfFile.Open(new MemoryStream(Raw.File($"<Image geometry=\"100:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:{compressed.Length}\" compression=\"zlib:100\"/>",
            (2048, compressed))));
        Assert.ThrowsAny<XisfException>(() => file.Images[0].ReadPixels<byte>());

        byte[] shorter = Zlib(new byte[50]);
        using var file2 = XisfFile.Open(new MemoryStream(Raw.File($"<Image geometry=\"100:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:{shorter.Length}\" compression=\"zlib:100\"/>",
            (2048, shorter))));
        Assert.Throws<XisfCompressionException>(() => file2.Images[0].ReadPixels<byte>());
    }

    [Fact]
    public void A_decompressed_size_above_the_limit_is_refused_before_anything_is_allocated()
    {
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(Raw.File(
            "<Image geometry=\"2:2:1\" sampleFormat=\"UInt16\" location=\"attachment:2048:8\" compression=\"zlib:8000000000000\"/>", (2048, Pixels))));
        Assert.Equal("MaxBlockSize", e.LimitName);
    }

    [Fact]
    public void Codecs_not_supported_yet_and_unreachable_external_blocks_fail_when_the_data_is_read_not_when_the_file_is_opened()
    {
        using var opened = XisfFile.Open(new MemoryStream(Raw.File(
            "<Image geometry=\"2:2:1\" sampleFormat=\"UInt16\" location=\"attachment:2048:8\" compression=\"lzma:8\"/>", (2048, Pixels))));
        Assert.Throws<XisfCompressionException>(() => opened.Images[0].ReadPixels<ushort>());
        // External blocks are in header files (section 10.2).
        using var distributed = XisfFile.Open(new MemoryStream(Raw.HeaderFile(
            "<Image geometry=\"2:2:1\" sampleFormat=\"UInt16\" location=\"path(@header_dir/data.xisb):0\"/>")));
        Assert.Equal(XisfBlockLocation.Path, distributed.Images[0].DataBlock!.Location);
        Assert.Equal("@header_dir/data.xisb", distributed.Images[0].DataBlock!.Reference);
        Assert.Equal(0UL, distributed.Images[0].DataBlock!.BlockIndexId);
        // Read from a stream, the header has no directory to resolve the path against.
        Assert.Throws<XisfExternalBlockException>(() => distributed.Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void A_codec_outside_XISF_makes_the_block_unavailable_not_the_file()
    {
        using var file = Raw.Read(Raw.File(Image("attachment:2048:8", "compression=\"rar:whatever:3\"") + "<Property id=\"A\" type=\"Int32\" value=\"1\"/>",
            (2048, Pixels)));
        Assert.Equal(1, file.Properties.GetValue<int>("A"));
        Assert.Contains("rar", Assert.Throws<XisfCompressionException>(() => file.Images[0].ReadPixels<ushort>()).Message);
    }

    [Fact]
    public void Blocks_compressed_with_a_codec_outside_XISF_are_copied_as_stored_when_saved()
    {
        byte[] stored = [9, 8, 7, 6, 5];
        byte[] bytes = Raw.File(Image("attachment:2048:5", "compression=\"lzma+sh:8:2\" byteOrder=\"big\"")
            + "<ICCProfile location=\"attachment:4096:5\" compression=\"zstd:100\"/>", (2048, stored), (4096, stored));
        foreach (var file in new[] { Raw.Read(bytes), XisfFile.Open(new MemoryStream(bytes)) })
        {
            using var saved = Raw.Read(Raw.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0, ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1 }));
            var block = saved.Images[0].DataBlock!;
            Assert.Equal("lzma+sh:8:2", block.CompressionAttribute);
            Assert.Null(block.Compression);
            Assert.Equal(XisfByteOrder.BigEndian, block.ByteOrder);
            Assert.Equal(5, block.Size);
            Assert.Throws<XisfCompressionException>(() => saved.Images[0].ReadPixels<ushort>());
            string header = Raw.HeaderOf(Raw.Save(saved));
            Assert.Contains("compression=\"zstd:100\"", header);
            file.Dispose();
        }
    }

    [Fact]
    public void A_sub_block_whose_lengths_are_equal_is_stored_uncompressed()
    {
        byte[] raw = Enumerable.Range(0, 64).Select(i => (byte)i).ToArray();
        byte[] first = Zlib(raw[..40]);
        byte[] stored = [.. first, .. raw[40..]];
        string attributes = $"compression=\"zlib:64\" subblocks=\"{first.Length},40:24,24\"";
        using var file = Raw.Read(Raw.File($"<Image geometry=\"8:8:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:{stored.Length}\" {attributes}/>",
            (2048, stored)));
        Assert.Equal(raw, file.Images[0].ReadPixels<byte>());
        Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("attachment:2048:8", "compression=\"zlib:8\" subblocks=\"0,8\""), (2048, Pixels))));
    }

    [Fact]
    public void The_Data_element_of_an_embedded_block_carries_its_compression()
    {
        byte[] compressed = Zlib(Pixels);
        using var file = Raw.Read(Raw.File(Image("embedded", "compression=\"zlib:999\"",
            $"<Data encoding=\"base64\" compression=\"zlib:8\">{Convert.ToBase64String(compressed)}</Data>")));
        Assert.Equal(new ushort[] { 1, 2, 3, 4 }, file.Images[0].ReadPixels<ushort>());
    }

    [Theory]
    [InlineData("Byte", XisfSampleFormat.UInt8)]
    [InlineData("UShort", XisfSampleFormat.UInt16)]
    [InlineData("UInt", XisfSampleFormat.UInt32)]
    [InlineData("Float", XisfSampleFormat.Float32)]
    [InlineData("Double", XisfSampleFormat.Float64)]
    public void Alternate_names_of_sample_formats_are_read(string name, XisfSampleFormat format)
    {
        using var file = Raw.Read(Raw.File(
            $"<Image geometry=\"{8 / SampleSize(format)}:1\" sampleFormat=\"{name}\" location=\"attachment:2048:8\"/>", (2048, new byte[8])));
        Assert.Equal(format, file.Images[0].SampleFormat);
    }

    private static int SampleSize(XisfSampleFormat format) => format switch
    {
        XisfSampleFormat.UInt8 => 1, XisfSampleFormat.UInt16 => 2, XisfSampleFormat.UInt32 or XisfSampleFormat.Float32 => 4, _ => 8,
    };

    [Fact]
    public void The_writer_compresses_with_zlib()
    {
        var samples = Enumerable.Range(0, 10000).Select(i => (ushort)(i / 100)).ToArray();
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(samples, 100, 100));
        byte[] bytes = Raw.Save(file, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256, Compression = new XisfCompression(XisfCompressionCodec.Zlib, 100) });

        using var read = Raw.Read(bytes);
        Assert.Equal("zlib:20000", read.Images[0].DataBlock!.CompressionAttribute);
        Assert.True(read.Images[0].DataBlock!.Size < 20000);
        Assert.Equal(samples, read.Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void Inline_blocks_larger_than_the_limit_are_refused()
    {
        string base64 = Convert.ToBase64String(new byte[4000]);
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(Raw.File(
            $"<Image geometry=\"4000:1\" sampleFormat=\"UInt8\" location=\"inline:base64\">{base64}</Image>"), new XisfReadOptions { MaxBlockSize = 1000 }));
        Assert.Equal("MaxBlockSize", e.LimitName);
    }

    [Fact]
    public void Large_blocks_of_a_file_read_whole_are_bound_by_the_limit_but_not_when_opened()
    {
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<byte>(new byte[10000], 100, 100));
        byte[] bytes = Raw.Save(file);
        Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bytes, new XisfReadOptions { MaxBlockSize = 5000 }));
        using var opened = XisfFile.Open(new MemoryStream(bytes), new XisfReadOptions { MaxBlockSize = 5000 });
        Assert.Equal(10000, opened.Images[0].ReadPixels<byte>().Length);
    }

    [Fact]
    public void Blocks_written_are_aligned_and_small_ones_are_inline()
    {
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<float>(new float[1000], 1000, 1));
        file.Images.Add(XisfImage.Create<byte>(new byte[] { 1, 2, 3 }, 3, 1));
        file.Images[1].FitsKeywords.Add(new XisfFitsKeyword("OBJECT", "'small'"));
        file.Images[0].Properties.Set("A:Big", new double[1000]).Set("A:Small", new double[] { 1, 2 });
        byte[] bytes = Raw.Save(file, new XisfWriteOptions { BlockAlignment = 512, MaxInlineBlockSize = 100 });

        var root = XDocument.Parse(Raw.HeaderOf(bytes)).Root!;
        var locations = root.Descendants().Select(e => (string?)e.Attribute("location")).OfType<string>().ToList();
        Assert.Equal(4, locations.Count);
        foreach (string location in locations.Where(l => l.StartsWith("attachment", StringComparison.Ordinal)))
        {
            long position = long.Parse(location.Split(':')[1]);
            Assert.Equal(0, position % 512);
            Assert.True(position >= 16 + Encoding.UTF8.GetByteCount(Raw.HeaderOf(bytes)));
        }
        Assert.Equal(2, locations.Count(l => l.StartsWith("attachment", StringComparison.Ordinal)));
        Assert.Contains("embedded", locations);      // the small image: an Image has children, so its block is in a Data element
        Assert.Contains("inline:base64", locations); // the small vector

        using var read = Raw.Read(bytes);
        Assert.Equal(new byte[] { 1, 2, 3 }, read.Images[1].ReadPixels<byte>());
        Assert.Equal(new double[] { 1, 2 }, read.Images[0].Properties.GetValue<double[]>("A:Small"));
    }

    [Fact]
    public void Write_options_out_of_range_are_refused()
    {
        var file = new XisfFile();
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Save(file, new XisfWriteOptions { BlockAlignment = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Save(file, new XisfWriteOptions { BlockAlignment = 70000 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Save(file, new XisfWriteOptions { MaxInlineBlockSize = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Save(file, new XisfWriteOptions { ChecksumAlgorithm = (XisfChecksumAlgorithm)42 }));
    }
}
