namespace Eleris.XisfNet.Tests;

/// <summary>
/// Issue #53: the decompression ratio applies to the compressed blocks of a file together, not only to each block above 16 MiB: a small
/// file of many tiny blocks of 16 MiB each can no longer make its reads take gigabytes.
/// </summary>
public class FileRatioTests
{
    private const long Floor = 16L << 20;
    private const int Width = 2048, Height = 4096;   // 16 MiB of UInt16: at the floor, never refused by the ratio of one block

    /// <summary>One block of 16 MiB of a single value, compressed with Zstandard by the writer: about 1.4 KB, a ratio above 10 000.</summary>
    private static readonly Lazy<(byte[] Stored, string Compression)> Tiny = new(() =>
    {
        var samples = new ushort[Width * Height];
        Array.Fill(samples, (ushort)7);
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(samples, Width, Height, 1));
        byte[] bytes = Raw.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0, Compression = new XisfCompression(XisfCompressionCodec.Zstd) });
        var block = XisfFile.Open(new MemoryStream(bytes)).Images[0].DataBlock!;
        return (bytes.AsSpan((int)block.Position, (int)block.Size).ToArray(), block.CompressionAttribute!);
    });

    /// <summary>A file of <paramref name="count"/> images, each its own copy of the tiny block: about 1.4 KB each, 16 MiB announced each.</summary>
    private static byte[] Bomb(int count)
    {
        var (stored, compression) = Tiny.Value;
        const long first = 1 << 16;
        var images = string.Concat(Enumerable.Range(0, count).Select(i =>
            $"<Image geometry=\"{Width}:{Height}:1\" sampleFormat=\"UInt16\" location=\"attachment:{first + (long)i * stored.Length}:{stored.Length}\" compression=\"{compression}\"/>"));
        return Raw.File(images, [.. Enumerable.Range(0, count).Select(i => (first + (long)i * stored.Length, stored))]);
    }

    public static TheoryData<string> Sets() => ["Default", "Untrusted"];

    private static XisfReadOptions Options(string set) => set == "Default" ? XisfReadOptions.Default : XisfReadOptions.Untrusted;

    [Theory]
    [MemberData(nameof(Sets))]
    public async Task Read_refuses_a_file_of_many_tiny_blocks_before_it_decompresses_any(string set)
    {
        // 256 blocks: a 370 KB file that announces 4 GiB. Before #53, Read took 4 GiB with the defaults, then failed on the total limit.
        byte[] bomb = Bomb(256);
        Assert.True(bomb.Length < 500_000, $"{bomb.Length} bytes");
        var options = Options(set);

        long before = GC.GetAllocatedBytesForCurrentThread();
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bomb, options));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal("MaxDecompressionRatio", e.LimitName);
        Assert.Contains("the compressed blocks of the file", e.Message);
        Assert.EndsWith("XisfReadOptions.Default with { MaxDecompressionRatio = 0 }.", e.Message);
        Assert.True(allocated < 8 << 20, $"{allocated >> 20} MiB allocated before the refusal");

        var async = await Assert.ThrowsAsync<XisfLimitExceededException>(async () => await XisfFile.ReadAsync(new MemoryStream(bomb), options));
        Assert.Equal("MaxDecompressionRatio", async.LimitName);
    }

    [Theory]
    [MemberData(nameof(Sets))]
    public void Reading_each_image_after_Open_stops_at_the_ratio_of_the_file(string set)
    {
        // Each image alone is within the ratio (16 MiB, the floor); together, the first fills the floor and the next are refused.
        byte[] bomb = Bomb(64);
        using var file = XisfFile.Open(new MemoryStream(bomb), Options(set));
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(Width * Height, file.Images[0].ReadPixels<ushort>().Length);
        foreach (var image in file.Images.Skip(1))
        {
            Assert.Equal("MaxDecompressionRatio", Assert.Throws<XisfLimitExceededException>(() => image.ReadPixels<ushort>()).LimitName);
            Assert.Equal("MaxDecompressionRatio", Assert.Throws<XisfLimitExceededException>(() => image.ReadRows<ushort>(0, 0, 1)).LimitName);
            Assert.Equal("MaxDecompressionRatio", Assert.Throws<XisfLimitExceededException>(() => image.ReadChannel<ushort>(0)).LimitName);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        // The image read (16 MiB), its decompressed block (16 MiB), and little for 63 refusals: not the 1 GiB announced.
        Assert.True(allocated < 3 * Floor, $"{allocated >> 20} MiB allocated");
    }

    [Theory]
    [MemberData(nameof(Sets))]
    public async Task Reading_each_image_asynchronously_stops_at_the_ratio_of_the_file(string set)
    {
        byte[] bomb = Bomb(64);
        using var file = await XisfFile.OpenAsync(new MemoryStream(bomb), Options(set));
        Assert.Equal(Width * Height, (await file.Images[0].ReadPixelsAsync<ushort>()).Length);
        foreach (var image in file.Images.Skip(1))
        {
            Assert.Equal("MaxDecompressionRatio", (await Assert.ThrowsAsync<XisfLimitExceededException>(async () => await image.ReadPixelsAsync<ushort>())).LimitName);
            Assert.Equal("MaxDecompressionRatio", (await Assert.ThrowsAsync<XisfLimitExceededException>(async () => await image.ReadRowsAsync<ushort>(0, 0, 1))).LimitName);
        }
    }

    [Fact]
    public async Task Concurrent_reads_of_one_file_share_one_count()
    {
        // The reads race to be admitted: exactly as many succeed as the ratio of the file allows (one block of 16 MiB), whatever the order.
        byte[] bomb = Bomb(32);
        using var file = XisfFile.Open(new MemoryStream(bomb));
        int succeeded = 0, refused = 0;
        await Parallel.ForEachAsync(file.Images, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (image, token) =>
        {
            try
            {
                await image.ReadPixelsAsync<ushort>(cancellationToken: token);
                Interlocked.Increment(ref succeeded);
            }
            catch (XisfLimitExceededException e) when (e.LimitName == "MaxDecompressionRatio")
            {
                Interlocked.Increment(ref refused);
            }
        });
        Assert.Equal(1, succeeded);
        Assert.Equal(31, refused);
    }

    [Fact]
    public void An_image_read_again_is_counted_once()
    {
        byte[] bomb = Bomb(2);
        using var file = XisfFile.Open(new MemoryStream(bomb));
        var image = file.Images[0];
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(7, image.ReadPixels<ushort>()[^1]);
            Assert.Equal(7, image.ReadRows<ushort>(0, Height - 1, 1)[0]);
        }
        Assert.Throws<XisfLimitExceededException>(() => file.Images[1].ReadPixels<ushort>());
        // The refusal counted nothing: the first image still reads.
        Assert.Equal(7, image.ReadChannel<ushort>(0)[0]);
    }

    [Fact]
    public void A_ratio_of_zero_reads_every_tiny_block()
    {
        byte[] bomb = Bomb(4);
        var noCap = XisfReadOptions.Default with { MaxDecompressionRatio = 0 };
        using var read = Raw.Read(bomb, noCap);
        Assert.All(read.Images, image => Assert.Equal(7, image.ReadPixels<ushort>()[0]));
        using var open = XisfFile.Open(new MemoryStream(bomb), noCap);
        Assert.All(open.Images, image => Assert.Equal(7, image.ReadPixels<ushort>()[0]));
    }

    [Fact]
    public void Stored_bytes_shared_by_References_count_once()
    {
        // A block of 1 MiB stored as it is (ratio 1) and copied 60 times by References, then three tiny blocks of 16 MiB. If each copy
        // counted its stored bytes, the copies would make room for the tiny blocks (60 MiB stored, ratio 2: 120 MiB allowed, 108 MiB
        // asked). The file has about 1 MiB: its blocks may decompress to twice that, or to the floor.
        var random = new Random(53);
        byte[] shared = new byte[1 << 20];
        random.NextBytes(shared);
        var (stored, compression) = Tiny.Value;
        long sharedAt = 1 << 16, tinyAt = sharedAt + shared.Length;
        string body = $"<Image uid=\"s\" geometry=\"1024:1024:1\" sampleFormat=\"UInt8\" location=\"attachment:{sharedAt}:{shared.Length}\" compression=\"zstd:{shared.Length}\"/>"
            + string.Concat(Enumerable.Repeat("<Reference ref=\"s\"/>", 59))
            + string.Concat(Enumerable.Range(0, 3).Select(i =>
                $"<Image geometry=\"{Width}:{Height}:1\" sampleFormat=\"UInt16\" location=\"attachment:{tinyAt + i * stored.Length}:{stored.Length}\" compression=\"{compression}\"/>"));
        byte[] bytes = Raw.File(body, [(sharedAt, shared), .. Enumerable.Range(0, 3).Select(i => (tinyAt + (long)i * stored.Length, stored))]);
        var ratio2 = XisfReadOptions.Default with { MaxDecompressionRatio = 2 };

        Assert.Equal("MaxDecompressionRatio", Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bytes, ratio2)).LimitName);
        using var noCap = Raw.Read(bytes, XisfReadOptions.Default with { MaxDecompressionRatio = 0 });
        Assert.Equal(63, noCap.Images.Count);
        Assert.Equal(shared, noCap.Images[59].ReadPixels<byte>());
        // The copies alone: 60 MiB from 1 MiB is above the floor and twice the file, refused as well.
        using var open = XisfFile.Open(new MemoryStream(bytes), ratio2);
        int read = 0;
        Assert.Throws<XisfLimitExceededException>(() => { foreach (var image in open.Images) { image.ReadPixels<byte>(); read++; } });
        Assert.Equal(16, read);   // 16 MiB: the floor
    }

    [Fact]
    public void The_blocks_of_a_distributed_unit_count_together()
    {
        using var folder = new TempFolder();
        var samples = new ushort[Width * Height];
        Array.Fill(samples, (ushort)9);
        var file = new XisfFile();
        for (int i = 0; i < 3; i++) file.Images.Add(XisfImage.Create<ushort>(samples, Width, Height, 1));
        file.SaveDistributed(folder.File("u.xish"), new XisfWriteOptions { Compression = new XisfCompression(XisfCompressionCodec.Zstd) });

        Assert.Equal("MaxDecompressionRatio", Assert.Throws<XisfLimitExceededException>(() => XisfFile.Read(folder.File("u.xish"))).LimitName);
        using var open = XisfFile.Open(folder.File("u.xish"));
        Assert.Equal(9, open.Images[0].ReadPixels<ushort>()[0]);
        Assert.Throws<XisfLimitExceededException>(() => open.Images[1].ReadPixels<ushort>());
        using var noCap = XisfFile.Read(folder.File("u.xish"), XisfReadOptions.Default with { MaxDecompressionRatio = 0 });
        Assert.All(noCap.Images, image => Assert.Equal(9, image.ReadPixels<ushort>()[0]));
    }

    public static TheoryData<XisfCompressionCodec, bool> Codecs()
    {
        var data = new TheoryData<XisfCompressionCodec, bool>();
        foreach (var codec in new[] { XisfCompressionCodec.Zlib, XisfCompressionCodec.Lz4, XisfCompressionCodec.Lz4Hc, XisfCompressionCodec.Zstd })
            foreach (bool shuffle in new[] { false, true })
                data.Add(codec, shuffle);
        return data;
    }

    [Theory]
    [MemberData(nameof(Codecs))]
    public async Task A_file_of_several_real_images_reads_with_every_codec(XisfCompressionCodec codec, bool shuffle)
    {
        // Six images of 8 MiB with noise, as the sky looks (48 MiB in all, above the floor), plus a compressed property: far from the ratio.
        var file = new XisfFile();
        var random = new Random(7);
        var images = new List<ushort[]>();
        for (int n = 0; n < 6; n++)
        {
            var samples = new ushort[2048 * 2048];
            for (int i = 0; i < samples.Length; i++) samples[i] = (ushort)(1000 + (i / 2048) % 50 + random.Next(0, 8));
            images.Add(samples);
            file.Images.Add(XisfImage.Create<ushort>(samples, 2048, 2048, 1));
        }
        file.Properties.Set("Test:Values", Enumerable.Range(0, 100_000).Select(i => (double)(i % 7)).ToArray());
        byte[] bytes = Raw.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0, Compression = new XisfCompression(codec, null, shuffle) });

        foreach (var options in new[] { XisfReadOptions.Default, XisfReadOptions.Untrusted })
        {
            using var read = Raw.Read(bytes, options);
            for (int n = 0; n < images.Count; n++) Assert.Equal(images[n], read.Images[n].ReadPixels<ushort>());
            using var open = await XisfFile.OpenAsync(new MemoryStream(bytes), options);
            for (int n = 0; n < images.Count; n++) Assert.Equal(images[n], await open.Images[n].ReadPixelsAsync<ushort>());
        }
    }
}
