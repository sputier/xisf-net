using Eleris.XisfNet.Compression;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests.Compression;

public class Lz4DecoderTests
{
    private static byte[] Decode(byte[] block, int size)
    {
        var output = new byte[size];
        Assert.Equal(size, Lz4Codec.Decompress(block, output));
        return output;
    }

    private static byte[] Ascii(string text) => System.Text.Encoding.ASCII.GetBytes(text);

    [Fact]
    public void A_single_zero_token_is_the_empty_block()
    {
        Assert.Empty(Decode([0x00], 0));
    }

    [Fact]
    public void A_final_sequence_with_literals_only_is_copied()
    {
        Assert.Equal(Ascii("hello"), Decode([0x50, .. Ascii("hello")], 5));
    }

    [Fact]
    public void The_low_nibble_of_the_last_token_is_ignored()
    {
        Assert.Equal(Ascii("hello"), Decode([0x5F, .. Ascii("hello")], 5));
    }

    [Fact]
    public void A_literal_length_of_15_needs_a_zero_extension_byte()
    {
        var text = Ascii("0123456789ABCDE");
        Assert.Equal(text, Decode([0xF0, 0x00, .. text], 15));
    }

    [Fact]
    public void A_literal_length_of_48_is_15_plus_33()
    {
        var text = Seeds.Noise(48, 1);
        Assert.Equal(text, Decode([0xF0, 33, .. text], 48));
    }

    [Fact]
    public void A_literal_length_of_280_uses_a_255_byte()
    {
        var text = Seeds.Noise(280, 2);
        Assert.Equal(text, Decode([0xF0, 255, 10, .. text], 280));
    }

    [Fact]
    public void A_match_copies_from_the_past_and_the_last_sequence_follows()
    {
        // "abcd" then a match of 4 at offset 4 (token low nibble 0) then "12345".
        byte[] block = [0x40, .. Ascii("abcd"), 0x04, 0x00, 0x50, .. Ascii("12345")];
        Assert.Equal(Ascii("abcdabcd12345"), Decode(block, 13));
    }

    [Fact]
    public void An_overlapping_match_with_offset_one_repeats_the_last_byte()
    {
        // "a", then a match of 10 (nibble 6 + 4) at offset 1, then "bcdef".
        byte[] block = [0x16, (byte)'a', 0x01, 0x00, 0x50, .. Ascii("bcdef")];
        Assert.Equal(Ascii("aaaaaaaaaaabcdef"), Decode(block, 16));
    }

    [Fact]
    public void An_overlapping_match_with_offset_two_repeats_the_pattern()
    {
        byte[] block = [0x25, .. Ascii("ab"), 0x02, 0x00, 0x50, .. Ascii("12345")];
        Assert.Equal(Ascii("ab" + "ababababa" + "12345"), Decode(block, 16));
    }

    [Fact]
    public void An_extended_match_length_is_15_plus_4_plus_the_extension_bytes()
    {
        // Match length 4 + 15 + 255 + 5 = 279.
        byte[] block = [0x4F, .. Ascii("abcd"), 0x04, 0x00, 0xFF, 0x05, 0x50, .. Ascii("12345")];
        var expected = Enumerable.Range(0, 283).Select(i => (byte)"abcd"[i % 4]).Concat(Ascii("12345")).ToArray();
        Assert.Equal(expected, Decode(block, 288));
    }

    [Fact]
    public void A_match_of_exactly_15_plus_4_bytes_needs_a_zero_extension_byte()
    {
        byte[] block = [0x4F, .. Ascii("abcd"), 0x04, 0x00, 0x00, 0x50, .. Ascii("12345")];
        Assert.Equal(Ascii("abcd" + "abcdabcdabcdabcdabc" + "12345"), Decode(block, 28));
    }

    [Fact]
    public void A_block_may_end_right_after_a_match()
    {
        byte[] block = [0x40, .. Ascii("abcd"), 0x04, 0x00];
        Assert.Equal(Ascii("abcdabcd"), Decode(block, 8));
    }

    [Fact]
    public void A_match_with_the_largest_offset_of_65535_is_decoded()
    {
        var text = Seeds.Noise(65535, 3);
        var block = new byte[Lz4Codec.MaxCompressedLength(text.Length * 2)];
        var both = text.Concat(text).ToArray();
        int size = Lz4Codec.CompressHighCompression(both, block, 9);
        Assert.Equal(both, Decode(block[..size], both.Length));
    }

    [Fact]
    public void An_empty_block_is_rejected()
    {
        Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress([], new byte[0]));
    }

    [Fact]
    public void A_match_offset_of_zero_is_rejected()
    {
        byte[] block = [0x10, (byte)'a', 0x00, 0x00, 0x50, .. Ascii("bcdef")];
        var e = Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress(block, new byte[20]));
        Assert.Contains("offset 0", e.Message);
    }

    [Fact]
    public void A_match_offset_before_the_start_of_the_output_is_rejected()
    {
        byte[] block = [0x10, (byte)'a', 0x02, 0x00, 0x50, .. Ascii("bcdef")];
        var e = Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress(block, new byte[20]));
        Assert.Contains("before the start", e.Message);
    }

    [Fact]
    public void A_match_running_past_the_end_of_the_output_is_rejected()
    {
        byte[] block = [0x40, .. Ascii("abcd"), 0x04, 0x00, 0x50, .. Ascii("12345")];
        Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress(block, new byte[10]));
    }

    [Fact]
    public void A_literal_run_past_the_end_of_the_input_is_rejected()
    {
        Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress([0x50, 1, 2, 3], new byte[5]));
    }

    [Fact]
    public void A_literal_run_past_the_end_of_the_output_is_rejected()
    {
        Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress([0x50, 1, 2, 3, 4, 5], new byte[4]));
    }

    [Fact]
    public void A_block_cut_in_the_match_offset_is_rejected()
    {
        Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress([0x40, .. Ascii("abcd"), 0x04], new byte[20]));
        Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress([0x40, .. Ascii("abcd"), 0x04], new byte[8]));
    }

    [Fact]
    public void A_block_cut_in_a_literal_length_is_rejected()
    {
        Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress([0xF0], new byte[20]));
        Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress([0xF0, 255], new byte[20]));
    }

    [Fact]
    public void A_block_cut_in_a_match_length_is_rejected()
    {
        Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress([0x4F, .. Ascii("abcd"), 0x04, 0x00], new byte[100]));
    }

    [Fact]
    public void A_block_that_decodes_to_fewer_bytes_than_expected_is_rejected()
    {
        var e = Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress([0x50, .. Ascii("hello")], new byte[6]));
        Assert.Contains("5 bytes", e.Message);
    }

    [Fact]
    public void A_block_that_decodes_to_more_bytes_than_expected_is_rejected()
    {
        Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress([0x50, .. Ascii("hello")], new byte[4]));
    }

    [Fact]
    public void A_huge_run_of_255_extension_bytes_is_rejected_without_overflow()
    {
        var block = new byte[3_000_000];
        Array.Fill(block, (byte)255);
        block[0] = 0xF0;
        Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress(block, new byte[100]));
        block[0] = 0x0F;
        Assert.Throws<XisfCompressionException>(() => Lz4Codec.Decompress(block, new byte[100]));
    }

    [Fact]
    public void Overlapping_buffers_are_rejected()
    {
        var buffer = new byte[40];
        Assert.Throws<ArgumentException>(() => Lz4Codec.Decompress(buffer.AsSpan(0, 10), buffer.AsSpan(5, 20)));
    }
}
