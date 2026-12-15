using System.Buffers.Binary;
using Eleris.XisfNet.Compression;

namespace Eleris.XisfNet.Tests.Zstd;

/// <summary>Every kind of malformed Zstandard data is refused with <see cref="XisfCompressionException"/> and a message that says why.</summary>
public class ZstdMalformedInputTests
{
    private static readonly byte[] Magic = [0x28, 0xB5, 0x2F, 0xFD];

    /// <summary>A single-segment frame of <paramref name="contentSize"/> bytes (at most 255) holding the given blocks.</summary>
    private static byte[] Frame(int contentSize, params byte[][] blocks) => [.. Magic, 0x20, (byte)contentSize, .. blocks.SelectMany(b => b)];

    private static byte[] Block(int type, int size, bool last, params byte[] content)
    {
        int header = (last ? 1 : 0) | (type << 1) | (size << 3);
        return [(byte)header, (byte)(header >> 8), (byte)(header >> 16), .. content];
    }

    private static byte[] Compressed(params byte[] content) => Block(2, content.Length, true, content);

    private static string Refused(byte[] data, int outputSize = 1000) =>
        Assert.Throws<XisfCompressionException>(() => ZstdDecoder.Decompress(data, new byte[outputSize])).Message;

    [Fact]
    public void Hand_written_frames_with_every_block_type_decode()
    {
        // Raw "ab", RLE "ccc", then a compressed block: raw literals "d", one sequence (literal 1, offset 1, match 3) in RLE modes.
        byte[] frame = Frame(9,
            Block(0, 2, false, (byte)'a', (byte)'b'),
            Block(1, 3, false, (byte)'c'),
            Compressed(0x08, (byte)'d', 0x01, 0x54, 1, 0, 0, 0x01));
        var output = new byte[9];

        Assert.Equal(9, ZstdDecoder.Decompress(frame, output));
        Assert.Equal("abcccdddd"u8.ToArray(), output);
    }

    [Fact]
    public void Empty_data_is_refused() => Assert.Contains("empty", Refused([]));

    [Fact]
    public void An_unknown_magic_number_is_refused() => Assert.Contains("magic number 0x04034B50", Refused([0x50, 0x4B, 0x03, 0x04, 0, 0]));

    [Fact]
    public void Bytes_after_the_last_frame_that_are_not_a_frame_are_refused()
    {
        byte[] frame = Frame(1, Block(1, 1, true, 7));
        Assert.Contains("too few for a frame", Refused([.. frame, 1, 2]));
        Assert.Contains("not a frame", Refused([.. frame, 1, 2, 3, 4]));
    }

    [Fact]
    public void A_truncated_frame_header_is_refused()
    {
        Assert.Contains("frame header is truncated", Refused([.. Magic]));
        Assert.Contains("frame header is truncated", Refused([.. Magic, 0xC0, 1, 2]));   // 8-byte content size, window descriptor missing
    }

    [Fact]
    public void The_reserved_bit_of_the_descriptor_is_refused() =>
        Assert.Contains("reserved bit", Refused([.. Magic, 0x28, 1, .. Block(1, 1, true, 7)]));

    [Theory]
    [InlineData(0x21, new byte[] { 5 })]
    [InlineData(0x22, new byte[] { 5, 0 })]
    [InlineData(0x23, new byte[] { 0x10, 0x27, 0, 0 })]
    public void A_frame_that_needs_a_dictionary_is_refused(byte descriptor, byte[] id)
    {
        string message = Refused([.. Magic, descriptor, .. id, 1, .. Block(1, 1, true, 7)]);
        Assert.Contains("dictionar", message);
        Assert.Contains(BinaryPrimitives.ReadUInt32LittleEndian([.. id, 0, 0, 0, 0]).ToString(), message);
    }

    [Fact]
    public void A_dictionary_id_of_zero_means_no_dictionary()
    {
        byte[] frame = [.. Magic, 0x21, 0, 1, .. Block(1, 1, true, 7)];
        var output = new byte[1];
        Assert.Equal(1, ZstdDecoder.Decompress(frame, output));
        Assert.Equal(7, output[0]);
    }

    [Fact]
    public void A_content_size_larger_than_the_output_buffer_is_refused_before_decoding()
    {
        // 2^40 bytes declared: refused at once, nothing is allocated for it.
        byte[] frame = [.. Magic, 0xE0, 0, 0, 0, 0, 0, 1, 0, 0, .. Block(1, 1, true, 7)];
        string message = Refused(frame, 100);
        Assert.Contains("1099511627776", message);
        Assert.Contains("100 bytes", message);
    }

    [Fact]
    public void A_window_descriptor_with_a_mantissa_is_understood()
    {
        // Window 1 KiB + 7/8: a raw block of 1920 bytes is allowed, one of 1921 is not.
        byte[] Window(int size) => [.. Magic, 0x00, 0x07, .. Block(0, size, true, new byte[size])];
        Assert.Equal(1920, ZstdDecoder.Decompress(Window(1920), new byte[4000]));
        Assert.Contains("maximum block size of the frame (1920)", Refused(Window(1921), 4000));
    }

    [Fact]
    public void The_reserved_block_type_is_refused() => Assert.Contains("reserved block type", Refused(Frame(1, Block(3, 1, true, 7))));

    [Fact]
    public void Truncated_blocks_are_refused()
    {
        Assert.Contains("block header is truncated", Refused(Frame(1, [1, 0])));
        Assert.Contains("block header is truncated", Refused(Frame(1, Block(0, 1, false, 7))));   // the last block is missing
        Assert.Contains("raw block is truncated", Refused(Frame(3, Block(0, 3, true, 7))));
        Assert.Contains("RLE block is truncated", Refused(Frame(3, Block(1, 3, true))));
        Assert.Contains("compressed block is truncated", Refused(Frame(3, Block(2, 10, true, 1, 2))));
    }

    [Fact]
    public void A_block_larger_than_128_KiB_is_refused() =>
        Assert.Contains("larger than the maximum block size", Refused([.. Magic, 0x00, 0x58, .. Block(1, 131_073, true, 7)], 200_000));

    [Fact]
    public void A_wrong_checksum_is_refused()
    {
        byte[] frame = [.. Magic, 0x24, 1, .. Block(1, 1, true, 7), 0, 0, 0, 0];
        Assert.Contains("checksum does not match", Refused(frame));
        Assert.Contains("checksum is truncated", Refused(frame[..^1]));
    }

    [Fact]
    public void A_content_size_that_differs_from_the_blocks_is_refused() =>
        Assert.Contains("declares 5 decompressed bytes but its blocks hold 3", Refused(Frame(5, Block(1, 3, true, 7))));

    [Fact]
    public void Output_larger_than_the_buffer_is_refused_without_a_content_size()
    {
        byte[] frame = [.. Magic, 0x00, 0x00, .. Block(1, 50, false, 7), .. Block(0, 2, true, 1, 2)];
        Assert.Contains("51 bytes", Assert.Throws<XisfCompressionException>(() => ZstdDecoder.Decompress(frame, new byte[51])).Message);
    }

    [Fact]
    public void A_truncated_skippable_frame_is_refused()
    {
        Assert.Contains("skippable frame is truncated", Refused([0x5A, 0x2A, 0x4D, 0x18, 10, 0, 0, 0, 1, 2]));
        Assert.Contains("header of a skippable frame", Refused([0x5A, 0x2A, 0x4D, 0x18, 10, 0]));
    }

    [Fact]
    public void Literals_section_errors_are_refused()
    {
        Assert.Contains("compressed block is empty", Refused(Frame(1, Block(2, 0, true))));
        Assert.Contains("raw literals are truncated", Refused(Frame(4, Compressed(0x20, 1))));
        Assert.Contains("literals section header is truncated", Refused(Frame(4, Compressed(0x0C, 1))));
        Assert.Contains("RLE literals are truncated", Refused(Frame(4, Compressed(0x21))));
        Assert.Contains("treeless literals", Refused(Frame(4, Compressed(0x43, 0x00, 0x00, 1, 2, 3))));
        Assert.Contains("compressed literals are truncated", Refused(Frame(4, Compressed(0x42, 0x40, 0x01, 1))));
    }

    [Fact]
    public void Huffman_errors_are_refused()
    {
        // Compressed literals, one stream, 4 literals: header 0x42 | (4 << 4) and the compressed size in the following bits.
        static byte[] Literals(params byte[] content)
        {
            int header = 2 | (4 << 4) | (content.Length << 14);
            return Frame(4, Compressed([(byte)header, (byte)(header >> 8), (byte)(header >> 16), .. content, 0]));
        }

        Assert.Contains("all the Huffman weights are zero", Refused(Literals(0x80, 0x00, 0x01)));
        Assert.Contains("more than the maximum of 11", Refused(Literals(0x80, 0xC0, 0x01)));
        Assert.Contains("complete prefix code", Refused(Literals(0x81, 0x13, 0x01)));
        Assert.Contains("Huffman tree description is truncated", Refused(Literals(0x90, 0x11)));
        Assert.Contains("compressed Huffman weights have a size of zero", Refused(Literals(0x00, 0x01)));
        // Weights 1 and 1 (two 1-bit codes), then a stream whose last byte is zero.
        Assert.Contains("no final bit marker", Refused(Literals(0x80, 0x10, 0x00)));
        // A stream with too few bits for 4 literals, then one with bits left over.
        Assert.Contains("ends before all its literals", Refused(Literals(0x80, 0x10, 0x04)));
        Assert.Contains("bits left after its last literal", Refused(Literals(0x80, 0x10, 0x00, 0x03)));
    }

    [Fact]
    public void Jump_table_errors_are_refused()
    {
        // Four streams of 8 literals, weights 1 and 1, and a jump table pointing beyond the section.
        int header = 2 | (1 << 2) | (8 << 4) | (10 << 14);
        byte[] frame = Frame(8, Compressed([(byte)header, (byte)(header >> 8), (byte)(header >> 16), 0x80, 0x10, 0xFF, 0, 0, 0, 0, 0, 1, 1, 0]));
        Assert.Contains("jump table", Refused(frame));

        int few = 2 | (1 << 2) | (1 << 4) | (11 << 14);
        Assert.Contains("too few for four Huffman streams",
            Refused(Frame(1, Compressed([(byte)few, (byte)(few >> 8), (byte)(few >> 16), 0x80, 0x10, 1, 0, 1, 0, 1, 0, 1, 1, 1, 0]))));
    }

    [Fact]
    public void Sequences_section_header_errors_are_refused()
    {
        Assert.Contains("sequences section of a block is missing", Refused(Frame(1, Compressed(0x08, 1))));
        Assert.Contains("bytes after its sequences section header", Refused(Frame(1, Compressed(0x08, 1, 0, 0))));
        Assert.Contains("sequences section header is truncated", Refused(Frame(1, Compressed(0x08, 1, 0x80))));
        Assert.Contains("sequences section header is truncated", Refused(Frame(1, Compressed(0x08, 1, 0xFF, 0))));
        Assert.Contains("sequences section header is truncated", Refused(Frame(1, Compressed(0x08, 1, 1))));
        Assert.Contains("reserved bits of the symbol compression modes", Refused(Frame(1, Compressed(0x08, 1, 1, 0x01))));
    }

    [Fact]
    public void Sequence_table_errors_are_refused()
    {
        Assert.Contains("RLE literals length code is missing", Refused(Frame(4, Compressed(0x00, 1, 0x40))));
        Assert.Contains("RLE literals length code 36", Refused(Frame(4, Compressed(0x00, 1, 0x40, 36))));
        Assert.Contains("RLE offset code 32", Refused(Frame(4, Compressed(0x00, 1, 0x10, 32))));
        Assert.Contains("RLE match length code 53", Refused(Frame(4, Compressed(0x00, 1, 0x04, 53))));
        Assert.Contains("repeats a previous table", Refused(Frame(4, Compressed(0x00, 1, 0xC0, 0x01))));
        // FSE mode with an accuracy log of 5 + 5 = 10 for literals lengths (maximum 9), and of 9 for offsets (maximum 8).
        Assert.Contains("accuracy log of 10", Refused(Frame(4, Compressed(0x00, 1, 0x80, 0x05, 0, 0, 0))));
        Assert.Contains("accuracy log of 9", Refused(Frame(4, Compressed(0x00, 1, 0x20, 0x04, 0, 0, 0))));
        Assert.Contains("table description is missing", Refused(Frame(4, Compressed(0x00, 1, 0x80))));
        Assert.Contains("literals length table description is truncated", Refused(Frame(4, Compressed(0x00, 1, 0x80, 0x00))));
    }

    [Fact]
    public void Sequence_execution_errors_are_refused()
    {
        // All three tables in RLE mode: the bitstream only holds the additional bits.
        static byte[] Sequence(byte literals, byte ll, byte of, byte ml, byte stream, int contentSize = 10) =>
            literals == 0
                ? Frame(contentSize, Compressed(0x00, 1, 0x54, ll, of, ml, stream))
                : Frame(contentSize, Compressed(0x08, literals, 1, 0x54, ll, of, ml, stream));

        Assert.Contains("repeat offset resolves to zero", Refused(Sequence(0, 0, 1, 0, 0x03)));
        Assert.Contains("goes back before the start of the frame", Refused(Sequence(0, 0, 5, 0, 0x20)));
        Assert.Contains("more literals than the literals section holds", Refused(Sequence(0, 5, 0, 0, 0x01)));
        Assert.Contains("bits left after its last sequence", Refused(Sequence((byte)'a', 1, 0, 0, 0x03)));
        Assert.Contains("ends before its last sequence", Refused(Sequence((byte)'a', 1, 2, 0, 0x01)));
        Assert.Contains("last byte of the sequences bitstream is zero", Refused(Sequence((byte)'a', 1, 0, 0, 0x00)));
        // Without a content size, the sequence (1 literal, 3-byte match) is what overflows a 3-byte buffer.
        byte[] noContentSize = [.. Magic, 0x00, 0x00, .. Compressed(0x08, (byte)'a', 1, 0x54, 1, 0, 0, 0x01)];
        Assert.Equal(4, ZstdDecoder.Decompress(noContentSize, new byte[4]));
        Assert.Contains("3 bytes", Refused(noContentSize, 3));
    }

    [Fact]
    public void A_block_that_decompresses_beyond_its_maximum_size_is_refused()
    {
        // Window 1 KiB without content size; one sequence of 1 literal and a 2051-byte match (code 47, 11 zero bits).
        byte[] frame = [.. Magic, 0x00, 0x00, .. Compressed(0x08, (byte)'a', 1, 0x54, 1, 0, 47, 0x00, 0x08)];
        Assert.Contains("more than the maximum block size of the frame (1024)", Refused(frame, 5000));
    }
}
