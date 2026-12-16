using Eleris.XisfNet.Compression;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Issues #40 and #49: the default limits, the ready-made limits for untrusted files and the cap on the decompression ratio.</summary>
public class UntrustedLimitsTests
{
    private const int Side = 4096;   // 4096 x 4096 x 2 bytes = 32 MiB, above the 16 MiB below which the ratio is not checked

    [Fact]
    public void The_untrusted_set_has_the_documented_values()
    {
        var o = XisfReadOptions.Untrusted;
        Assert.Equal(4 * 1024 * 1024, o.MaxHeaderSize);
        Assert.Equal(256L << 20, o.MaxBlockSize);
        Assert.Equal(128L << 20, o.MaxPixelCount);
        Assert.Equal(256L << 20, o.MaxInputBytes);
        Assert.Equal(512L << 20, o.MaxTotalDecodedBytes);
        Assert.Equal(32, o.MaxXmlDepth);
        Assert.Equal(4096, o.MaxBlockIndexElements);
        Assert.Equal(16, o.MaxExternalResources);
        Assert.Equal(4L << 20, o.MaxReferenceExpansion);
        Assert.Equal(256L << 10, o.MaxTableCells);
        Assert.Equal(1000, o.MaxDecompressionRatio);
        Assert.True(o.VerifyChecksums);
        Assert.False(o.RequireValidSignature);
        Assert.Null(o.UrlResolver);
        Assert.Null(o.AllowedBlockDirectories);
        Assert.Same(XisfReadOptions.Untrusted, XisfReadOptions.Untrusted);
        Assert.Same(XisfReadOptions.Untrusted, XisfReadOptions.Validate(XisfReadOptions.Untrusted));
    }

    [Fact]
    public void The_defaults_cap_the_header_and_the_ratio_and_keep_the_sizes_large()
    {
        // Issue #49: safe by default, without refusing the masters of PixInsight (blocks over 256 MiB).
        var d = XisfReadOptions.Default;
        var u = XisfReadOptions.Untrusted;
        Assert.Equal(new XisfReadOptions(), d);
        Assert.Equal(1000, d.MaxDecompressionRatio);
        Assert.Equal(4 * 1024 * 1024, d.MaxHeaderSize);
        Assert.Equal(32, d.MaxXmlDepth);
        Assert.Equal(4L << 20, d.MaxReferenceExpansion);
        Assert.Equal(256L << 10, d.MaxTableCells);
        Assert.Equal(4096, d.MaxBlockIndexElements);
        Assert.Equal(16, d.MaxExternalResources);
        Assert.Equal(Array.MaxLength, d.MaxBlockSize);
        Assert.Equal(Array.MaxLength, d.MaxPixelCount);
        Assert.Equal(Array.MaxLength, d.MaxInputBytes);
        Assert.Equal(4L << 30, d.MaxTotalDecodedBytes);
        Assert.True(d.VerifyChecksums);
        // Untrusted bounds the sizes as well, and is otherwise the same.
        Assert.Equal(d with { MaxBlockSize = u.MaxBlockSize, MaxPixelCount = u.MaxPixelCount, MaxInputBytes = u.MaxInputBytes,
            MaxTotalDecodedBytes = u.MaxTotalDecodedBytes }, u);
        Assert.True(u.MaxBlockSize < d.MaxBlockSize && u.MaxPixelCount < d.MaxPixelCount && u.MaxInputBytes < d.MaxInputBytes
            && u.MaxTotalDecodedBytes < d.MaxTotalDecodedBytes);
    }

    [Fact]
    public void A_master_with_a_block_over_256_MiB_opens_with_the_defaults()
    {
        // Issue #49: a 6248 x 4176 RGB master of 32-bit floats, 313 MB in one attached block. The file is sparse: only the header and the
        // last bytes are written, and a channel is read.
        const int width = 6248, height = 4176, channels = 3;
        long size = (long)width * height * channels * sizeof(float);
        using var folder = new TempFolder();
        string path = folder.File("master.xisf");
        byte[] header = Raw.File($"<Image geometry=\"{width}:{height}:{channels}\" sampleFormat=\"Float32\" bounds=\"0:1\" colorSpace=\"RGB\" location=\"attachment:4096:{size}\"/>");
        using (var stream = new FileStream(path, FileMode.CreateNew))
        {
            stream.Write(header);
            stream.SetLength(4096 + size);
            stream.Position = 4096 + size - sizeof(float);
            stream.Write(BitConverter.GetBytes(0.5f));
        }
        using var file = XisfFile.Open(path);
        var image = file.Images[0];
        Assert.Equal(size, image.DataBlock!.Size);
        float[] blue = image.ReadChannel<float>(2);
        Assert.Equal(0.5f, blue[^1]);
        Assert.Equal(0f, blue[0]);
    }

    [Fact]
    public void A_drizzled_master_of_more_than_a_gigabyte_opens_with_the_defaults()
    {
        // Issue #49: a 2x drizzle of the master above, 1.25 GB in one block. Opened, and its last row read; the file is sparse.
        const int width = 12496, height = 8352, channels = 3;
        long size = (long)width * height * channels * sizeof(float);
        using var folder = new TempFolder();
        string path = folder.File("drizzle.xisf");
        byte[] header = Raw.File($"<Image geometry=\"{width}:{height}:{channels}\" sampleFormat=\"Float32\" bounds=\"0:1\" colorSpace=\"RGB\" location=\"attachment:4096:{size}\"/>");
        using (var stream = new FileStream(path, FileMode.CreateNew))
        {
            stream.Write(header);
            stream.SetLength(4096 + size);
        }
        using var file = XisfFile.Open(path);
        Assert.Equal(size, file.Images[0].DataBlock!.Size);
        Assert.Equal(width, file.Images[0].ReadRows<float>(2, height - 1, 1).Length);
    }

    [Fact]
    public void A_limit_error_says_how_to_raise_the_limit()
    {
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<byte>(new byte[64 * 64], 64, 64));
        byte[] bytes = Seeds.Save(file);
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bytes, XisfReadOptions.Default with { MaxPixelCount = 100 }));
        Assert.Equal("MaxPixelCount", e.LimitName);
        Assert.Contains("MaxPixelCount (100)", e.Message);
        Assert.EndsWith("raise the limit: XisfReadOptions.Default with { MaxPixelCount = ... }.", e.Message);
        Assert.EndsWith("XisfReadOptions.Default with { MaxDecompressionRatio = 0 }.",
            new XisfLimitExceededException("Too compressible.", "MaxDecompressionRatio").Message);
    }

    [Fact]
    public void The_untrusted_set_can_be_adjusted_without_changing_it()
    {
        var wider = XisfReadOptions.Untrusted with { MaxPixelCount = 500_000_000 };
        Assert.Equal(500_000_000, wider.MaxPixelCount);
        Assert.Equal(1000, wider.MaxDecompressionRatio);
        Assert.Equal(128L << 20, XisfReadOptions.Untrusted.MaxPixelCount);
    }

    [Fact]
    public void A_negative_ratio_is_a_mistake_of_the_caller()
    {
        var options = XisfReadOptions.Default with { MaxDecompressionRatio = -1 };
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Read(Raw.File(""), options));
    }

    private static byte[] ImageFile(string compression, string subblocks, byte[] stored, long uncompressed)
    {
        string sub = subblocks.Length == 0 ? "" : $" subblocks=\"{subblocks}\"";
        return Raw.File($"<Image geometry=\"{uncompressed}:1:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:{stored.Length}\" compression=\"{compression}\"{sub}/>",
            (2048, stored));
    }

    [Theory]
    [InlineData("zlib", 40_000, 41_000_000)]    // zlib allows 1032 times: feasible for the codec, above the ratio
    [InlineData("zstd", 5_000, 100_000_000)]    // zstd allows 32768 times
    public void A_bomb_is_refused_by_the_ratio_before_anything_is_allocated(string codec, int storedLength, long announced)
    {
        byte[] bomb = ImageFile($"{codec}:{announced}", "", new byte[storedLength], announced);
        // Without the cap the bytes are read and found not to be zlib or zstd data: the block was within the limits.
        var noCap = XisfReadOptions.Default with { MaxDecompressionRatio = 0 };
        Assert.Throws<XisfCompressionException>(() => Raw.Read(bomb, noCap).Images[0].ReadPixels<byte>());
        Assert.Throws<XisfCompressionException>(() => XisfFile.Open(new MemoryStream(bomb), noCap).Images[0].ReadPixels<byte>());
        // The cap is on by default (#49).
        Assert.Equal("MaxDecompressionRatio", Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bomb)).LimitName);

        long before = GC.GetAllocatedBytesForCurrentThread();
        var read = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bomb, XisfReadOptions.Untrusted));
        Assert.Equal("MaxDecompressionRatio", read.LimitName);
        using var open = XisfFile.Open(new MemoryStream(bomb), XisfReadOptions.Untrusted);
        var pixels = Assert.Throws<XisfLimitExceededException>(() => open.Images[0].ReadPixels<byte>());
        Assert.Equal("MaxDecompressionRatio", pixels.LimitName);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 16 << 20, "the refusal allocated for the announced size");
    }

    [Fact]
    public void The_ratio_is_the_one_of_the_whole_block_and_its_boundary_is_exact()
    {
        long size = 32L << 20;
        var limit = XisfReadOptions.Default with { MaxDecompressionRatio = 1000 };
        // 33 555 bytes x 1000 >= 32 MiB: the block is within the ratio (then it is not zlib data); 33 554 bytes is not.
        Assert.Throws<XisfCompressionException>(() =>
            Raw.Read(ImageFile($"zlib:{size}", "", new byte[33_555], size), limit).Images[0].ReadPixels<byte>());
        Assert.Throws<XisfLimitExceededException>(() => Raw.Read(ImageFile($"zlib:{size}", "", new byte[33_554], size), limit));
        // Sub-blocks: the ratio of their sum counts, not the one of each.
        long half = size / 2;
        var sub = ImageFile($"zlib:{size}", $"16777,{half}:16777,{half}", new byte[33_554], size);
        Assert.Throws<XisfLimitExceededException>(() => Raw.Read(sub, limit));
    }

    [Fact]
    public void A_block_up_to_16_MiB_is_never_refused_by_the_ratio()
    {
        long size = (16L << 20);
        var limit = XisfReadOptions.Default with { MaxDecompressionRatio = 2 };
        Assert.Throws<XisfCompressionException>(() =>
            Raw.Read(ImageFile($"zlib:{size}", "", new byte[20_000], size), limit).Images[0].ReadPixels<byte>());
    }

    public static TheoryData<XisfCompressionCodec, bool> Codecs()
    {
        var data = new TheoryData<XisfCompressionCodec, bool>();
        foreach (var codec in new[] { XisfCompressionCodec.Zlib, XisfCompressionCodec.Lz4, XisfCompressionCodec.Lz4Hc, XisfCompressionCodec.Zstd })
            foreach (bool shuffle in new[] { false, true })
                data.Add(codec, shuffle);
        return data;
    }

    private static byte[] Written(ushort[] samples, int side, XisfCompressionCodec codec, bool shuffle)
    {
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(samples, side, side, 1));
        return Seeds.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0, Compression = new XisfCompression(codec, null, shuffle) });
    }

    [Theory]
    [MemberData(nameof(Codecs))]
    public void Files_written_by_the_library_read_with_the_untrusted_set(XisfCompressionCodec codec, bool shuffle)
    {
        // A smooth image with noise, as the sky looks: far from the ratio.
        var samples = new ushort[1024 * 1024];
        var random = new Random(3);
        for (int i = 0; i < samples.Length; i++) samples[i] = (ushort)(1000 + (i / 1024) % 50 + random.Next(0, 8));
        byte[] bytes = Written(samples, 1024, codec, shuffle);
        Assert.Equal(samples, Raw.Read(bytes, XisfReadOptions.Untrusted).Images[0].ReadPixels<ushort>());
        using var open = XisfFile.Open(new MemoryStream(bytes), XisfReadOptions.Untrusted);
        Assert.Equal(samples, open.Images[0].ReadPixels<ushort>());
    }

    [Theory]
    [MemberData(nameof(Codecs))]
    public void A_constant_image_of_16_MiB_or_less_reads_with_the_untrusted_set(XisfCompressionCodec codec, bool shuffle)
    {
        // 2048 x 2048 x 2 bytes = 8 MiB of one value: compresses by thousands of times, and is below the size checked.
        var samples = new ushort[2048 * 2048];
        Array.Fill(samples, (ushort)1234);
        byte[] bytes = Written(samples, 2048, codec, shuffle);
        Assert.Equal(samples, Raw.Read(bytes, XisfReadOptions.Untrusted).Images[0].ReadPixels<ushort>());
    }

    [Theory]
    [MemberData(nameof(Codecs))]
    public void A_constant_image_above_16_MiB_is_refused_only_where_the_codec_exceeds_the_ratio(XisfCompressionCodec codec, bool shuffle)
    {
        var samples = new ushort[Side * Side];
        Array.Fill(samples, (ushort)1234);
        byte[] bytes = Written(samples, Side, codec, shuffle);
        // Whatever the codec, the defaults without the cap read it.
        Assert.Equal(samples, Raw.Read(bytes, XisfReadOptions.Default with { MaxDecompressionRatio = 0 }).Images[0].ReadPixels<ushort>());
        long stored = XisfFile.Open(new MemoryStream(bytes)).Images[0].DataBlock!.Size;
        bool refused = stored < (long)Side * Side * 2 / 1000;
        if (refused)
        {
            var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bytes, XisfReadOptions.Untrusted));
            Assert.Equal("MaxDecompressionRatio", e.LimitName);
            Assert.Equal("MaxDecompressionRatio", Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bytes)).LimitName);
        }
        else
        {
            Assert.Equal(samples, Raw.Read(bytes, XisfReadOptions.Untrusted).Images[0].ReadPixels<ushort>());
        }
        // What the documentation says: LZ4 never exceeds 255 times, zlib and Zstandard can.
        if (codec is XisfCompressionCodec.Lz4 or XisfCompressionCodec.Lz4Hc) Assert.False(refused);
        if (codec is XisfCompressionCodec.Zstd) Assert.True(refused);
        // The cap off, on the untrusted limits otherwise: read.
        Assert.Equal(samples, Raw.Read(bytes, XisfReadOptions.Untrusted with { MaxDecompressionRatio = 0 }).Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void A_small_file_of_many_constant_images_cannot_make_Read_allocate_more_than_the_total_limit()
    {
        // 40 images of 16 MiB of one value: each is a few hundred bytes of Zstandard, so the ratio is not checked (16 MiB or less), and
        // together they announce 640 MiB. The file is about 170 KB.
        var samples = new ushort[2048 * 4096];
        Array.Fill(samples, (ushort)7);
        var file = new XisfFile();
        for (int i = 0; i < 40; i++) file.Images.Add(XisfImage.Create<ushort>(samples, 2048, 4096, 1));
        byte[] bytes = Seeds.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0, Compression = new XisfCompression(XisfCompressionCodec.Zstd) });
        Assert.True(bytes.Length < 200_000, $"{bytes.Length} bytes");

        long before = GC.GetAllocatedBytesForCurrentThread();
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bytes, XisfReadOptions.Untrusted));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal("MaxTotalDecodedBytes", e.LimitName);
        // The total limit (512 MiB), the block being read and its copy: not the 640 MiB announced, and not more than a few blocks over.
        Assert.True(allocated < 512L * 1024 * 1024 + 4 * (16L << 20) + (64 << 20), $"{allocated >> 20} MiB allocated");
    }

    [Fact]
    public async Task The_ratio_refuses_a_bomb_in_every_read_of_the_pixels()
    {
        byte[] bomb = ImageFile("zlib:41000000", "", new byte[40_000], 41_000_000);
        using var open = XisfFile.Open(new MemoryStream(bomb), XisfReadOptions.Untrusted);
        var image = open.Images[0];
        Assert.Equal("MaxDecompressionRatio", (await Assert.ThrowsAsync<XisfLimitExceededException>(async () => await image.ReadPixelsAsync<byte>())).LimitName);
        Assert.Equal("MaxDecompressionRatio", (await Assert.ThrowsAsync<XisfLimitExceededException>(async () => await image.ReadChannelAsync<byte>(0))).LimitName);
        Assert.Throws<XisfLimitExceededException>(() => image.ReadChannel<byte>(0));
        Assert.Throws<XisfLimitExceededException>(() => image.ReadRows<byte>(0, 0, 1));
    }
}
