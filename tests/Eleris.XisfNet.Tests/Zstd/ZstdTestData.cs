using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Eleris.XisfNet.Tests.Zstd;

/// <summary>The libzstd vectors of TestData/zstd (see generate.mjs) and data generators for the Zstandard tests.</summary>
internal static class ZstdTestData
{
    public static string Directory => Path.Combine(AppContext.BaseDirectory, "TestData", "zstd");

    public sealed record Vector(string File, int Size, string Sha256, int Compressed);

    private static readonly Lazy<Vector[]> Manifest = new(() =>
        JsonSerializer.Deserialize<Vector[]>(File.ReadAllText(Path.Combine(Directory, "manifest.json")),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!);

    public static IReadOnlyList<Vector> Vectors => Manifest.Value;

    public static Vector Find(string file) => Vectors.Single(v => v.File == file);

    public static byte[] Read(Vector vector) => File.ReadAllBytes(Path.Combine(Directory, vector.File));

    public static string Sha256(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(data));

    /// <summary>Pseudo-English text.</summary>
    public static byte[] Text(int size, int seed)
    {
        string[] words = ("the of and to in is that for it as was with be by on not he this are or his from at which but have an they " +
            "nebula exposure telescope pixel calibration flat dark bias frame stack integration star galaxy cluster filter").Split(' ');
        var rng = new Random(seed);
        var sb = new StringBuilder(size + 100);
        while (sb.Length < size) sb.Append(words[rng.Next(words.Length)]).Append(rng.Next(9) == 0 ? ".\n" : " ");
        return Encoding.ASCII.GetBytes(sb.ToString(0, size));
    }

    public static byte[] Random(int size, int seed)
    {
        var data = new byte[size];
        new Random(seed).NextBytes(data);
        return data;
    }

    /// <summary>Bytes with a skewed distribution: few matches, but Huffman coding pays.</summary>
    public static byte[] Skewed(int size, int seed)
    {
        var rng = new Random(seed);
        var data = new byte[size];
        for (int i = 0; i < size; i++) data[i] = (byte)(Math.Min(255, (int)(-Math.Log(rng.NextDouble() + 1e-12) * 10)) ^ 0x41);
        return data;
    }

    /// <summary>A 16-bit little-endian image: gradient, Gaussian noise and stars.</summary>
    public static byte[] Image16(int width, int height, int seed, double noise)
    {
        var rng = new Random(seed);
        var data = new byte[width * height * 2];
        var stars = Enumerable.Range(0, width * height / 400)
            .Select(_ => (X: rng.NextDouble() * width, Y: rng.NextDouble() * height, Flux: 2000 + rng.NextDouble() * 40000)).ToArray();
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double gaussian = Math.Sqrt(-2 * Math.Log(rng.NextDouble() + 1e-12)) * Math.Cos(2 * Math.PI * rng.NextDouble());
                double v = 1000 + x * 0.8 + y * 0.3 + gaussian * noise;
                foreach (var (sx, sy, flux) in stars)
                {
                    double d2 = (x - sx) * (x - sx) + (y - sy) * (y - sy);
                    if (d2 < 64) v += flux * Math.Exp(-d2 / 3);
                }

                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2 * (y * width + x)), (ushort)Math.Clamp(Math.Round(v), 0, 65535));
            }
        }

        return data;
    }

    /// <summary>A repeated motif with rare changes: long matches and repeat offsets.</summary>
    public static byte[] Pattern(int size, int seed)
    {
        var rng = new Random(seed);
        byte[] unit = Encoding.ASCII.GetBytes("XISF-pattern:0123456789abcdef;");
        var data = new byte[size];
        for (int i = 0; i < size; i++) data[i] = unit[i % unit.Length];
        for (int i = 0; i < size / 400; i++) data[rng.Next(size)] = (byte)rng.Next(256);
        return data;
    }

    /// <summary>A variety of inputs for round trips: name and data.</summary>
    public static IEnumerable<(string Name, byte[] Data)> Corpus()
    {
        yield return ("empty", []);
        yield return ("one byte", [42]);
        yield return ("two bytes", [1, 2]);
        yield return ("short text", Encoding.ASCII.GetBytes("XISF: Extensible Image Serialization Format."));
        yield return ("text 50k", Text(50_000, 1));
        yield return ("text 300k", Text(300_000, 2));
        yield return ("random 5k", Random(5000, 3));
        yield return ("random 140k", Random(140_000, 4));
        yield return ("skewed 70k", Skewed(70_000, 5));
        yield return ("zeros 300k", new byte[300_000]);
        yield return ("pattern 200k", Pattern(200_000, 6));
        yield return ("image16 noisy", Image16(200, 150, 7, 15));
        yield return ("image16 smooth 600k", Image16(600, 500, 8, 1.5));
        yield return ("zeros then random", [.. new byte[131_072], .. Random(1000, 9), .. new byte[5000]]);
        yield return ("block boundary pattern", [.. Pattern(131_072 + 17, 10)]);
    }
}

/// <summary>Runs libzstd through Node.js (TestData/zstd/libzstd.mjs), when a Node.js with zstd is installed.</summary>
internal static class Libzstd
{
    private static readonly Lazy<string?> Unavailable = new(() =>
    {
        var (exit, output) = Run("check");
        return exit == 0 ? null : $"Node.js with zstd (22.15 or later) is not available: {output}".Trim();
    });

    /// <summary>Why libzstd cannot be used, or null when it can.</summary>
    public static string? UnavailableReason => Unavailable.Value;

    public static (int ExitCode, string Output) Run(params string[] args)
    {
        var psi = new ProcessStartInfo("node") { RedirectStandardOutput = true, RedirectStandardError = true };
        psi.ArgumentList.Add(Path.Combine(ZstdTestData.Directory, "libzstd.mjs"));
        foreach (string a in args) psi.ArgumentList.Add(a);
        try
        {
            using var process = Process.Start(psi)!;
            var stderr = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(TimeSpan.FromMinutes(5)))
            {
                process.Kill(entireProcessTree: true);
                return (-1, "node did not finish within 5 minutes: " + output);
            }
            return (process.ExitCode, output + stderr.Result);
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            return (-1, "node was not found (" + e.Message + ")");
        }
    }
}
