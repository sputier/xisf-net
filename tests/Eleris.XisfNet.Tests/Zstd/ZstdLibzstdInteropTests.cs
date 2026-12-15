using Eleris.XisfNet.Compression;
using Xunit.Abstractions;

namespace Eleris.XisfNet.Tests.Zstd;

/// <summary>
/// Interoperability with libzstd, the reference implementation, run through Node.js (22.15 or later has zstd built in). Without it
/// the tests pass after writing why they did not run; XISFNET_REQUIRE_LIBZSTD=1 makes them fail instead.
/// </summary>
public class ZstdLibzstdInteropTests(ITestOutputHelper output)
{
    private bool Available()
    {
        string? reason = Libzstd.UnavailableReason;
        if (reason is null) return true;
        Assert.True(Environment.GetEnvironmentVariable("XISFNET_REQUIRE_LIBZSTD") != "1", reason);
        output.WriteLine($"Skipped: {reason}");
        return false;
    }

    private static string NewDirectory()
    {
        string dir = Path.Combine(Path.GetTempPath(), "xisfnet-zstd-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void Libzstd_decodes_what_the_encoder_writes_at_every_level()
    {
        if (!Available()) return;
        string dir = NewDirectory();
        try
        {
            var expected = new Dictionary<string, byte[]>();
            int index = 0;
            foreach (var (_, data) in ZstdTestData.Corpus())
            {
                for (int level = ZstdEncoder.MinLevel; level <= ZstdEncoder.MaxLevel; level++)
                {
                    bool checksum = (level + index) % 2 == 0;
                    string name = $"c{index}-l{level}";
                    File.WriteAllBytes(Path.Combine(dir, name + ".zst"), ZstdEncoder.Compress(data, level, checksum));
                    expected[name] = data;
                }

                index++;
            }

            var (exit, log) = Libzstd.Run("decompress", dir);
            Assert.True(exit == 0, log);
            foreach (var (name, data) in expected)
                Assert.True(File.ReadAllBytes(Path.Combine(dir, name + ".out")).AsSpan().SequenceEqual(data), $"{name}: libzstd decodes other data");
            output.WriteLine($"libzstd decoded {expected.Count} frames written by the encoder.");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void The_decoder_reads_what_libzstd_writes_from_fresh_data_at_many_levels()
    {
        if (!Available()) return;
        string dir = NewDirectory();
        try
        {
            var inputs = new Dictionary<string, byte[]>();
            int index = 0;
            foreach (var (_, data) in ZstdTestData.Corpus())
            {
                string name = $"d{index++}";
                File.WriteAllBytes(Path.Combine(dir, name + ".bin"), data);
                inputs[name] = data;
            }

            var (exit, log) = Libzstd.Run("compress", dir, "-7,-1,1,2,4,6,8,12,15,18,20,22");
            Assert.True(exit == 0, log);
            int frames = 0;
            foreach (string file in Directory.GetFiles(dir, "*.zst"))
            {
                string name = Path.GetFileName(file).Split('.')[0];
                byte[] data = inputs[name];
                var decoded = new byte[data.Length];
                Assert.Equal(data.Length, ZstdDecoder.Decompress(File.ReadAllBytes(file), decoded));
                Assert.True(decoded.AsSpan().SequenceEqual(data), Path.GetFileName(file));
                frames++;
            }

            output.WriteLine($"Decoded {frames} frames written by libzstd.");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
