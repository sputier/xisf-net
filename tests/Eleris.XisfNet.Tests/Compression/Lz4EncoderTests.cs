using Eleris.XisfNet.Compression;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests.Compression;

public class Lz4EncoderTests
{
    public static IEnumerable<object[]> Samples() => TestData.SampleNames();

    public static IEnumerable<object[]> SamplesWithLevels() =>
        TestData.SampleNames().SelectMany(s => Enumerable.Range(Lz4HighCompression.MinLevel, Lz4HighCompression.MaxLevel).Select(l => new object[] { s[0], l }));

    private static byte[] Fast(byte[] data)
    {
        var buffer = new byte[Lz4Codec.MaxCompressedLength(data.Length)];
        return buffer[..Lz4Codec.Compress(data, buffer)];
    }

    private static byte[] HighCompression(byte[] data, int level)
    {
        var buffer = new byte[Lz4Codec.MaxCompressedLength(data.Length)];
        return buffer[..Lz4Codec.CompressHighCompression(data, buffer, level)];
    }

    private static void AssertRoundTrip(byte[] data, byte[] block)
    {
        var restored = new byte[data.Length];
        Assert.Equal(data.Length, Lz4Codec.Decompress(block, restored));
        Assert.Equal(data, restored);
        BlockRules.Assert(block, data.Length);
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void The_fast_encoder_output_decodes_to_the_input_and_follows_the_end_of_block_rules(string name)
    {
        var data = TestData.Sample(name);
        AssertRoundTrip(data, Fast(data));
    }

    [Theory]
    [MemberData(nameof(SamplesWithLevels))]
    public void The_high_compression_output_decodes_to_the_input_and_follows_the_end_of_block_rules_at_every_level(string name, int level)
    {
        var data = TestData.Sample(name);
        AssertRoundTrip(data, HighCompression(data, level));
    }

    [Fact]
    public void Every_small_length_round_trips_with_every_kind_of_data()
    {
        for (int length = 0; length <= 300; length++)
        {
            foreach (var data in new[] { Seeds.Noise(length, length), TestData.Zeros(length), TestData.Repetitive(length) })
            {
                AssertRoundTrip(data, Fast(data));
                foreach (int level in new[] { 1, 4, 9, 12 }) AssertRoundTrip(data, HighCompression(data, level));
            }
        }
    }

    [Theory]
    [InlineData(65535)]
    [InlineData(65536)]
    [InlineData(65537)]
    public void Matches_around_the_window_distance_round_trip_at_the_deepest_levels(int spacing)
    {
        var data = Seeds.Noise(spacing * 3 + 500, spacing);
        for (int i = 0; i < 3; i++) data.AsSpan(0, 64).CopyTo(data.AsSpan(i * spacing + 64 * (i > 0 ? 1 : 0)));
        foreach (int level in new[] { 9, 12 }) AssertRoundTrip(data, HighCompression(data, level));
        AssertRoundTrip(data, Fast(data));
    }

    [Fact]
    public void An_empty_input_is_a_single_zero_token()
    {
        Assert.Equal(new byte[] { 0 }, Fast([]));
        Assert.Equal(new byte[] { 0 }, HighCompression([], 9));
    }

    [Fact]
    public void An_input_shorter_than_13_bytes_is_stored_as_one_literal_sequence()
    {
        byte[] data = [7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7];
        Assert.Equal((byte[])[0xC0, .. data], Fast(data));
        Assert.Equal((byte[])[0xC0, .. data], HighCompression(data, 12));
    }

    [Fact]
    public void Repetitive_data_gets_much_smaller_with_both_encoders()
    {
        var data = TestData.Repetitive(100_000);
        Assert.True(Fast(data).Length < 1000);
        Assert.True(HighCompression(data, 9).Length < 1000);
    }

    [Fact]
    public void Incompressible_data_stays_within_the_announced_worst_case()
    {
        var data = Seeds.Noise(100_000, 7);
        Assert.True(Fast(data).Length <= Lz4Codec.MaxCompressedLength(data.Length));
        Assert.True(HighCompression(data, 12).Length <= Lz4Codec.MaxCompressedLength(data.Length));
    }

    [Fact]
    public void A_deeper_level_never_compresses_image_data_worse_than_the_first_level_by_much_and_usually_better()
    {
        var data = TestData.Image16(100_000, 3);
        Assert.True(HighCompression(data, 12).Length <= HighCompression(data, 1).Length);
    }

    [Fact]
    public void High_compression_finds_at_least_as_much_as_the_fast_encoder_on_text_like_data()
    {
        var rng = new Random(11);
        var words = new[] { "pixel", "star", "galaxy", "nebula", "dark", "flat", "bias", "light" };
        var text = System.Text.Encoding.ASCII.GetBytes(string.Join(' ', Enumerable.Range(0, 20_000).Select(_ => words[rng.Next(words.Length)])));
        Assert.True(HighCompression(text, 9).Length <= Fast(text).Length);
    }

    [Fact]
    public void MaxCompressedLength_covers_the_worst_case_and_rejects_negative_sizes()
    {
        Assert.Equal(16, Lz4Codec.MaxCompressedLength(0));
        Assert.Equal(1000 + 3 + 16, Lz4Codec.MaxCompressedLength(1000));
        Assert.Throws<ArgumentOutOfRangeException>(() => Lz4Codec.MaxCompressedLength(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Lz4Codec.MaxCompressedLength(int.MaxValue));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    [InlineData(-1)]
    public void A_level_out_of_range_is_rejected(int level)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Lz4Codec.CompressHighCompression(new byte[100], new byte[200], level));
    }

    [Fact]
    public void A_destination_smaller_than_the_worst_case_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => Lz4Codec.Compress(new byte[100], new byte[100]));
        Assert.Throws<ArgumentException>(() => Lz4Codec.CompressHighCompression(new byte[100], new byte[100], 9));
    }

    [Fact]
    public void Overlapping_buffers_are_rejected()
    {
        var buffer = new byte[400];
        Assert.Throws<ArgumentException>(() => Lz4Codec.Compress(buffer.AsSpan(0, 100), buffer.AsSpan(50, 300)));
    }
}

/// <summary>An independent walk through a compressed block that checks the format rules the decoder tolerates.</summary>
internal static class BlockRules
{
    public static void Assert(byte[] block, int uncompressedLength)
    {
        int read = 0;
        int written = 0;
        while (true)
        {
            int token = block[read++];
            int literals = token >> 4;
            if (literals == 15) literals += Extension(block, ref read);
            read += literals;
            written += literals;
            if (read == block.Length)
            {
                Xunit.Assert.Equal(0, token & 15);
                // The last 5 bytes are literals, unless the whole input is shorter than that.
                Xunit.Assert.True(literals >= Math.Min(5, uncompressedLength), $"the last sequence has only {literals} literals");
                break;
            }
            // The last match starts at least 12 bytes before the end; so does every match.
            Xunit.Assert.True(uncompressedLength - written >= 12, $"a match starts {uncompressedLength - written} bytes before the end");
            int offset = block[read] | (block[read + 1] << 8);
            read += 2;
            Xunit.Assert.InRange(offset, 1, Math.Min(written, 65535));
            int match = token & 15;
            if (match == 15) match += Extension(block, ref read);
            written += match + 4;
            Xunit.Assert.True(written <= uncompressedLength - 5, "a match runs into the last 5 bytes");
        }
        Xunit.Assert.Equal(uncompressedLength, written);
    }

    private static int Extension(byte[] block, ref int read)
    {
        int total = 0;
        byte value;
        do
        {
            value = block[read++];
            total += value;
        }
        while (value == 255);
        return total;
    }
}
