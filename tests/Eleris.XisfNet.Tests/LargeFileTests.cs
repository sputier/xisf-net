using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Eleris.XisfNet.Tests;

/// <summary>
/// A seekable stream that fakes a file of gigabytes: a real header, then an attached block whose bytes are computed from their position,
/// so that nothing is written to the disk.
/// </summary>
internal sealed class SyntheticFileStream : Stream
{
    private readonly byte[] _head;
    private long _position;

    public SyntheticFileStream(string imageAttributes, long blockPosition, long blockSize)
    {
        string xml = $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><xisf version=\"1.0\" xmlns=\"{Raw.Ns}\">"
            + $"<Image {imageAttributes} location=\"attachment:{blockPosition}:{blockSize}\"/></xisf>";
        byte[] header = Encoding.UTF8.GetBytes(xml);
        _head = new byte[blockPosition];
        "XISF0100"u8.CopyTo(_head);
        BinaryPrimitives.WriteUInt32LittleEndian(_head.AsSpan(8), (uint)header.Length);
        header.CopyTo(_head, 16);
        BlockPosition = blockPosition;
        Length = blockPosition + blockSize;
    }

    public long BlockPosition { get; }

    /// <summary>The byte of the block at an offset from its start.</summary>
    public static byte ByteAt(long offset) => (byte)(((ulong)offset * 2654435761UL) >> 20);

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length { get; }
    public override long Position { get => _position; set => _position = value; }
    public override void Flush() { }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        int n = (int)Math.Min(buffer.Length, Math.Max(0, Length - _position));
        for (int i = 0; i < n; i++)
        {
            long p = _position + i;
            buffer[i] = p < BlockPosition ? _head[p] : ByteAt(p - BlockPosition);
        }
        _position += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) =>
        _position = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => _position + offset, _ => Length + offset };

    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>Issue #16: images too large for an array, read by rows; rows of ordinary images; non-seekable streams.</summary>
public class LargeFileTests
{
    private static readonly XisfReadOptions Large = new() { MaxPixelCount = 1L << 40 };

    // 50000 x 50000 bytes: 2.5 billion samples, more than an array holds.
    private static SyntheticFileStream Gray8() => new("geometry=\"50000:50000:1\" sampleFormat=\"UInt8\"", 4096, 50000L * 50000);

    [Fact]
    public void An_image_of_more_samples_than_an_array_is_refused_by_default_and_opened_with_a_higher_limit()
    {
        var e = Assert.Throws<XisfLimitExceededException>(() => XisfFile.Open(Gray8()));
        Assert.Equal("MaxPixelCount", e.LimitName);
        using var file = XisfFile.Open(Gray8(), Large);
        var image = file.Images[0];
        Assert.Equal(2_500_000_000L, image.SampleCount);
        Assert.Equal(50000, image.RowCount);
        Assert.Throws<InvalidOperationException>(() => image.ReadPixels<byte>());
        Assert.Throws<InvalidOperationException>(() => image.ReadChannel<byte>(0));
    }

    [Fact]
    public async Task Rows_past_two_gibibytes_are_read_without_loading_the_image()
    {
        using var file = XisfFile.Open(Gray8(), Large);
        var image = file.Images[0];
        long firstRow = 49_990;
        byte[] rows = image.ReadRows<byte>(0, firstRow, 10);
        Assert.Equal(500_000, rows.Length);
        for (int i = 0; i < rows.Length; i += 4_999)
            Assert.Equal(SyntheticFileStream.ByteAt(firstRow * 50000 + i), rows[i]);
        Assert.Equal(SyntheticFileStream.ByteAt(2_500_000_000L - 1), rows[^1]);

        var asyncRows = new byte[100_000];
        await image.CopyRowsAsync<byte>(0, 43_000, 2, asyncRows);
        Assert.Equal(SyntheticFileStream.ByteAt(43_000L * 50000 + 99_999), asyncRows[99_999]);
        Assert.Equal(rows, await image.ReadRowsAsync<byte>(0, firstRow, 10));
        Assert.Empty(image.ReadRows<byte>(0, 50_000, 0));
    }

    [Fact]
    public void Rows_of_a_large_image_of_two_channels_in_normal_order_pick_their_channel()
    {
        // 40000 x 30000 pixels of 2 channels of 16 bits, interleaved, big-endian: 4.8 GB.
        var stream = new SyntheticFileStream("geometry=\"40000:30000:2\" sampleFormat=\"UInt16\" pixelStorage=\"Normal\" byteOrder=\"big\"", 4096, 40000L * 30000 * 4);
        using var file = XisfFile.Open(stream, Large);
        var image = file.Images[0];
        long row = 29_999;
        ushort[] channel1 = image.ReadRows<ushort>(1, row, 1);
        Assert.Equal(40000, channel1.Length);
        foreach (int x in new[] { 0, 1, 12_345, 39_999 })
        {
            long sample = (row * 40000 + x) * 2 + 1;
            Assert.Equal((ushort)((SyntheticFileStream.ByteAt(sample * 2) << 8) | SyntheticFileStream.ByteAt(sample * 2 + 1)), channel1[x]);
        }
        ushort[] channel0 = image.ReadRows<ushort>(0, 0, 1);
        long first = 0;
        Assert.Equal((ushort)((SyntheticFileStream.ByteAt(first * 2) << 8) | SyntheticFileStream.ByteAt(first * 2 + 1)), channel0[0]);
    }

    [Fact]
    public void Rows_of_a_large_planar_image_pick_the_plane_of_the_channel()
    {
        // 3 planes of 20000 x 30000 floats: 7.2 GB.
        var stream = new SyntheticFileStream("geometry=\"20000:30000:3\" sampleFormat=\"UInt32\"", 4096, 20000L * 30000 * 3 * 4);
        using var file = XisfFile.Open(stream, Large);
        uint[] rows = file.Images[0].ReadRows<uint>(2, 29_998, 2);
        long sample = 2L * 20000 * 30000 + 29_998L * 20000 + 5;
        uint expected = BitConverter.ToUInt32([.. Enumerable.Range(0, 4).Select(k => SyntheticFileStream.ByteAt(sample * 4 + k))]);
        Assert.Equal(expected, rows[5]);
        Assert.Equal(40_000, rows.Length);
    }

    [Fact]
    public void The_rows_asked_for_are_checked()
    {
        using var file = XisfFile.Open(Gray8(), Large);
        var image = file.Images[0];
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadRows<byte>(0, -1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadRows<byte>(0, 50_001, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadRows<byte>(0, 49_999, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadRows<byte>(0, 0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadRows<byte>(1, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadRows<byte>(0, 0, 50_000));
        Assert.Throws<ArgumentException>(() => image.CopyRows<byte>(0, 0, 2, new byte[99_999]));
        Assert.Throws<InvalidOperationException>(() => image.ReadRows<float>(0, 0, 1));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => image.ReadRows<byte>(0, 0, 1, cancelled.Token));
    }

    [Fact]
    public async Task A_row_range_of_a_file_cut_short_is_a_truncation_error()
    {
        // The block says 2.5 GB, the stream holds the header and 1 MB: refused when the file is opened, as any block beyond the file.
        var truncated = new SyntheticFileStream("geometry=\"50000:50000:1\" sampleFormat=\"UInt8\"", 4096, 50000L * 50000);
        using var cut = new TruncatedStream(truncated, 4096 + (1 << 20));
        await Assert.ThrowsAsync<XisfException>(() => XisfFile.OpenAsync(cut, Large));
    }

    private sealed class TruncatedStream(Stream inner, long length) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, (int)Math.Min(count, Math.Max(0, length - inner.Position)));
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // ---- Rows of ordinary images ----

    private static XisfFile Sample(XisfPixelStorage layout, XisfWriteOptions? options, out ushort[] planar)
    {
        // 7 x 5 x 3 image, in a layout of its own.
        planar = [.. Enumerable.Range(0, 7 * 5 * 3).Select(i => (ushort)(i * 37 + 5))];
        var samples = layout == XisfPixelStorage.Planar ? planar : Interleave(planar, 7 * 5, 3);
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(samples, [7, 5], 3, layout));
        return file;
    }

    private static ushort[] Interleave(ushort[] planar, int pixels, int channels) =>
        [.. Enumerable.Range(0, pixels * channels).Select(i => planar[i % channels * pixels + i / channels])];

    public static TheoryData<XisfPixelStorage, bool, bool> Layouts => new()
    {
        { XisfPixelStorage.Planar, false, false }, { XisfPixelStorage.Normal, false, false },
        { XisfPixelStorage.Planar, true, false }, { XisfPixelStorage.Normal, true, false },
        { XisfPixelStorage.Normal, false, true }, { XisfPixelStorage.Planar, true, true },
    };

    [Theory]
    [MemberData(nameof(Layouts))]
    public async Task Rows_equal_the_same_rows_of_the_channel_read_whole(XisfPixelStorage layout, bool compressed, bool checksummed)
    {
        var options = new XisfWriteOptions { Compression = compressed ? XisfCompression.Zstd : null, ChecksumAlgorithm = checksummed ? XisfChecksumAlgorithm.Sha256 : XisfChecksumAlgorithm.None, MaxInlineBlockSize = 0 };
        var written = Sample(layout, options, out var planar);
        var bytes = Raw.Save(written, options);
        using var opened = XisfFile.Open(new MemoryStream(bytes));
        foreach (var image in new[] { opened.Images[0], written.Images[0] })
            for (int channel = 0; channel < 3; channel++)
            {
                ushort[] expected = planar[(channel * 35)..((channel + 1) * 35)];
                Assert.Equal(expected[14..35], image.ReadRows<ushort>(channel, 2, 3));
                Assert.Equal(expected[..7], image.ReadRows<ushort>(channel, 0, 1));
                Assert.Equal(expected, image.ReadRows<ushort>(channel, 0, 5));
                Assert.Equal(expected[21..28], await image.ReadRowsAsync<ushort>(channel, 3, 1));
                var span = new ushort[40];
                image.CopyRows<ushort>(channel, 1, 2, span);
                Assert.Equal(expected[7..21], span[..14]);
            }
    }

    [Fact]
    public void Rows_of_a_block_with_a_wrong_checksum_are_refused_and_a_good_one_is_verified_once()
    {
        var options = new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256, MaxInlineBlockSize = 0 };
        var file = Sample(XisfPixelStorage.Planar, options, out _);
        byte[] bytes = Raw.Save(file, options);
        using (var good = XisfFile.Open(new MemoryStream(bytes))) Assert.Equal(7, good.Images[0].ReadRows<ushort>(1, 4, 1).Length);

        bytes[^3] ^= 0xFF;
        using var bad = XisfFile.Open(new MemoryStream(bytes));
        Assert.Throws<XisfChecksumException>(() => bad.Images[0].ReadRows<ushort>(0, 0, 1));
        using var ignored = XisfFile.Open(new MemoryStream(bytes), new XisfReadOptions { VerifyChecksums = false });
        Assert.Equal(7, ignored.Images[0].ReadRows<ushort>(0, 0, 1).Length);
    }

    [Fact]
    public void Rows_of_a_three_dimensional_image_run_over_every_plane()
    {
        var samples = Enumerable.Range(0, 4 * 3 * 2).Select(i => (byte)i).ToArray();
        var image = XisfImage.Create<byte>(samples, [4, 3, 2], 1);
        Assert.Equal(6, image.RowCount);
        Assert.Equal(samples[16..20], image.ReadRows<byte>(0, 4, 1));
        Assert.Equal(samples[8..16], image.ReadRows<byte>(0, 2, 2));
    }

    // ---- Streams that do not seek ----

    [Fact]
    public async Task A_stream_that_does_not_seek_is_read_into_memory_with_its_limits_and_not_opened()
    {
        var file = Sample(XisfPixelStorage.Planar, null, out var planar);
        byte[] bytes = Raw.Save(file);
        using (var read = XisfFile.Read(new ForwardOnlyStream(new MemoryStream(bytes)))) Assert.Equal(planar, read.Images[0].ReadPixels<ushort>());
        using (var readAsync = await XisfFile.ReadAsync(new ForwardOnlyStream(new MemoryStream(bytes)))) Assert.Equal(planar, await readAsync.Images[0].ReadPixelsAsync<ushort>());

        var tooBig = new XisfReadOptions { MaxInputBytes = bytes.Length - 1 };
        Assert.Equal("MaxInputBytes", Assert.Throws<XisfLimitExceededException>(() => XisfFile.Read(new ForwardOnlyStream(new MemoryStream(bytes)), tooBig)).LimitName);
        Assert.Equal("MaxInputBytes", (await Assert.ThrowsAsync<XisfLimitExceededException>(() => XisfFile.ReadAsync(new ForwardOnlyStream(new MemoryStream(bytes)), tooBig))).LimitName);
        using (var exact = XisfFile.Read(new ForwardOnlyStream(new MemoryStream(bytes)), new XisfReadOptions { MaxInputBytes = bytes.Length })) Assert.Single(exact.Images);

        var e = Assert.Throws<ArgumentException>(() => XisfFile.Open(new ForwardOnlyStream(new MemoryStream(bytes))));
        Assert.Contains("Read", e.Message);
        await Assert.ThrowsAsync<ArgumentException>(() => XisfFile.OpenAsync(new ForwardOnlyStream(new MemoryStream(bytes))));
    }

    [Fact]
    public async Task A_stream_that_does_not_seek_and_that_is_not_a_file_or_is_cut_short_fails_with_an_xisf_error()
    {
        byte[] bytes = Raw.Save(Sample(XisfPixelStorage.Planar, null, out _));
        Assert.Throws<XisfException>(() => XisfFile.Read(new ForwardOnlyStream(new MemoryStream(bytes[..(bytes.Length / 2)]))));
        await Assert.ThrowsAsync<XisfException>(() => XisfFile.ReadAsync(new ForwardOnlyStream(new MemoryStream([1, 2, 3]))));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => XisfFile.Read(new ForwardOnlyStream(new MemoryStream(bytes)), cancellationToken: cancelled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => XisfFile.ReadAsync(new ForwardOnlyStream(new MemoryStream(bytes)), cancellationToken: cancelled.Token));
    }

    // ---- Asynchronous I/O and cancellation, on every entry point ----

    [Fact]
    public async Task Every_asynchronous_entry_point_honours_a_cancelled_token()
    {
        using var folder = new TempFolder();
        var file = Sample(XisfPixelStorage.Planar, null, out _);
        byte[] bytes = Raw.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0 });
        string path = folder.File("a.xisf");
        File.WriteAllBytes(path, bytes);
        using var source = new CancellationTokenSource();
        source.Cancel();
        var token = source.Token;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => XisfFile.OpenAsync(path, cancellationToken: token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => XisfFile.OpenAsync(new MemoryStream(bytes), cancellationToken: token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => XisfFile.ReadAsync(path, cancellationToken: token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => XisfFile.ReadAsync(new MemoryStream(bytes), cancellationToken: token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => file.SaveAsync(new MemoryStream(), cancellationToken: token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => file.SaveAsync(folder.File("b.xisf"), cancellationToken: token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => file.SaveDistributedAsync(folder.File("c.xish"), cancellationToken: token));
        Assert.False(File.Exists(folder.File("b.xisf")));
        Assert.Equal(["a.xisf"], Directory.GetFileSystemEntries(folder.Path).Select(Path.GetFileName));

        using var opened = XisfFile.Open(path);
        var image = opened.Images[0];
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => image.ReadPixelsAsync<ushort>(cancellationToken: token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => image.ReadChannelAsync<ushort>(0, token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => image.CopyPixelsAsync<ushort>(new ushort[105], cancellationToken: token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => image.CopyChannelAsync<ushort>(0, new ushort[35], token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => image.ReadRowsAsync<ushort>(0, 0, 1, token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => image.CopyRowsAsync<ushort>(0, 0, 1, new ushort[7], token));
    }

    [Fact]
    public async Task The_asynchronous_copies_fill_a_memory_like_the_synchronous_ones()
    {
        var file = Sample(XisfPixelStorage.Normal, null, out var planar);
        using var opened = XisfFile.Open(new MemoryStream(Raw.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0 })));
        var image = opened.Images[0];
        var all = new ushort[110];
        await image.CopyPixelsAsync<ushort>(all.AsMemory(5));
        Assert.Equal(planar, all[5..110]);
        var channel = new ushort[35];
        await image.CopyChannelAsync<ushort>(1, channel);
        Assert.Equal(planar[35..70], channel);
        Assert.Throws<ArgumentException>(() => { _ = image.CopyPixelsAsync<ushort>(new ushort[3]); });
    }

    [Fact]
    public async Task A_save_to_a_stream_is_cancelled_in_the_middle_of_a_large_image()
    {
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<byte>(new byte[16 << 20], 4096, 4096));
        using var source = new CancellationTokenSource();
        var slow = new CancelAfterStream(source, 3);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => file.SaveAsync(slow, cancellationToken: source.Token));
        Assert.Throws<OperationCanceledException>(() => file.Save(new CancelAfterStream(source, 0), cancellationToken: source.Token));
    }

    /// <summary>A write-only stream that cancels a token after a number of writes.</summary>
    private sealed class CancelAfterStream(CancellationTokenSource source, int writes) : Stream
    {
        private int _count;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count)
        {
            if (++_count > writes) source.Cancel();
        }
    }
}
