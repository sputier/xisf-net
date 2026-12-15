using Eleris.XisfNet.Compression;

namespace Eleris.XisfNet.Tests.Zstd;

/// <summary>The decoder reads what libzstd writes: the vectors of TestData/zstd, made by generate.mjs at many levels and settings.</summary>
public class ZstdDecoderVectorTests
{
    public static TheoryData<string> VectorFiles()
    {
        var data = new TheoryData<string>();
        foreach (var v in ZstdTestData.Vectors) data.Add(v.File);
        return data;
    }

    [Theory]
    [MemberData(nameof(VectorFiles))]
    public void A_libzstd_vector_decodes_to_the_original_data(string file)
    {
        var vector = ZstdTestData.Find(file);
        byte[] compressed = ZstdTestData.Read(vector);
        var output = new byte[vector.Size];

        int written = ZstdDecoder.Decompress(compressed, output);

        Assert.Equal(vector.Size, written);
        Assert.Equal(vector.Sha256, ZstdTestData.Sha256(output));
    }

    [Theory]
    [MemberData(nameof(VectorFiles))]
    public void A_libzstd_vector_is_refused_when_the_output_buffer_is_one_byte_short(string file)
    {
        var vector = ZstdTestData.Find(file);
        if (vector.Size == 0) return;
        byte[] compressed = ZstdTestData.Read(vector);

        var e = Assert.Throws<XisfCompressionException>(() => ZstdDecoder.Decompress(compressed, new byte[vector.Size - 1]));
        Assert.Contains($"{vector.Size - 1} bytes", e.Message);
    }

    [Fact]
    public void A_larger_output_buffer_receives_the_data_at_its_start()
    {
        var vector = ZstdTestData.Find("text40k-l19.zst");
        var output = new byte[vector.Size + 100];
        output.AsSpan(vector.Size).Fill(0xAB);

        int written = ZstdDecoder.Decompress(ZstdTestData.Read(vector), output);

        Assert.Equal(vector.Size, written);
        Assert.Equal(vector.Sha256, ZstdTestData.Sha256(output.AsSpan(0, written)));
        Assert.All(output[vector.Size..], b => Assert.Equal(0xAB, b));
    }

    [Fact]
    public void The_vectors_exercise_every_part_of_the_format()
    {
        var statistics = new ZstdDecodeStatistics();
        foreach (var vector in ZstdTestData.Vectors)
            ZstdDecoder.Decompress(ZstdTestData.Read(vector), new byte[vector.Size], statistics);

        // Direct (4-bit) Huffman weights and 3-byte sequence counts do not occur in these vectors; the encoder tests cover them.
        var missing = Enum.GetValues<ZstdFeature>()
            .Where(f => f is not (ZstdFeature.DirectHuffmanWeights or ZstdFeature.LargeSequenceCount) && statistics[f] == 0)
            .ToList();
        Assert.True(missing.Count == 0, "Not exercised by the vectors: " + string.Join(", ", missing));
    }
}
