using System.Runtime.InteropServices;
using Eleris.XisfNet.Blocks;

namespace Eleris.XisfNet.Tests;

/// <summary>
/// Issue #47: reading rows from a compressed block decodes each unit (a sub-block, or the block) once for a run of bands, reads only the
/// sub-blocks that cover the rows when it can, and stays within the read limits.
/// </summary>
public class CompressedRowsTests
{
    private const int Width = 200, Height = 100, Channels = 2;

    private static ushort[] Samples()
    {
        // Smooth, so that every codec shrinks it, with a little noise.
        var samples = new ushort[Width * Height * Channels];
        var random = new Random(47);
        for (int c = 0; c < Channels; c++)
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    samples[c * Width * Height + y * Width + x] = (ushort)(100 * c + x * 3 + y * 5 + random.Next(4));
        return samples;
    }

    /// <summary>A file of one planar UInt16 image, its block compressed, and where its stored block starts.</summary>
    private static (byte[] File, int BlockStart, int StoredLength, BlockCompression Compression) Build(
        string codec, bool shuffle, int maxSubblockSize, XisfChecksumAlgorithm checksum = XisfChecksumAlgorithm.None, ushort[]? samples = null)
    {
        samples ??= Samples();
        byte[] data = MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
        var (stored, compression) = BlockCompression.Compress(data, codec, 0, shuffle, 2, maxSubblockSize)!.Value;
        string sub = compression.FormatSubblocks() is { } s ? $" subblocks=\"{s}\"" : "";
        string sum = checksum == XisfChecksumAlgorithm.None ? "" : $" checksum=\"{Checksums.Name(checksum)}:{Checksums.Compute(checksum, stored)}\"";
        string xml = $"<Image geometry=\"{Width}:{Height}:{Channels}\" sampleFormat=\"UInt16\" location=\"attachment:4096:{stored.Length}\" "
            + $"compression=\"{compression.Format()}\"{sub}{sum}/>";
        return (Raw.File(xml, (4096, stored)), 4096, stored.Length, compression);
    }

    private static ushort[] Expected(ushort[] samples, int channel, int firstRow, int rows) =>
        samples[(channel * Width * Height + firstRow * Width)..(channel * Width * Height + (firstRow + rows) * Width)];

    [Theory]
    [InlineData("zlib", false, 0)]
    [InlineData("zlib", true, 0)]
    [InlineData("zlib", false, 3000)]
    [InlineData("zlib", true, 3000)]
    [InlineData("lz4", false, 0)]
    [InlineData("lz4", true, 3000)]
    [InlineData("lz4hc", false, 3000)]
    [InlineData("lz4hc", true, 0)]
    [InlineData("zstd", false, 0)]
    [InlineData("zstd", false, 3000)]
    [InlineData("zstd", false, 777)]
    [InlineData("zstd", true, 0)]
    [InlineData("zstd", true, 3000)]
    [InlineData("zstd", true, 777)]
    public async Task Bands_of_every_codec_read_back_in_any_order_and_repeated(string codec, bool shuffle, int subblockSize)
    {
        var samples = Samples();
        var (bytes, _, _, compression) = Build(codec, shuffle, subblockSize == 0 ? int.MaxValue : subblockSize, samples: samples);
        Assert.Equal(subblockSize != 0, compression.Subblocks is not null);
        using var file = XisfFile.Open(new MemoryStream(bytes));
        var image = file.Images[0];

        // In order, twice (the second pass is served from the unit kept), then backwards, then across channels, sync and async.
        for (int pass = 0; pass < 2; pass++)
            for (int row = 0; row < Height; row += 7)
            {
                int rows = Math.Min(7, Height - row);
                for (int channel = 0; channel < Channels; channel++)
                    Assert.Equal(Expected(samples, channel, row, rows), image.ReadRows<ushort>(channel, row, rows));
            }
        for (int row = Height - 1; row >= 0; row -= 9)
            Assert.Equal(Expected(samples, 1, row, 1), image.ReadRows<ushort>(1, row, 1));
        for (int row = 0; row < Height; row += 13)
        {
            int rows = Math.Min(13, Height - row);
            Assert.Equal(Expected(samples, 0, row, rows), await image.ReadRowsAsync<ushort>(0, row, rows));
            var destination = new ushort[rows * Width];
            await image.CopyRowsAsync<ushort>(1, row, rows, destination);
            Assert.Equal(Expected(samples, 1, row, rows), destination);
        }
        // All the rows at once, and the pixels, as before.
        Assert.Equal(Expected(samples, 1, 0, Height), image.ReadRows<ushort>(1, 0, Height));
        Assert.Equal(samples, image.ReadPixels<ushort>());
    }

    /// <summary>A seekable stream that counts the bytes read from it.</summary>
    private sealed class CountingStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes, writable: false);
        public long BytesRead { get; set; }
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _inner.Length;
        public override long Position { get => _inner.Position; set => _inner.Position = value; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => Count(_inner.Read(buffer, offset, count));
        public override int Read(Span<byte> buffer) => Count(_inner.Read(buffer));
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Count(await _inner.ReadAsync(buffer, cancellationToken));
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        private int Count(int n)
        {
            BytesRead += n;
            return n;
        }
    }

    [Theory]
    [InlineData("zlib", false)]
    [InlineData("zstd", true)]
    [InlineData("lz4", false)]
    public async Task A_run_of_bands_reads_the_stored_block_a_few_times_not_once_per_band(string codec, bool shuffle)
    {
        var (bytes, _, storedLength, _) = Build(codec, shuffle, int.MaxValue);
        foreach (bool async in new[] { false, true })
        {
            var stream = new CountingStream(bytes);
            using var file = XisfFile.Open(stream);
            long afterOpen = stream.BytesRead;
            for (int row = 0; row < Height; row += 5)
            {
                if (async) await file.Images[0].ReadRowsAsync<ushort>(1, row, 5);
                else file.Images[0].ReadRows<ushort>(1, row, 5);
            }
            // 20 bands: the block is decoded at most twice (the second request keeps it), not 20 times.
            Assert.True(stream.BytesRead - afterOpen <= 2L * storedLength, $"{stream.BytesRead - afterOpen} bytes read for a block of {storedLength}");
        }
    }

    [Theory]
    [InlineData("zlib")]
    [InlineData("zstd")]
    [InlineData("lz4hc")]
    public async Task Rows_read_only_the_sub_blocks_that_cover_them(string codec)
    {
        var samples = Samples();
        var (bytes, _, storedLength, compression) = Build(codec, false, 3000, samples: samples);
        Assert.True(compression.Subblocks!.Count > 20);
        var stream = new CountingStream(bytes);
        using var file = XisfFile.Open(stream);
        long afterOpen = stream.BytesRead;
        // The first row of channel 0: 400 bytes, inside the first sub-block.
        Assert.Equal(Expected(samples, 0, 0, 1), file.Images[0].ReadRows<ushort>(0, 0, 1));
        long first = stream.BytesRead - afterOpen;
        Assert.True(first < compression.Subblocks[0].Compressed + 1000 && first < storedLength / 5, $"{first} bytes read of {storedLength}");
        // The last row of the last channel: the last sub-block (or two).
        afterOpen = stream.BytesRead;
        Assert.Equal(Expected(samples, 1, Height - 1, 1), await file.Images[0].ReadRowsAsync<ushort>(1, Height - 1, 1));
        Assert.True(stream.BytesRead - afterOpen < storedLength / 5, $"{stream.BytesRead - afterOpen} bytes read of {storedLength}");
    }

    [Fact]
    public void A_shuffled_block_in_sub_blocks_is_decoded_whole_because_a_row_spans_all_of_them()
    {
        var samples = Samples();
        var (bytes, _, storedLength, compression) = Build("zstd", true, 3000, samples: samples);
        Assert.False(compression.DecodesByUnit);
        var stream = new CountingStream(bytes);
        using var file = XisfFile.Open(stream);
        long afterOpen = stream.BytesRead;
        Assert.Equal(Expected(samples, 0, 50, 1), file.Images[0].ReadRows<ushort>(0, 50, 1));
        Assert.True(stream.BytesRead - afterOpen >= storedLength);
    }

    [Fact]
    public void Only_blocks_of_several_sub_blocks_without_shuffling_are_decoded_by_unit()
    {
        var (_, _, _, compression) = Build("zlib", false, 3000);
        Assert.True(compression.DecodesByUnit);
        Assert.False(Build("zlib", true, 3000).Compression.DecodesByUnit);
        Assert.False(Build("zlib", false, int.MaxValue).Compression.DecodesByUnit);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3000)]
    public async Task The_checksum_is_verified_by_the_first_rows_whatever_sub_block_they_are_in(int subblockSize)
    {
        var (good, start, storedLength, _) = Build("zlib", false, subblockSize == 0 ? int.MaxValue : subblockSize, XisfChecksumAlgorithm.Sha256);
        using (var file = XisfFile.Open(new MemoryStream(good)))
        {
            Assert.Equal(Width, file.Images[0].ReadRows<ushort>(0, 0, 1).Length);
            Assert.Equal(Width, (await file.Images[0].ReadRowsAsync<ushort>(1, 99, 1)).Length);
        }

        // A byte damaged in the last sub-block, rows asked for in the first: the checksum says so.
        byte[] bad = (byte[])good.Clone();
        bad[start + storedLength - 5] ^= 0x5A;
        using (var file = XisfFile.Open(new MemoryStream(bad)))
            Assert.Throws<XisfChecksumException>(() => file.Images[0].ReadRows<ushort>(0, 0, 1));
        using (var file = XisfFile.Open(new MemoryStream(bad)))
            await Assert.ThrowsAsync<XisfChecksumException>(() => file.Images[0].ReadRowsAsync<ushort>(0, 0, 1));
        // The failure is not remembered as a success: a second try fails as well.
        using (var file = XisfFile.Open(new MemoryStream(bad)))
        {
            Assert.Throws<XisfChecksumException>(() => file.Images[0].ReadRows<ushort>(0, 0, 1));
            Assert.Throws<XisfChecksumException>(() => file.Images[0].ReadRows<ushort>(0, 0, 1));
        }
        using var unchecked_ = XisfFile.Open(new MemoryStream(bad), new XisfReadOptions { VerifyChecksums = false });
        // Damaged data with no checksum: an error of the codec or other samples, never a crash.
        try { unchecked_.Images[0].ReadRows<ushort>(0, 0, 1); }
        catch (XisfException) { }
    }

    [Fact]
    public void Damaged_sub_block_data_is_an_error_not_garbage()
    {
        var (bytes, start, _, compression) = Build("zstd", false, 3000);
        // Damage the first sub-block: its rows fail, those of other sub-blocks do not need it.
        for (int i = 0; i < Math.Min(16, (int)compression.Subblocks![0].Compressed); i++) bytes[start + i] = 0xFF;
        using var file = XisfFile.Open(new MemoryStream(bytes));
        Assert.ThrowsAny<XisfException>(() => file.Images[0].ReadRows<ushort>(0, 0, 1));
        Assert.Equal(Width, file.Images[0].ReadRows<ushort>(1, 99, 1).Length);
    }

    private static byte[] BombFile(string compression, string subblocks, int storedLength, long uncompressed) =>
        Raw.File($"<Image geometry=\"{uncompressed}:1:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:{storedLength}\" compression=\"{compression}\" "
            + $"subblocks=\"{subblocks}\"/>", (2048, new byte[storedLength]));

    [Fact]
    public async Task The_limits_hold_for_rows_of_sub_blocks()
    {
        // A ratio above the cap, in two sub-blocks: refused before a byte of the block is read or allocated.
        long half = 30_000_000;
        byte[] bomb = BombFile($"zstd:{2 * half}", $"2000,{half}:2000,{half}", 4000, 2 * half);
        using (var file = XisfFile.Open(new MemoryStream(bomb), XisfReadOptions.Untrusted with { MaxBlockSize = 256L << 20 }))
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            var e = Assert.Throws<XisfLimitExceededException>(() => file.Images[0].ReadRows<byte>(0, 0, 1));
            Assert.Equal("MaxDecompressionRatio", e.LimitName);
            e = await Assert.ThrowsAsync<XisfLimitExceededException>(() => file.Images[0].ReadRowsAsync<byte>(0, 0, 1));
            Assert.Equal("MaxDecompressionRatio", e.LimitName);
            Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 16 << 20, "the refusal allocated for the announced size");
        }
        // A sub-block that no zstd data of its size can decompress to.
        byte[] impossible = BombFile("zstd:100000000", "10,50000000:10,50000000", 20, 100_000_000);
        using (var file = XisfFile.Open(new MemoryStream(impossible), new XisfReadOptions()))
            Assert.Throws<XisfCompressionException>(() => file.Images[0].ReadRows<byte>(0, 0, 1));
        // A block larger than MaxBlockSize is refused when the file is opened.
        var (good, _, _, _) = Build("zlib", false, 3000);
        Assert.Throws<XisfLimitExceededException>(() => XisfFile.Open(new MemoryStream(good), XisfReadOptions.Default with { MaxBlockSize = 1000 }));
    }

    [Fact]
    public void Many_tiny_sub_blocks_cost_time_in_proportion_to_their_number()
    {
        // Sub-blocks of one byte, stored as they are: valid, and every ratio check passes. The feasibility of the sizes is checked once
        // per block, not once per sub-block read (which would be n times n steps): four times the sub-blocks must cost about four times
        // as much, not sixteen.
        static (byte[] File, byte[] Stored) Build(int n)
        {
            string subblocks = string.Join(':', Enumerable.Repeat("1,1", n));
            byte[] stored = Enumerable.Range(0, n).Select(i => (byte)i).ToArray();
            return (Raw.File($"<Image geometry=\"{n}:1:1\" sampleFormat=\"UInt8\" location=\"attachment:{4096 + subblocks.Length}:{n}\" "
                + $"compression=\"zlib:{n}\" subblocks=\"{subblocks}\"/>", (4096 + subblocks.Length, stored)), stored);
        }

        var files = new Dictionary<int, byte[]>();
        foreach (int n in new[] { 20_000, 80_000 })
        {
            var (bytes, expected) = Build(n);
            files[n] = bytes;
            using var file = XisfFile.Open(new MemoryStream(bytes));
            Assert.Equal(expected, file.Images[0].ReadRows<byte>(0, 0, 1));
        }

        Timing.AssertScales(n =>
        {
            using var file = XisfFile.Open(new MemoryStream(files[n]));
            file.Images[0].ReadRows<byte>(0, 0, 1);
        }, small: 20_000, large: 80_000, maxRatio: 10, floor: TimeSpan.FromMilliseconds(200));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_embedded_block_in_sub_blocks_is_checked_and_read_by_unit(bool damaged)
    {
        var samples = Samples();
        byte[] data = MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
        var (stored, compression) = BlockCompression.Compress(data, "zstd", 0, false, 1, 3000)!.Value;
        string digest = Checksums.Compute(XisfChecksumAlgorithm.Sha256, stored);
        if (damaged) stored[^3] ^= 0x33;
        string xml = $"<Image geometry=\"{Width}:{Height}:{Channels}\" sampleFormat=\"UInt16\" location=\"embedded\">"
            + $"<Data encoding=\"base64\" compression=\"{compression.Format()}\" subblocks=\"{compression.FormatSubblocks()}\" checksum=\"sha-256:{digest}\">"
            + Convert.ToBase64String(stored) + "</Data></Image>";
        using var opened = XisfFile.Open(new MemoryStream(Raw.File(xml)));
        if (damaged) Assert.Throws<XisfChecksumException>(() => opened.Images[0].ReadRows<ushort>(0, 0, 1));
        else Assert.Equal(Expected(samples, 1, 40, 3), opened.Images[0].ReadRows<ushort>(1, 40, 3));
    }

    [Fact]
    public void Reading_rows_can_be_cancelled_and_a_closed_file_does_not_serve_the_unit_it_kept()
    {
        var samples = Samples();
        var (bytes, _, _, _) = Build("zstd", false, int.MaxValue, samples: samples);
        var file = XisfFile.Open(new MemoryStream(bytes));
        var image = file.Images[0];
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => image.ReadRows<ushort>(0, 0, 1, cancelled.Token));
        for (int i = 0; i < 3; i++) Assert.Equal(Expected(samples, 0, 0, 1), image.ReadRows<ushort>(0, 0, 1));   // now kept
        file.Dispose();
        Assert.ThrowsAny<Exception>(() => image.ReadRows<ushort>(0, 0, 1));
    }

    [Fact]
    public void Two_images_read_in_turn_stay_correct()
    {
        var a = Samples();
        var b = Samples().Select(v => (ushort)(v ^ 0x1234)).ToArray();
        var first = Build("zlib", false, 3000, samples: a);
        var second = Build("zstd", false, int.MaxValue, samples: b);
        // Two images in one file: the blocks of the two files side by side.
        var storedA = first.File.AsSpan(first.BlockStart, first.StoredLength).ToArray();
        var storedB = second.File.AsSpan(second.BlockStart, second.StoredLength).ToArray();
        string Element(BlockCompression c, int position, int length) =>
            $"<Image geometry=\"{Width}:{Height}:{Channels}\" sampleFormat=\"UInt16\" location=\"attachment:{position}:{length}\" compression=\"{c.Format()}\""
            + (c.FormatSubblocks() is { } s ? $" subblocks=\"{s}\"" : "") + "/>";
        byte[] file = Raw.File(Element(first.Compression, 4096, storedA.Length) + Element(second.Compression, 4096 + storedA.Length, storedB.Length),
            (4096, storedA), (4096 + storedA.Length, storedB));
        using var opened = XisfFile.Open(new MemoryStream(file));
        for (int round = 0; round < 4; round++)
            for (int row = 0; row < Height; row += 20)
            {
                Assert.Equal(Expected(a, 0, row, 5), opened.Images[0].ReadRows<ushort>(0, row, 5));
                Assert.Equal(Expected(b, 1, row, 5), opened.Images[1].ReadRows<ushort>(1, row, 5));
            }
    }
}
