using System.Text;
using Eleris.XisfNet.Compression;

namespace Eleris.XisfNet.Tests.Zstd;

/// <summary>The building blocks of the codec: XXH64, the length codes, the FSE tables and the bitstreams.</summary>
public class ZstdPrimitivesTests
{
    [Theory]
    [InlineData("", 0xEF46DB3751D8E999UL)]
    [InlineData("a", 0xD24EC4F1A98C6E5BUL)]
    [InlineData("abc", 0x44BC2CF5AD770999UL)]
    public void Xxh64_gives_the_reference_values(string text, ulong expected) =>
        Assert.Equal(expected, XxHash64.Hash(Encoding.ASCII.GetBytes(text)));

    [Fact]
    public void Xxh64_matches_the_checksums_libzstd_stored_in_the_vectors()
    {
        // Every vector with a checksum decodes, so its stored checksum equals the low bits of our hash; check one by hand too.
        var vector = ZstdTestData.Find("text40k-l3-checksum.zst");
        byte[] frame = ZstdTestData.Read(vector);
        var data = new byte[vector.Size];
        ZstdDecoder.Decompress(frame, data);
        Assert.Equal(BitConverter.ToUInt32(frame, frame.Length - 4), (uint)XxHash64.Hash(data));
    }

    [Fact]
    public void Literals_length_codes_match_their_baselines()
    {
        for (int length = 0; length <= 131_071; length++)
        {
            int code = ZstdTables.LiteralsLengthCode(length);
            int baseline = ZstdTables.LiteralsLengthBaseline[code];
            Assert.True(length >= baseline && length - baseline < 1 << ZstdTables.LiteralsLengthBits[code], $"length {length}, code {code}");
        }
    }

    [Fact]
    public void Match_length_codes_match_their_baselines()
    {
        for (int length = 3; length <= 131_074; length++)
        {
            int code = ZstdTables.MatchLengthCode(length);
            int baseline = ZstdTables.MatchLengthBaseline[code];
            Assert.True(length >= baseline && length - baseline < 1 << ZstdTables.MatchLengthBits[code], $"length {length}, code {code}");
        }
    }

    [Fact]
    public void The_predefined_literals_length_table_matches_the_rfc_appendix()
    {
        // RFC 8878, appendix A, first states of the literals length table: state, symbol, number of bits, baseline.
        var table = FseDecodingTable.FromDistribution(ZstdTables.PredefinedLiteralsLength, ZstdTables.PredefinedLiteralsLengthLog);
        (int Symbol, int Bits, int Baseline)[] expected = [(0, 4, 0), (0, 4, 16), (1, 5, 32), (3, 5, 0), (4, 5, 0), (6, 5, 0), (7, 5, 0)];
        for (int state = 0; state < expected.Length; state++)
            Assert.Equal(expected[state], (table.Symbol[state], (int)table.NumberOfBits[state], (int)table.Baseline[state]));
        // The "less than 1" symbols 32 to 35 take the last cells, from the end.
        Assert.Equal((32, 6, 0), (table.Symbol[63], (int)table.NumberOfBits[63], (int)table.Baseline[63]));
        Assert.Equal((35, 6, 0), (table.Symbol[60], (int)table.NumberOfBits[60], (int)table.Baseline[60]));
    }

    [Fact]
    public void A_table_description_written_by_the_encoder_is_read_back()
    {
        var rng = new Random(3);
        for (int round = 0; round < 500; round++)
        {
            int symbols = rng.Next(2, 53);
            var counts = new int[symbols];
            for (int s = 0; s < symbols; s++) counts[s] = rng.Next(3) == 0 ? 0 : rng.Next(1, 1000);
            counts[^1] = Math.Max(counts[^1], 1);
            counts[0] = Math.Max(counts[0], 1);
            int total = counts.Sum();
            int log = FseEncodingTable.OptimalAccuracyLog(9, total, symbols - 1);
            short[] normalized = FseEncodingTable.Normalize(counts, total, log);
            Assert.Equal(1 << log, normalized.Sum(n => n < 0 ? 1 : n));

            var buffer = new byte[256];
            int size = FseEncodingTable.WriteDescription(normalized, log, buffer);
            var read = new short[64];
            int used = FseDecodingTable.ReadDescription(buffer.AsSpan(0, size), read, 52, 9, out int count, out int readLog, "test");

            Assert.Equal(size, used);
            Assert.Equal(log, readLog);
            Assert.Equal(normalized, read[..count]);
        }
    }

    [Fact]
    public void Bits_written_forwards_are_read_back_backwards()
    {
        var rng = new Random(4);
        var values = Enumerable.Range(0, 1000).Select(_ => (Value: (uint)rng.NextInt64(0, 1L << 32), Bits: rng.Next(0, 33))).ToArray();
        var buffer = new byte[5000];
        var writer = new ForwardBitWriter(buffer);
        foreach (var (value, bits) in values) writer.AddBits(value, bits);
        int size = writer.Close();

        var reader = new BackwardBitReader(buffer.AsSpan(0, size), "test");
        for (int i = values.Length - 1; i >= 0; i--)
        {
            var (value, bits) = values[i];
            uint expected = bits == 32 ? value : value & ((1u << bits) - 1);
            Assert.Equal(expected, reader.ReadBits(bits));
        }

        Assert.Equal(0, reader.BitsRemaining);
        Assert.Equal(0u, reader.ReadBits(5));
        Assert.True(reader.IsOverflowed);
    }

    [Fact]
    public void Huffman_code_lengths_never_exceed_11_bits()
    {
        // Fibonacci-like counts give a degenerate tree far deeper than 11 levels.
        var counts = new int[256];
        int a = 1, b = 1;
        for (int s = 0; s < 30; s++)
        {
            counts[s] = a;
            (a, b) = (b, Math.Min(a + b, 1 << 28));
        }

        var lengths = new byte[256];
        int maxBits = HuffmanEncoder.BuildCodeLengths(counts, lengths);

        Assert.InRange(maxBits, 1, 11);
        double kraft = lengths.Where(l => l > 0).Sum(l => Math.Pow(2, -l));
        Assert.Equal(1.0, kraft, 10);
    }
}
