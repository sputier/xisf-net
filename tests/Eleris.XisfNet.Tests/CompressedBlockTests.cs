using System.Numerics;
using System.Runtime.InteropServices;
using Eleris.XisfNet.Blocks;
using Eleris.XisfNet.Compression;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #13: every codec of XISF 1.0, with and without byte shuffling, on read and write.</summary>
public class CompressedBlockTests
{
    private static readonly string[] CodecNames = ["zlib", "lz4", "lz4hc", "zstd"];

    public static TheoryData<XisfCompressionCodec, bool> Codecs()
    {
        var data = new TheoryData<XisfCompressionCodec, bool>();
        foreach (var codec in new[] { XisfCompressionCodec.Zlib, XisfCompressionCodec.Lz4, XisfCompressionCodec.Lz4Hc, XisfCompressionCodec.Zstd })
            foreach (bool shuffle in new[] { false, true })
                data.Add(codec, shuffle);
        return data;
    }

    private static string Name(XisfCompressionCodec codec) => codec switch
    {
        XisfCompressionCodec.Zlib => "zlib",
        XisfCompressionCodec.Lz4 => "lz4",
        XisfCompressionCodec.Lz4Hc => "lz4hc",
        _ => "zstd",
    };

    /// <summary>Smooth, compressible samples of any type.</summary>
    private static T[] Samples<T>(int count) where T : unmanaged
    {
        var items = new T[count];
        var rng = new Random(7);
        for (int i = 0; i < count; i++)
        {
            double v = Math.Round(100 + 50 * Math.Sin(i / 400.0)) + (i % 9 == 0 ? rng.Next(0, 2) : 0);
            object value = typeof(T) switch
            {
                var t when t == typeof(byte) => (byte)v,
                var t when t == typeof(ushort) => (ushort)(v * 10),
                var t when t == typeof(uint) => (uint)(v * 1000),
                var t when t == typeof(ulong) => (ulong)(v * 100000),
                var t when t == typeof(float) => (float)(v / 256),
                var t when t == typeof(double) => v / 256,
                var t when t == typeof(XisfComplex32) => new XisfComplex32((float)(v / 256), (float)(v / 512)),
                _ => new Complex(v / 256, v / 512),
            };
            items[i] = (T)value;
        }
        return items;
    }

    private static void RoundTripImage<T>(XisfCompressionCodec codec, bool shuffle, int? level = null) where T : unmanaged
    {
        T[] samples = Samples<T>(60 * 40 * 2);
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<T>(samples, 60, 40, 2));
        byte[] bytes = Seeds.Save(file, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256, MaxInlineBlockSize = 0, Compression = new XisfCompression(codec, level, shuffle) });

        using var read = Raw.Read(bytes);
        var block = read.Images[0].DataBlock!;
        int itemSize = Marshal.SizeOf<T>();
        string expected = Name(codec) + (shuffle && itemSize > 1 ? $"+sh:{samples.Length * itemSize}:{itemSize}" : $":{samples.Length * itemSize}");
        Assert.Equal(expected, block.CompressionAttribute);
        // Issue #43: the same type as XisfImage.Compression, without the level that a file does not record.
        Assert.Equal(new XisfCompression(codec, Shuffle: shuffle && itemSize > 1), block.Compression);
        Assert.True(block.Size < samples.Length * itemSize, $"{expected} did not make the block smaller.");
        Assert.Equal(samples, read.Images[0].ReadPixels<T>());

        using var open = XisfFile.Open(new MemoryStream(bytes));
        Assert.Equal(samples, open.Images[0].ReadPixels<T>());
    }

    [Theory]
    [MemberData(nameof(Codecs))]
    public void Every_codec_round_trips_every_sample_format(XisfCompressionCodec codec, bool shuffle)
    {
        RoundTripImage<byte>(codec, shuffle);
        RoundTripImage<ushort>(codec, shuffle);
        RoundTripImage<uint>(codec, shuffle);
        RoundTripImage<ulong>(codec, shuffle);
        RoundTripImage<float>(codec, shuffle);
        RoundTripImage<double>(codec, shuffle);
        RoundTripImage<XisfComplex32>(codec, shuffle);
        RoundTripImage<Complex>(codec, shuffle);
    }

    [Theory]
    [InlineData(XisfCompressionCodec.Zlib)]
    [InlineData(XisfCompressionCodec.Lz4Hc)]
    [InlineData(XisfCompressionCodec.Zstd)]
    [InlineData(XisfCompressionCodec.Lz4)]
    public void Every_level_of_the_scale_round_trips(XisfCompressionCodec codec)
    {
        foreach (int level in new[] { 1, 2, 25, 50, 99, 100 })
            RoundTripImage<ushort>(codec, true, level);
    }

    [Fact]
    public void The_neutral_level_is_mapped_linearly_onto_the_range_of_each_codec()
    {
        IBlockCodec zlib = BlockCodecs.Find("zlib")!, lz4hc = BlockCodecs.Find("lz4hc")!, zstd = BlockCodecs.Find("zstd")!, lz4 = BlockCodecs.Find("lz4")!;
        Assert.Equal([1, 9], new[] { BlockCodecs.NativeLevel(zlib, 1), BlockCodecs.NativeLevel(zlib, 100) });
        Assert.Equal([1, 12], new[] { BlockCodecs.NativeLevel(lz4hc, 1), BlockCodecs.NativeLevel(lz4hc, 100) });
        Assert.Equal([1, 9], new[] { BlockCodecs.NativeLevel(zstd, 1), BlockCodecs.NativeLevel(zstd, 100) });
        Assert.Equal(5, BlockCodecs.NativeLevel(zlib, 50));
        Assert.Equal(0, BlockCodecs.NativeLevel(lz4, 77));
        // The default of the codec when no level is given.
        Assert.Equal([6, 9, 3, 0], new[] { zlib, lz4hc, zstd, lz4 }.Select(c => BlockCodecs.NativeLevel(c, null)));
        // Monotonic, and always within the range.
        foreach (var codec in new[] { zlib, lz4hc, zstd })
        {
            int previous = 0;
            for (int level = 1; level <= 100; level++)
            {
                int native = BlockCodecs.NativeLevel(codec, level);
                Assert.InRange(native, codec.MinLevel, codec.MaxLevel);
                Assert.True(native >= previous);
                previous = native;
                // Mapping back and forth lands on the same native level.
                Assert.Equal(native, BlockCodecs.NativeLevel(codec, BlockCodecs.NeutralLevel(codec, native)));
            }
        }
        Assert.Null(BlockCodecs.NeutralLevel(lz4, 0));
    }

    [Fact]
    public void A_higher_level_does_not_make_the_block_larger_for_zlib_and_zstd()
    {
        var samples = Samples<ushort>(60 * 40 * 2);
        foreach (var codec in new[] { XisfCompressionCodec.Zlib, XisfCompressionCodec.Zstd, XisfCompressionCodec.Lz4Hc })
        {
            long Size(int level)
            {
                var file = new XisfFile();
                file.Images.Add(XisfImage.Create<ushort>(samples, 60, 40, 2));
                using var read = Raw.Read(Seeds.Save(file, new XisfWriteOptions { Compression = new XisfCompression(codec, level, true) }));
                return read.Images[0].DataBlock!.Size;
            }
            Assert.True(Size(100) <= Size(1) + 16, codec.ToString());
        }
    }

    [Fact]
    public void Data_that_does_not_shrink_is_stored_uncompressed()
    {
        byte[] noise = new byte[5000];
        new Random(3).NextBytes(noise);
        foreach (var codec in new[] { XisfCompressionCodec.Zlib, XisfCompressionCodec.Lz4, XisfCompressionCodec.Lz4Hc, XisfCompressionCodec.Zstd })
        {
            var file = new XisfFile();
            file.Images.Add(XisfImage.Create<byte>(noise, 100, 50));
            byte[] bytes = Seeds.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0, Compression = new XisfCompression(codec, null, true) });
            using var read = Raw.Read(bytes);
            Assert.Null(read.Images[0].DataBlock!.Compression);
            Assert.Equal(5000, read.Images[0].DataBlock!.Size);
            Assert.Equal(noise, read.Images[0].ReadPixels<byte>());
            Assert.DoesNotContain("XISF:CompressionCodecs", Raw.HeaderOf(bytes));
        }
    }

    [Fact]
    public void An_image_chooses_its_codec_and_can_opt_out_of_the_one_of_the_file()
    {
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(Samples<ushort>(2400), 60, 40));
        file.Images.Add(XisfImage.Create<ushort>(Samples<ushort>(2400), 60, 40));
        file.Images.Add(XisfImage.Create<ushort>(Samples<ushort>(2400), 60, 40));
        file.Images[1].Compression = XisfCompression.None;
        file.Images[2].Compression = new XisfCompression(XisfCompressionCodec.Zstd, 90, true);
        byte[] bytes = Seeds.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0, Compression = XisfCompression.Zlib });

        using var read = Raw.Read(bytes);
        Assert.Equal("zlib:4800", read.Images[0].DataBlock!.CompressionAttribute);
        Assert.Null(read.Images[1].DataBlock!.Compression);
        Assert.Equal("zstd+sh:4800:2", read.Images[2].DataBlock!.CompressionAttribute);
        // A compression that was not set for the file applies to the image alone.
        using var alone = Raw.Read(Seeds.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0 }));
        Assert.Null(alone.Images[0].DataBlock!.Compression);
        Assert.Equal("zstd+sh:4800:2", alone.Images[2].DataBlock!.CompressionAttribute);
        Assert.Equal(read.Images[2].ReadPixels<ushort>(), read.Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void The_compression_is_described_in_the_metadata_of_the_file()
    {
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(Samples<ushort>(2400), 60, 40));
        byte[] bytes = Seeds.Save(file, new XisfWriteOptions { Compression = new XisfCompression(XisfCompressionCodec.Zstd, 26, true) });
        using var read = Raw.Read(bytes);
        Assert.Equal("zstd+sh", read.Metadata.GetValue<string>("XISF:CompressionCodecs"));
        Assert.Equal(26, read.Metadata.GetValue<int>("XISF:CompressionLevel"));

        // Saved again without compression, the description of the previous file is gone.
        read.Images[0].Compression = XisfCompression.None;
        using var again = Raw.Read(Seeds.Save(read));
        Assert.False(again.Metadata.TryGetValue<string>("XISF:CompressionCodecs", out _));
        Assert.False(again.Metadata.TryGetValue<int>("XISF:CompressionLevel", out _));

        // lz4 has no level.
        var lz4 = new XisfFile();
        lz4.Images.Add(XisfImage.Create<ushort>(Samples<ushort>(2400), 60, 40));
        using var lz4Read = Raw.Read(Seeds.Save(lz4, new XisfWriteOptions { Compression = XisfCompression.Lz4 }));
        Assert.Equal("lz4+sh", lz4Read.Metadata.GetValue<string>("XISF:CompressionCodecs"));
        Assert.False(lz4Read.Metadata.TryGetValue<int>("XISF:CompressionLevel", out _));

        // Section 11.4.2: no level when the blocks are compressed with different codecs, even at one level.
        var mixed = new XisfFile();
        mixed.Images.Add(XisfImage.Create<ushort>(Samples<ushort>(2400), 60, 40));
        mixed.Images.Add(XisfImage.Create<ushort>(Samples<ushort>(2400), 60, 40));
        mixed.Images[1].Compression = new XisfCompression(XisfCompressionCodec.Zlib, 26, true);
        using var mixedRead = Raw.Read(Seeds.Save(mixed, new XisfWriteOptions { Compression = new XisfCompression(XisfCompressionCodec.Zstd, 26, true) }));
        Assert.Equal("zstd+sh,zlib+sh", mixedRead.Metadata.GetValue<string>("XISF:CompressionCodecs"));
        Assert.False(mixedRead.Metadata.TryGetValue<int>("XISF:CompressionLevel", out _));
    }

    [Fact]
    public void The_blocks_of_properties_are_compressed_with_the_item_size_of_their_elements()
    {
        double[] vector = Enumerable.Range(0, 800).Select(i => 1000.0 + i * 0.5).ToArray();
        var file = new XisfFile();
        file.Properties.Set(new XisfProperty("V", vector));
        byte[] bytes = Seeds.Save(file, new XisfWriteOptions { Compression = XisfCompression.Zstd, MaxInlineBlockSize = 0, ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1 });
        Assert.Contains("compression=\"zstd+sh:6400:8\"", Raw.HeaderOf(bytes));
        using var read = Raw.Read(bytes);
        Assert.Equal(vector, read.Properties.GetValue<double[]>("V"));
    }

    [Fact]
    public void Compression_options_are_validated()
    {
        var file = new XisfFile();
        Assert.Throws<ArgumentOutOfRangeException>(() => Seeds.Save(file, new XisfWriteOptions { Compression = new XisfCompression(XisfCompressionCodec.Zlib, 0) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Seeds.Save(file, new XisfWriteOptions { Compression = new XisfCompression(XisfCompressionCodec.Zlib, 101) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Seeds.Save(file, new XisfWriteOptions { Compression = new XisfCompression((XisfCompressionCodec)99) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => XisfImage.Create<byte>(new byte[4], 2, 2).Compression = new XisfCompression(XisfCompressionCodec.Zlib, -1));
    }

    [Fact]
    public async Task The_asynchronous_save_compresses_too()
    {
        var samples = Samples<float>(2400);
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<float>(samples, 60, 40));
        using var stream = new MemoryStream();
        await file.SaveAsync(stream, new XisfWriteOptions { Compression = XisfCompression.Lz4Hc });
        using var read = Raw.Read(stream.ToArray());
        Assert.Equal("lz4hc+sh:9600:4", read.Images[0].DataBlock!.CompressionAttribute);
        Assert.Equal(samples, await read.Images[0].ReadPixelsAsync<float>());
    }

    [Fact]
    public void A_compressed_file_can_be_saved_again_with_another_codec()
    {
        var samples = Samples<ushort>(2400);
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(samples, 60, 40));
        byte[] first = Seeds.Save(file, new XisfWriteOptions { Compression = XisfCompression.Lz4 });
        foreach (var opened in new[] { Raw.Read(first), XisfFile.Open(new MemoryStream(first)) })
        {
            using (opened)
            {
                using var second = Raw.Read(Seeds.Save(opened, new XisfWriteOptions { Compression = XisfCompression.Zstd }));
                Assert.StartsWith("zstd+sh", second.Images[0].DataBlock!.CompressionAttribute);
                Assert.Equal(samples, second.Images[0].ReadPixels<ushort>());
                using var third = Raw.Read(Seeds.Save(opened));
                Assert.Null(third.Images[0].DataBlock!.Compression);
                Assert.Equal(samples, third.Images[0].ReadPixels<ushort>());
            }
        }
    }

    // ---- Sub-blocks and item sizes, on the block ----

    private static byte[] SmoothBytes(int length)
    {
        var data = new byte[length];
        for (int i = 0; i < length; i++) data[i] = (byte)(i / 40);
        return data;
    }

    private static byte[] Decompress((byte[] Data, BlockCompression Compression) block) =>
        BlockCompression.Parse(block.Compression.Format(), block.Compression.FormatSubblocks(), "test", new XisfReadOptions()).Decompress(block.Data, "test", XisfReadOptions.Default);

    [Theory]
    [InlineData("zlib", false, 1)]
    [InlineData("zlib", true, 3)]
    [InlineData("lz4", true, 5)]
    [InlineData("lz4hc", true, 7)]
    [InlineData("lz4hc", false, 1)]
    [InlineData("zstd", true, 2)]
    [InlineData("zstd", true, 16)]
    [InlineData("zstd", false, 1)]
    public void A_block_over_the_sub_block_size_is_split_and_read_back(string codec, bool shuffle, int itemSize)
    {
        byte[] data = SmoothBytes(10_007);
        var (stored, compression) = BlockCompression.Compress(data, codec, 0, shuffle, itemSize, maxSubblockSize: 1000)!.Value;
        Assert.NotNull(compression.Subblocks);
        Assert.Equal(11, compression.Subblocks!.Count);
        Assert.Equal(10_007, compression.Subblocks.Sum(s => s.Uncompressed));
        Assert.Equal(stored.Length, compression.Subblocks.Sum(s => s.Compressed));
        if (shuffle && itemSize > 1)
            Assert.All(compression.Subblocks.SkipLast(1), s => Assert.Equal(0, s.Uncompressed % itemSize));
        Assert.Equal(data, Decompress((stored, compression)));
        Assert.Equal($"{codec}{(shuffle && itemSize > 1 ? $"+sh:10007:{itemSize}" : ":10007")}", compression.Format());
    }

    [Fact]
    public void A_sub_block_that_does_not_shrink_is_stored_as_it_is()
    {
        // Compressible, noise, compressible: the middle sub-block has equal sizes.
        byte[] data = new byte[3000];
        new Random(5).NextBytes(data.AsSpan(1000, 1000));
        foreach (string codec in CodecNames)
        {
            var (stored, compression) = BlockCompression.Compress(data, codec, 0, shuffle: false, 1, maxSubblockSize: 1000)!.Value;
            Assert.Equal(3, compression.Subblocks!.Count);
            Assert.Equal((1000L, 1000L), compression.Subblocks[1]);
            Assert.True(compression.Subblocks[0].Compressed < 1000);
            Assert.Equal(data, Decompress((stored, compression)));
        }
    }

    [Fact]
    public void Compression_that_makes_the_block_larger_gives_nothing()
    {
        byte[] noise = new byte[3000];
        new Random(5).NextBytes(noise);
        foreach (string codec in CodecNames)
            Assert.Null(BlockCompression.Compress(noise, codec, 0, true, 4, maxSubblockSize: 1000));
        Assert.Null(BlockCompression.Compress([], "zlib", 0, false, 1));
    }

    [Theory]
    [InlineData("lz4")]
    [InlineData("zstd")]
    [InlineData("zlib")]
    public void Any_layout_of_sub_blocks_is_read_and_the_shuffling_covers_the_whole_block(string codec)
    {
        // What another writer does: the block is shuffled whole, then cut at sizes that are not multiples of the item size.
        byte[] data = SmoothBytes(1003);
        byte[] shuffled = new byte[data.Length];
        ByteShuffling.Shuffle(data, shuffled, 4);
        IBlockCodec c = BlockCodecs.Find(codec)!;
        int[] cuts = [3, 500, 1, 499];
        var pieces = new List<byte[]>();
        int offset = 0;
        foreach (int cut in cuts)
        {
            pieces.Add(c.Compress(shuffled.AsSpan(offset, cut), c.DefaultLevel));
            offset += cut;
        }
        byte[] stored = pieces.SelectMany(p => p).ToArray();
        string subblocks = string.Join(':', pieces.Zip(cuts, (p, u) => $"{p.Length},{u}"));
        var parsed = BlockCompression.Parse($"{codec}+sh:1003:4", subblocks, "test", new XisfReadOptions());
        Assert.Equal(data, parsed.Decompress(stored, "test", XisfReadOptions.Default));
    }

    [Theory]
    [InlineData("lz4")]
    [InlineData("lz4hc")]
    [InlineData("zstd")]
    [InlineData("zlib")]
    public void A_stored_sub_block_of_equal_sizes_is_read_for_every_codec(string codec)
    {
        byte[] raw = Enumerable.Range(0, 64).Select(i => (byte)(i * 7)).ToArray();
        IBlockCodec c = BlockCodecs.Find(codec)!;
        byte[] first = c.Compress(new byte[200], c.DefaultLevel);
        byte[] stored = [.. first, .. raw];
        var parsed = BlockCompression.Parse($"{codec}:264", $"{first.Length},200:64,64", "test", new XisfReadOptions());
        Assert.Equal([.. new byte[200], .. raw], parsed.Decompress(stored, "test", XisfReadOptions.Default));
    }

    [Fact]
    public void Item_sizes_that_leave_trailing_bytes_round_trip_in_a_file()
    {
        // 61 pixels of 3 bytes do not exist; build the shuffled block by hand: 1003 bytes, item size 3 (1 trailing byte) and 7 (3 trailing).
        byte[] data = SmoothBytes(1003);
        foreach (string codec in CodecNames)
            foreach (int itemSize in new[] { 3, 7, 24 })
            {
                var (stored, compression) = BlockCompression.Compress(data, codec, 0, true, itemSize)!.Value;
                string attribute = compression.Format();
                Assert.EndsWith($":{itemSize}", attribute);
                byte[] file = Raw.File($"<Image geometry=\"1003:1:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:{stored.Length}\" compression=\"{attribute}\"/>",
                    (2048, stored));
                using var read = Raw.Read(file);
                Assert.Equal(data, read.Images[0].ReadPixels<byte>());
            }
    }

    [Fact]
    public void A_big_endian_shuffled_block_is_unshuffled_then_swapped()
    {
        ushort[] values = Enumerable.Range(0, 600).Select(i => (ushort)(i * 3)).ToArray();
        byte[] big = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
        {
            big[i * 2] = (byte)(values[i] >> 8);
            big[i * 2 + 1] = (byte)values[i];
        }
        foreach (string codec in CodecNames)
        {
            var (stored, compression) = BlockCompression.Compress(big, codec, 0, true, 2)!.Value;
            byte[] file = Raw.File(
                $"<Image geometry=\"600:1:1\" sampleFormat=\"UInt16\" location=\"attachment:2048:{stored.Length}\" compression=\"{compression.Format()}\" byteOrder=\"big\"/>",
                (2048, stored));
            using var read = Raw.Read(file);
            Assert.Equal(values, read.Images[0].ReadPixels<ushort>());
        }
    }

    [Theory]
    [MemberData(nameof(Codecs))]
    public void A_file_with_sub_blocks_is_written_and_read(XisfCompressionCodec codec, bool shuffle)
    {
        var samples = Samples<ushort>(60 * 40 * 3);
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(samples, 60, 40, 3));
        byte[] bytes = Seeds.Save(file, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha512, MaxInlineBlockSize = 0, Compression = new XisfCompression(codec, null, shuffle), MaxSubblockSize = 1001 });
        Assert.Contains("subblocks=\"", Raw.HeaderOf(bytes));
        foreach (var read in new[] { Raw.Read(bytes), XisfFile.Open(new MemoryStream(bytes)) })
        {
            using (read)
                Assert.Equal(samples, read.Images[0].ReadPixels<ushort>());
        }
    }

    [Fact]
    public void Sub_blocks_that_announce_more_compressed_bytes_than_the_block_holds_are_refused()
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File(
            "<Image geometry=\"1000000:1:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:20\" compression=\"lz4:1000000\" subblocks=\"5000,1000000\"/>",
            (2048, new byte[20]))).Images[0].ReadPixels<byte>());
        Assert.Contains("hold", e.Message);
    }

    [Fact]
    public void The_requested_level_is_the_one_recorded()
    {
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(Samples<ushort>(2400), 60, 40));
        using var read = Raw.Read(Seeds.Save(file, new XisfWriteOptions { Compression = new XisfCompression(XisfCompressionCodec.Zlib, 50) }));
        Assert.Equal(50, read.Metadata.GetValue<int>("XISF:CompressionLevel"));
    }

    // ---- Malformed data ----

    private static byte[] FileWith(string codecAttribute, byte[] stored, int pixels) =>
        Raw.File($"<Image geometry=\"{pixels}:1:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:{stored.Length}\" compression=\"{codecAttribute}\"/>", (2048, stored));

    [Theory]
    [InlineData("zlib")]
    [InlineData("lz4")]
    [InlineData("lz4hc")]
    [InlineData("zstd")]
    public void Corrupt_compressed_data_is_an_XisfCompressionException(string codec)
    {
        byte[] data = SmoothBytes(4000);
        var (stored, _) = BlockCompression.Compress(data, codec, 0, false, 1)!.Value;
        // Truncated.
        Assert.Throws<XisfCompressionException>(() => Raw.Read(FileWith($"{codec}:4000", stored[..(stored.Length / 2)], 4000)).Images[0].ReadPixels<byte>());
        // Cut at the first byte.
        Assert.Throws<XisfCompressionException>(() => Raw.Read(FileWith($"{codec}:4000", stored[..1], 4000)).Images[0].ReadPixels<byte>());
        // Noise.
        byte[] noise = new byte[200];
        new Random(11).NextBytes(noise);
        noise[0] = 0xFF;
        Assert.Throws<XisfCompressionException>(() => Raw.Read(FileWith($"{codec}:4000", noise, 4000)).Images[0].ReadPixels<byte>());
        // The same through a shuffled block.
        var (shuffled, _) = BlockCompression.Compress(data, codec, 0, true, 4)!.Value;
        Assert.Throws<XisfCompressionException>(() => Raw.Read(FileWith($"{codec}+sh:4000:4", shuffled[..(shuffled.Length / 2)], 4000)).Images[0].ReadPixels<byte>());
    }

    [Theory]
    [InlineData("zlib")]
    [InlineData("lz4")]
    [InlineData("lz4hc")]
    [InlineData("zstd")]
    public void A_declared_size_that_differs_from_the_data_is_an_XisfCompressionException(string codec)
    {
        byte[] data = SmoothBytes(4000);
        var (stored, _) = BlockCompression.Compress(data, codec, 0, false, 1)!.Value;
        foreach (int declared in new[] { 3999, 4001, 3000, 5000 })
            Assert.Throws<XisfCompressionException>(() => Raw.Read(FileWith($"{codec}:{declared}", stored, declared)).Images[0].ReadPixels<byte>());
    }

    [Theory]
    [InlineData("zlib")]
    [InlineData("lz4")]
    [InlineData("lz4hc")]
    [InlineData("zstd")]
    public void A_block_that_announces_more_than_its_codec_can_produce_is_refused_before_allocation(string codec)
    {
        // 20 bytes cannot decompress to 1 GB with any codec of XISF.
        byte[] stored = new byte[20];
        var e = Assert.Throws<XisfCompressionException>(() => Raw.Read(FileWith($"{codec}:1000000000", stored, 1_000_000_000)).Images[0].ReadPixels<byte>());
        Assert.Contains("cannot decompress", e.Message);
        // The same for a sub-block.
        var sub = Raw.File($"<Image geometry=\"1000000000:1:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:20\" compression=\"{codec}:1000000000\" subblocks=\"20,1000000000\"/>",
            (2048, stored));
        Assert.Throws<XisfCompressionException>(() => Raw.Read(sub).Images[0].ReadPixels<byte>());
    }

    [Fact]
    public void The_bound_of_each_codec_holds_for_the_most_compressible_data()
    {
        byte[] zeros = new byte[8_000_000];
        foreach (string name in CodecNames)
        {
            IBlockCodec codec = BlockCodecs.Find(name)!;
            byte[] compressed = codec.Compress(zeros, codec.MaxLevel);
            Assert.True(codec.MaxDecompressedSize(compressed.Length) >= zeros.Length, name);
            Assert.Equal(zeros, BlockCompression.Parse($"{name}:{zeros.Length}", null, "t", new XisfReadOptions()).Decompress(compressed, "t", XisfReadOptions.Default));
        }
        // lz4: about 255 to 1; zstd: 4 bytes of a run-length block stand for 128 KiB.
        Assert.Equal(255_000, BlockCodecs.Find("lz4")!.MaxDecompressedSize(1000));
        Assert.Equal(255_000, BlockCodecs.Find("lz4hc")!.MaxDecompressedSize(1000));
        Assert.Equal(1000L * 32768 + 131072, BlockCodecs.Find("zstd")!.MaxDecompressedSize(1000));
        Assert.Equal(long.MaxValue, BlockCodecs.Find("lz4")!.MaxDecompressedSize(long.MaxValue / 2));
        Assert.Equal(long.MaxValue, BlockCodecs.Find("zstd")!.MaxDecompressedSize(long.MaxValue / 2));
    }

    [Fact]
    public void A_zstd_frame_whose_content_size_differs_from_the_declared_size_is_refused()
    {
        byte[] frame = ZstdEncoder.Compress(SmoothBytes(100));
        Assert.Throws<XisfCompressionException>(() => Raw.Read(FileWith("zstd:99", frame, 99)).Images[0].ReadPixels<byte>());
        Assert.Throws<XisfCompressionException>(() => Raw.Read(FileWith("zstd:101", frame, 101)).Images[0].ReadPixels<byte>());
        Assert.Equal(SmoothBytes(100), Raw.Read(FileWith("zstd:100", frame, 100)).Images[0].ReadPixels<byte>());
    }

    [Fact]
    public void Several_zstd_frames_and_unknown_content_sizes_are_read()
    {
        byte[] a = SmoothBytes(100), b = SmoothBytes(50);
        byte[] frames = [.. ZstdEncoder.Compress(a, 3, true), .. ZstdEncoder.Compress(b)];
        using var read = Raw.Read(FileWith("zstd:150", frames, 150));
        Assert.Equal([.. a, .. b], read.Images[0].ReadPixels<byte>());
    }

    [Fact]
    public void An_unknown_codec_makes_the_block_unavailable_and_the_file_opens()
    {
        foreach (string codec in new[] { "lzma:8", "zstd2:8", "lzma+sh:8:2", "LZ4:8", "bzip2:8" })
        {
            using var file = Raw.Read(Raw.File(
                $"<Image geometry=\"8:1:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:8\" compression=\"{codec}\"/><Property id=\"P\" type=\"Int32\" value=\"5\"/>",
                (2048, new byte[8])));
            Assert.Equal(5, file.Properties.GetValue<int>("P"));
            Assert.False(file.Images[0].DataBlock is null);
            Assert.Throws<XisfCompressionException>(() => file.Images[0].ReadPixels<byte>());
            // Saved again, the block is copied as it was stored.
            using var again = Raw.Read(Seeds.Save(file));
            Assert.Equal(codec, again.Images[0].DataBlock!.CompressionAttribute);
        }
    }

    [Fact]
    public void The_attributes_of_the_compression_are_validated()
    {
        foreach (string attribute in new[] { "zstd", "zstd:", "zstd:-1", "zstd+sh:8", "zstd:8:2", "lz4+sh:8:0", "lz4+sh:8:2000", "lz4+sh:8:x" })
            Assert.Throws<XisfException>(() => Raw.Read(FileWith(attribute, new byte[8], 8)));
    }
}
