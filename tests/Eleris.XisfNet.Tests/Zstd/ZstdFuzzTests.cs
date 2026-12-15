using System.Runtime.ExceptionServices;
using Eleris.XisfNet.Compression;

namespace Eleris.XisfNet.Tests.Zstd;

/// <summary>
/// Mutation fuzzing: damaged frames decode or are refused with <see cref="XisfCompressionException"/>, never with an out-of-range index,
/// an overflow, an out-of-memory error or a hang. Deterministic (fixed seeds) so that a failure can be reproduced from its message;
/// XISFNET_FUZZ_ROUNDS raises the number of mutations per frame for a deeper, slower run.
/// </summary>
public class ZstdFuzzTests
{
    private static int Rounds => int.TryParse(Environment.GetEnvironmentVariable("XISFNET_FUZZ_ROUNDS"), out int n) ? n : 400;

    /// <summary>Valid frames without checksum (a checksum would catch most damage before the deeper checks are reached).</summary>
    private static IEnumerable<(string Name, byte[] Frame, int Size)> Corpus()
    {
        foreach (string file in new[]
                 {
                     "text40k-l1.zst", "text40k-l19.zst", "skewed30k-l3.zst", "image16-l22.zst", "float32-l9.zst", "pattern100k-l-5.zst",
                     "text40k-w10.zst", "rle-literals.zst", "multiframe.zst", "mixed-strategy7.zst", "short-l3.zst",
                 })
        {
            var vector = ZstdTestData.Find(file);
            yield return (file, ZstdTestData.Read(vector), vector.Size);
        }

        foreach (int level in new[] { 1, 4, 9 })
        {
            byte[] data = [.. ZstdTestData.Text(3000, level), .. ZstdTestData.Image16(40, 30, level, 6), .. ZstdTestData.Skewed(1500, level)];
            yield return ($"encoder level {level}", ZstdEncoder.Compress(data, level), data.Length);
        }
    }

    private static byte[] Mutate(byte[] frame, Random rng)
    {
        byte[] m = (byte[])frame.Clone();
        switch (rng.Next(6))
        {
            case 0:
                m[rng.Next(m.Length)] ^= (byte)(1 << rng.Next(8));
                break;
            case 1:
                for (int i = rng.Next(1, 6); i > 0; i--) m[rng.Next(m.Length)] = (byte)rng.Next(256);
                break;
            case 2:
                return m[..rng.Next(m.Length)];
            case 3:
                int at = rng.Next(m.Length);
                return [.. m[..at], (byte)rng.Next(256), .. m[at..]];
            case 4:
                int from = rng.Next(m.Length);
                return [.. m[..from], .. m[Math.Min(m.Length, from + rng.Next(1, 8))..]];
            default:
                // Header and table bytes are the most sensitive: damage the first bytes of the frame more often.
                m[rng.Next(Math.Min(m.Length, 40))] = (byte)rng.Next(256);
                break;
        }

        return m;
    }

    [Fact]
    public void Damaged_frames_only_ever_fail_with_XisfCompressionException()
    {
        int seed = 0;
        foreach (var (name, frame, size) in Corpus())
        {
            for (int round = 0; round < Rounds; round++, seed++)
            {
                byte[] damaged = Mutate(frame, new Random(seed));
                int outputSize = new Random(seed + 1).Next(4) == 0 ? size / 2 : size + 64;
                try
                {
                    ZstdDecoder.Decompress(damaged, new byte[outputSize]);
                }
                catch (XisfCompressionException)
                {
                }
                catch (Exception e)
                {
                    ExceptionDispatchInfo.Throw(new Xunit.Sdk.XunitException(
                        $"{name}, seed {seed}: {e.GetType().Name} escaped: {e.Message}\n{e.StackTrace}"));
                }
            }
        }
    }

    [Fact]
    public void Random_bytes_after_a_valid_magic_number_only_fail_with_XisfCompressionException()
    {
        var rng = new Random(77);
        for (int round = 0; round < 20 * Rounds; round++)
        {
            var data = new byte[4 + rng.Next(1, 200)];
            rng.NextBytes(data);
            data[0] = 0x28;
            data[1] = 0xB5;
            data[2] = 0x2F;
            data[3] = 0xFD;
            data[4] &= 0xF7;   // the reserved bit clear, to go beyond the header more often
            try
            {
                ZstdDecoder.Decompress(data, new byte[rng.Next(0, 5000)]);
            }
            catch (XisfCompressionException)
            {
            }
            catch (Exception e)
            {
                ExceptionDispatchInfo.Throw(new Xunit.Sdk.XunitException($"round {round}: {e.GetType().Name} escaped: {e.Message}\n{e.StackTrace}"));
            }
        }
    }
}
