using System.Buffers.Binary;
using Eleris.XisfNet.Compression;

namespace Eleris.XisfNet.Tests.Zstd;

/// <summary>The encoder writes valid frames at every level: they decode to the input, and are smaller when the data allows it.</summary>
public class ZstdEncoderTests
{
    public static TheoryData<int> Levels()
    {
        var data = new TheoryData<int>();
        for (int level = ZstdEncoder.MinLevel; level <= ZstdEncoder.MaxLevel; level++) data.Add(level);
        return data;
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public void Every_input_of_the_corpus_round_trips_at_every_level(int level)
    {
        foreach (var (name, data) in ZstdTestData.Corpus())
        {
            foreach (bool checksum in new[] { false, true })
            {
                byte[] frame = ZstdEncoder.Compress(data, level, checksum);
                var output = new byte[data.Length];
                int written = ZstdDecoder.Decompress(frame, output);
                Assert.True(written == data.Length && output.AsSpan().SequenceEqual(data), $"{name}, level {level}, checksum {checksum}");
                Assert.True(frame.Length <= ZstdEncoder.GetMaxCompressedLength(data.Length), $"{name}: larger than the bound");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public void Compressible_data_gets_smaller_at_every_level(int level)
    {
        foreach (var (name, data, maxRatio) in new[]
                 {
                     ("text", ZstdTestData.Text(100_000, 1), 0.45),
                     ("zeros", new byte[500_000], 0.001),
                     ("pattern", ZstdTestData.Pattern(200_000, 2), 0.2),
                     ("skewed", ZstdTestData.Skewed(100_000, 3), 0.8),
                     ("image16", ZstdTestData.Image16(300, 200, 4, 3), 0.8),
                 })
        {
            int size = ZstdEncoder.Compress(data, level).Length;
            Assert.True(size < data.Length * maxRatio, $"{name}, level {level}: {size} bytes for {data.Length}");
        }
    }

    [Fact]
    public void Higher_levels_do_not_compress_worse_than_level_1_on_text_and_images()
    {
        foreach (byte[] data in new[] { ZstdTestData.Text(200_000, 5), ZstdTestData.Image16(400, 300, 6, 4) })
        {
            int fastest = ZstdEncoder.Compress(data, 1).Length;
            int best = ZstdEncoder.Compress(data, ZstdEncoder.MaxLevel).Length;
            Assert.True(best <= fastest, $"level {ZstdEncoder.MaxLevel}: {best} bytes, level 1: {fastest} bytes");
        }
    }

    [Fact]
    public void Incompressible_data_is_stored_in_raw_blocks_with_little_overhead()
    {
        byte[] data = ZstdTestData.Random(300_000, 7);
        var statistics = new ZstdDecodeStatistics();
        byte[] frame = ZstdEncoder.Compress(data, 5);

        ZstdDecoder.Decompress(frame, new byte[data.Length], statistics);

        Assert.True(frame.Length <= data.Length + 32, $"{frame.Length} bytes");
        Assert.Equal(3, statistics[ZstdFeature.RawBlock]);
        Assert.Equal(0, statistics[ZstdFeature.CompressedBlock]);
    }

    [Fact]
    public void A_block_of_one_repeated_byte_is_an_rle_block()
    {
        byte[] data = [.. new byte[200_000].Select(_ => (byte)7)];
        var statistics = new ZstdDecodeStatistics();

        byte[] frame = ZstdEncoder.Compress(data);
        ZstdDecoder.Decompress(frame, new byte[data.Length], statistics);

        Assert.Equal(2, statistics[ZstdFeature.RleBlock]);
        Assert.True(frame.Length < 20);
    }

    [Fact]
    public void The_encoder_uses_every_kind_of_literals_and_sequence_table_it_knows()
    {
        var statistics = new ZstdDecodeStatistics();
        foreach (var (_, data) in ZstdTestData.Corpus())
        {
            foreach (int level in new[] { 1, 3, 9 })
                ZstdDecoder.Decompress(ZstdEncoder.Compress(data, level), new byte[data.Length], statistics);
        }

        // RLE literals: a second block made of excerpts of the first one, separated by one repeated byte.
        byte[] first = ZstdTestData.Random(ZstdTables.MaxBlockSize, 8);
        var rng = new Random(9);
        var rle = new List<byte>(first);
        for (int i = 0; i < 300; i++)
        {
            rle.Add((byte)'x');
            rle.AddRange(first.AsSpan(rng.Next(100_000), 30 + rng.Next(30)).ToArray());
        }

        // At a level that hashes every position (the fast levels skip through the random first block, so some excerpts are not
        // found from their first byte).
        ZstdDecoder.Decompress(ZstdEncoder.Compress(rle.ToArray(), ZstdEncoder.MaxLevel), new byte[rle.Count], statistics);

        // No sequences, and direct Huffman weights: every 4-byte string of the symbols 0 to 3 once (a de Bruijn sequence), so no
        // match, and four symbols whose weights are smaller written as they are than compressed.
        byte[] deBruijn = DeBruijn(4, 4);
        ZstdDecoder.Decompress(ZstdEncoder.Compress(deBruijn), new byte[deBruijn.Length], statistics);

        // RLE sequence tables: a counter byte then the same 63-byte motif, over and over, gives matches of the same length.
        byte[] motif = ZstdTestData.Random(63, 16);
        byte[] periodic = [.. Enumerable.Range(0, 250).SelectMany(k => new[] { (byte)k }.Concat(motif))];
        ZstdDecoder.Decompress(ZstdEncoder.Compress(periodic), new byte[periodic.Length], statistics);

        foreach (var feature in new[]
                 {
                     ZstdFeature.RawBlock, ZstdFeature.RleBlock, ZstdFeature.CompressedBlock, ZstdFeature.RawLiterals,
                     ZstdFeature.RleLiterals, ZstdFeature.CompressedLiterals, ZstdFeature.OneStream, ZstdFeature.FourStreams,
                     ZstdFeature.DirectHuffmanWeights, ZstdFeature.FseHuffmanWeights, ZstdFeature.NoSequences, ZstdFeature.PredefinedTable,
                     ZstdFeature.RleTable, ZstdFeature.FseTable, ZstdFeature.RepeatOffset, ZstdFeature.SingleSegment,
                 })
        {
            Assert.True(statistics[feature] > 0, $"{feature} is never used");
        }
    }

    [Fact]
    public void The_frame_header_gives_the_content_size_and_a_single_segment_for_small_inputs()
    {
        foreach (int size in new[] { 0, 1, 255, 256, 65791, 65792, 300_000 })
        {
            byte[] frame = ZstdEncoder.Compress(new byte[size]);
            Assert.Equal(ZstdTables.FrameMagic, BinaryPrimitives.ReadUInt32LittleEndian(frame));
            byte descriptor = frame[4];
            Assert.True((descriptor & 0x20) != 0, $"{size}: not single segment");
            ulong declared = (descriptor >> 6) switch
            {
                0 => frame[5],
                1 => BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(5)) + 256u,
                _ => BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(5)),
            };
            Assert.Equal((ulong)size, declared);
        }
    }

    [Fact]
    public void An_input_larger_than_the_window_gets_a_window_descriptor_and_matches_stay_within_it()
    {
        // Level 1 has a 512 KiB window: the same chunk 600 KB later cannot be matched, the frame still decodes.
        byte[] chunk = ZstdTestData.Text(100_000, 10);
        byte[] data = [.. chunk, .. ZstdTestData.Random(600_000, 11), .. chunk];

        byte[] frame = ZstdEncoder.Compress(data, 1, checksum: true);

        byte descriptor = frame[4];
        Assert.Equal(0, descriptor & 0x20);
        Assert.Equal((19 - 10) << 3, frame[5]);
        Assert.Equal(data.Length, (int)BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(6)));
        var output = new byte[data.Length];
        Assert.Equal(data.Length, ZstdDecoder.Decompress(frame, output));
        Assert.Equal(data, output);
    }

    [Fact]
    public void The_checksum_flag_adds_the_xxh64_of_the_content()
    {
        byte[] data = ZstdTestData.Text(10_000, 12);

        byte[] with = ZstdEncoder.Compress(data, 3, checksum: true);
        byte[] without = ZstdEncoder.Compress(data, 3, checksum: false);

        Assert.Equal(without.Length + 4, with.Length);
        Assert.Equal(0x04, with[4] & 0x04);
        Assert.Equal((uint)XxHash64.Hash(data), BinaryPrimitives.ReadUInt32LittleEndian(with.AsSpan(with.Length - 4)));
    }

    [Fact]
    public void Compressing_into_a_buffer_writes_the_same_frame_as_the_array_overload()
    {
        byte[] data = ZstdTestData.Image16(100, 80, 13, 5);
        byte[] expected = ZstdEncoder.Compress(data, 6);
        var buffer = new byte[ZstdEncoder.GetMaxCompressedLength(data.Length)];

        int size = ZstdEncoder.Compress(data, buffer, 6);

        Assert.Equal(expected, buffer[..size]);
    }

    [Fact]
    public void A_destination_too_small_is_refused_with_an_argument_exception()
    {
        byte[] data = ZstdTestData.Random(1000, 14);

        var e = Assert.Throws<ArgumentException>(() => ZstdEncoder.Compress(data, new byte[500]));
        Assert.Equal("destination", e.ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(-1)]
    public void A_level_out_of_range_is_refused(int level) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ZstdEncoder.Compress([1, 2, 3], level));

    [Fact]
    public void The_bound_covers_raw_blocks_and_rejects_negative_sizes()
    {
        Assert.Equal(14 + 3 + 4, ZstdEncoder.GetMaxCompressedLength(0));
        Assert.Equal(14 + 2 * 3 + 131_073 + 4, ZstdEncoder.GetMaxCompressedLength(131_073));
        Assert.Throws<ArgumentOutOfRangeException>(() => ZstdEncoder.GetMaxCompressedLength(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ZstdEncoder.GetMaxCompressedLength(int.MaxValue));
    }

    [Fact]
    public void Random_inputs_round_trip()
    {
        var rng = new Random(15);
        for (int round = 0; round < 300; round++)
        {
            int length = rng.Next(0, 3000);
            var data = new byte[length];
            int alphabet = 1 + rng.Next(rng.Next(2) == 0 ? 4 : 256);
            for (int i = 0; i < length; i++)
                data[i] = i > 8 && rng.Next(3) == 0 ? data[i - 1 - rng.Next(8)] : (byte)rng.Next(alphabet);
            int level = rng.Next(ZstdEncoder.MinLevel, ZstdEncoder.MaxLevel + 1);

            byte[] frame = ZstdEncoder.Compress(data, level, rng.Next(2) == 0);
            var output = new byte[length];
            Assert.Equal(length, ZstdDecoder.Decompress(frame, output));
            Assert.True(output.AsSpan().SequenceEqual(data), $"round {round}, level {level}");
        }
    }

    /// <summary>Random bytes with <paramref name="copies"/> copies of <paramref name="length"/> bytes at the given offsets.</summary>
    private static void AddBlock(List<byte> data, Random rng, int size, int copies, int length, int[] offsets)
    {
        int start = data.Count;
        for (int i = 0; i < size; i++) data.Add((byte)rng.Next(256));
        for (int c = 0; c < copies; c++)
        {
            int at = start + rng.Next(4000, size - length);
            int from = at - offsets[rng.Next(offsets.Length)];
            for (int i = 0; i < length; i++) data[at + i] = data[from + i];
        }
    }

    [Theory]
    [MemberData(nameof(Levels))]
    public void A_raw_block_leaves_the_repeat_offsets_as_the_decoder_sees_them(int level)
    {
        // The middle block finds a few short matches but is stored raw; the decoder then still has the repeat offsets of the first
        // block, and the third block, full of matches at the middle block's offsets, must not use the encoder's discarded ones.
        for (int seed = 0; seed < 6; seed++)
        {
            var rng = new Random(seed);
            var data = new List<byte>();
            AddBlock(data, rng, ZstdTables.MaxBlockSize, 300, 30, [100, 200, 300]);
            AddBlock(data, rng, ZstdTables.MaxBlockSize, 6, 4, [1111, 2222, 3333]);
            AddBlock(data, rng, 60_000, 300, 40, [1111, 2222, 3333]);
            byte[] input = [.. data];
            var statistics = new ZstdDecodeStatistics();

            byte[] frame = ZstdEncoder.Compress(input, level);
            var output = new byte[input.Length];
            ZstdDecoder.Decompress(frame, output, statistics);

            Assert.True(output.AsSpan().SequenceEqual(input), $"level {level}, seed {seed}");
            Assert.True(statistics[ZstdFeature.RawBlock] >= 1, $"level {level}, seed {seed}: no raw block");
        }
    }

    [Fact]
    public void A_block_with_more_than_32512_sequences_uses_the_three_byte_count()
    {
        // 4-byte tokens drawn from 256: almost every token is a match, so a 128 KiB block holds about 32 000 sequences.
        var rng = new Random(20);
        byte[][] tokens = [.. Enumerable.Range(0, 256).Select(i => new[] { (byte)i, (byte)(i * 7 + 1), (byte)(i * 13 + 5), (byte)(255 - i) })];
        byte[] input = [.. Enumerable.Range(0, 512 * 1024 / 4).SelectMany(_ => tokens[rng.Next(256)])];

        byte[] frame = ZstdEncoder.Compress(input, 2);
        var output = new byte[input.Length];
        var statistics = new ZstdDecodeStatistics();

        Assert.Equal(input.Length, ZstdDecoder.Decompress(frame, output, statistics));
        Assert.Equal(input, output);
        Assert.True(statistics[ZstdFeature.LargeSequenceCount] > 0);
    }

    /// <summary>A de Bruijn sequence: every string of <paramref name="n"/> symbols below <paramref name="k"/> appears exactly once.</summary>
    private static byte[] DeBruijn(int k, int n)
    {
        var a = new int[k * n];
        var sequence = new List<byte>();
        void Generate(int t, int p)
        {
            if (t > n)
            {
                if (n % p == 0) for (int j = 1; j <= p; j++) sequence.Add((byte)a[j]);
                return;
            }

            a[t] = a[t - p];
            Generate(t + 1, p);
            for (int j = a[t - p] + 1; j < k; j++)
            {
                a[t] = j;
                Generate(t + 1, t);
            }
        }

        Generate(1, 1);
        return [.. sequence];
    }
}
