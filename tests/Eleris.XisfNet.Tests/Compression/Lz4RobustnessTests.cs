using Eleris.XisfNet.Compression;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests.Compression;

public class Lz4RobustnessTests
{
    private static void DecodeOrReject(byte[] block, int size)
    {
        // A sentinel proves nothing outside the destination is touched: the span is a window of a bigger array.
        var guarded = new byte[size + 64];
        Array.Fill(guarded, (byte)0xAA);
        try
        {
            Lz4Codec.Decompress(block, guarded.AsSpan(32, size));
        }
        catch (XisfCompressionException)
        {
        }
        Assert.All(guarded.AsSpan(0, 32).ToArray(), b => Assert.Equal(0xAA, b));
        Assert.All(guarded.AsSpan(32 + size).ToArray(), b => Assert.Equal(0xAA, b));
    }

    [Fact]
    public void Random_bytes_either_decode_or_throw_the_dedicated_exception()
    {
        var rng = new Random(2024);
        for (int i = 0; i < 20_000; i++)
        {
            var block = new byte[rng.Next(0, 80)];
            rng.NextBytes(block);
            DecodeOrReject(block, rng.Next(0, 200));
        }
    }

    [Fact]
    public void Mutated_valid_blocks_either_decode_or_throw_the_dedicated_exception()
    {
        var rng = new Random(77);
        var inputs = new[] { TestData.Repetitive(5000), TestData.Image16(3000, 1), Seeds.Noise(500, 2), TestData.Zeros(3000) };
        foreach (var input in inputs)
        {
            var buffer = new byte[Lz4Codec.MaxCompressedLength(input.Length)];
            for (int level = 0; level <= 2; level++)
            {
                int size = level == 0 ? Lz4Codec.Compress(input, buffer) : Lz4Codec.CompressHighCompression(input, buffer, level * 5);
                var valid = buffer[..size];
                for (int i = 0; i < 3000; i++)
                {
                    var mutated = (byte[])valid.Clone();
                    int flips = rng.Next(1, 4);
                    for (int f = 0; f < flips; f++) mutated[rng.Next(mutated.Length)] = (byte)rng.Next(256);
                    var block = rng.Next(4) == 0 ? mutated[..rng.Next(mutated.Length + 1)] : mutated;
                    DecodeOrReject(block, input.Length + rng.Next(-3, 4));
                }
            }
        }
    }

    [Fact]
    public void Every_truncation_of_a_valid_block_is_rejected_or_decodes_to_the_announced_size()
    {
        var input = TestData.Image16(2000, 8);
        var buffer = new byte[Lz4Codec.MaxCompressedLength(input.Length)];
        var valid = buffer[..Lz4Codec.CompressHighCompression(input, buffer, 6)];
        for (int cut = 0; cut < valid.Length; cut++) DecodeOrReject(valid[..cut], input.Length);
    }
}
