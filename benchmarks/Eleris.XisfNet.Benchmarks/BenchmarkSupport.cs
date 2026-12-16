using System.Runtime.InteropServices;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Order;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Toolchains.InProcess.Emit;
using Eleris.XisfNet;
using Eleris.XisfNet.Compression;

/// <summary>
/// Shared configuration: memory diagnoser, a throughput column (MB/s of uncompressed data), median, declared order. The job runs fewer
/// iterations than the default one: the inputs are large and the operations long, so the default job would take hours. The
/// <c>XISFNET_BENCH_ITERATIONS</c> environment variable sets another number of iterations (with 2 warm-up iterations), to compare two
/// versions in less time.
/// </summary>
public sealed class XisfConfig : ManualConfig
{
    public XisfConfig()
    {
        var job = int.TryParse(Environment.GetEnvironmentVariable("XISFNET_BENCH_ITERATIONS"), out int iterations) && iterations > 0
            ? Job.Default.WithWarmupCount(2).WithIterationCount(iterations)
            : Job.Default.WithWarmupCount(3).WithIterationCount(10);
        // XISFNET_BENCH_IN_PROCESS=1 runs in the host process: needed when two copies of this project are under one directory
        // (BenchmarkDotNet then cannot tell which project to build), as when comparing two versions side by side.
        if (Environment.GetEnvironmentVariable("XISFNET_BENCH_IN_PROCESS") == "1") job = job.WithToolchain(InProcessEmitToolchain.Instance);
        AddJob(job.WithId("Codec"));
        AddDiagnoser(MemoryDiagnoser.Default);
        AddColumn(StatisticColumn.Median, new ThroughputColumn());
        WithOrderer(new DefaultOrderer(SummaryOrderPolicy.Declared, MethodOrderPolicy.Declared));
    }
}

/// <summary>
/// The size of the benchmark inputs. <see cref="Full"/> is the size of the real master light the float data comes from
/// (4144 x 2822 x 3 Float32, 140,332,416 bytes, about 134 MiB).
/// </summary>
public enum DataSize
{
    MiB1,
    MiB16,
    Full,
}

/// <summary>The kinds of benchmark data.</summary>
public enum DataKind
{
    /// <summary>The Float32 RGB pixels of a PixInsight master light (a real one when available, else a synthetic one), 4-byte items.</summary>
    Float32Rgb,

    /// <summary>A synthetic raw frame: 12-bit samples in 16 bits, Bayer pattern, sky background, noise and stars, 2-byte items.</summary>
    UInt16Raw,

    /// <summary>Random bytes: nothing to compress.</summary>
    Random,

    /// <summary>A short text repeated with rare changes: compresses extremely well.</summary>
    Repetitive,
}

/// <summary>
/// Throughput of the uncompressed data in MB/s (10^6 bytes per second), the unit of the LZ4 and Zstandard benchmarks: the size of the
/// input given by the <c>Size</c> parameter divided by the mean time.
/// </summary>
public sealed class ThroughputColumn : IColumn
{
    public string Id => nameof(ThroughputColumn);
    public string ColumnName => "MB/s";
    public bool AlwaysShow => true;
    public ColumnCategory Category => ColumnCategory.Custom;
    public int PriorityInCategory => 0;
    public bool IsNumeric => true;
    public UnitType UnitType => UnitType.Dimensionless;
    public string Legend => "Throughput of the uncompressed data, 10^6 bytes per second";
    public bool IsAvailable(Summary summary) => true;
    public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;
    public string GetValue(Summary summary, BenchmarkCase benchmarkCase) => GetValue(summary, benchmarkCase, SummaryStyle.Default);

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style)
    {
        var report = summary[benchmarkCase];
        var size = benchmarkCase.Parameters.Items.FirstOrDefault(p => p.Name == "Size")?.Value;
        if (report?.ResultStatistics is not { } stats || size is not DataSize dataSize) return "-";
        double seconds = stats.Mean / 1e9;
        return (BenchmarkData.Length(dataSize) / seconds / 1e6).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Builds the benchmark data, deterministically. The float data comes from the real master light
/// <c>temp/samples/masterLight_OH_RGB.xisf</c> (searched above the program directory, or named by the <c>XISFNET_BENCH_SAMPLE</c>
/// environment variable) when it is present; otherwise a synthetic image of the same geometry is used. The file is only read.
/// </summary>
public static class BenchmarkData
{
    /// <summary>Width, height and channels of the master light.</summary>
    public const int Width = 4144, Height = 2822, Channels = 3;

    /// <summary>The size in bytes of the master light pixels (Float32).</summary>
    public const int FullLength = Width * Height * Channels * 4;

    public static int Length(DataSize size) => size switch
    {
        DataSize.MiB1 => 1 << 20,
        DataSize.MiB16 => 16 << 20,
        _ => FullLength,
    };

    /// <summary>The size of the items of the data, the item size of byte shuffling.</summary>
    public static int ItemSize(DataKind kind) => kind switch
    {
        DataKind.Float32Rgb => 4,
        DataKind.UInt16Raw => 2,
        _ => 1,
    };

    /// <summary>Whether the float data comes from the real master light (false: synthetic).</summary>
    public static bool UsesRealSample => SamplePath() is not null;

    /// <summary>The data, as the bytes of the pixels in little-endian order (not shuffled).</summary>
    public static byte[] Get(DataKind kind, DataSize size)
    {
        byte[] full = kind switch
        {
            DataKind.Float32Rgb => FloatImage(),
            DataKind.UInt16Raw => RawFrame(FullLength),
            DataKind.Random => RandomBytes(FullLength),
            _ => Repetitive(FullLength),
        };
        int length = Length(size);
        return length == full.Length ? full : full.AsSpan(0, length).ToArray();
    }

    /// <summary>
    /// The bytes a codec sees when the library writes the data with its default settings: shuffled by item (<c>+sh</c>) when the items
    /// are larger than a byte.
    /// </summary>
    public static byte[] CodecInput(DataKind kind, DataSize size)
    {
        byte[] data = Get(kind, size);
        int itemSize = ItemSize(kind);
        if (itemSize == 1) return data;
        var shuffled = new byte[data.Length];
        ByteShuffling.Shuffle(data, shuffled, itemSize);
        return shuffled;
    }

    private static string? SamplePath()
    {
        string? fromEnvironment = Environment.GetEnvironmentVariable("XISFNET_BENCH_SAMPLE");
        if (!string.IsNullOrEmpty(fromEnvironment) && File.Exists(fromEnvironment)) return fromEnvironment;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "temp", "samples", "masterLight_OH_RGB.xisf");
            if (File.Exists(candidate)) return candidate;
            // From a git worktree under .claude/worktrees or another clone next to the main one.
            candidate = Path.Combine(dir.FullName, "xisf-net", "temp", "samples", "masterLight_OH_RGB.xisf");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static byte[] FloatImage()
    {
        string? path = SamplePath();
        if (path is not null)
        {
            using var file = XisfFile.Open(path);
            float[] pixels = file.Images[0].ReadPixels<float>();
            if (pixels.Length * 4 == FullLength) return MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray();
        }
        return SyntheticFloatImage();
    }

    /// <summary>A master light look-alike: a smooth sky gradient per channel, stars, and Gaussian noise of a stacked image.</summary>
    private static byte[] SyntheticFloatImage()
    {
        var rng = new Random(20261215);
        var pixels = new float[Width * Height * Channels];
        var stars = Stars(rng, 3000);
        for (int c = 0; c < Channels; c++)
        {
            float level = 0.08f + 0.02f * c;
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    double background = level + 0.01 * x / Width + 0.006 * Math.Sin(y / 400.0);
                    pixels[(c * Height + y) * Width + x] = (float)(background + 0.002 * Gaussian(rng));
                }
            }
            foreach (var (sx, sy, flux) in stars) AddStar(pixels.AsSpan(c * Width * Height, Width * Height), sx, sy, flux, 1.0);
        }
        foreach (ref float p in pixels.AsSpan()) p = Math.Clamp(p, 0f, 1f);
        return MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray();
    }

    /// <summary>
    /// A raw one-shot-colour frame: 12-bit values stored in 16 bits (as many cameras do, values up to 4095), an RGGB Bayer pattern,
    /// a bias of 256 ADU, sky background, read and shot noise, and stars.
    /// </summary>
    private static byte[] RawFrame(int length)
    {
        var rng = new Random(42);
        int count = length / 2;
        int width = 4144;
        int height = (count + width - 1) / width;
        var values = new float[width * height];
        var stars = Stars(rng, 2000, width, height);
        foreach (var (sx, sy, flux) in stars) AddStar(values, sx, sy, flux * 3000, 1.4, width, height);
        var data = new byte[length];
        for (int i = 0; i < count; i++)
        {
            int x = i % width, y = i / width;
            double gain = ((x & 1) + (y & 1)) switch { 0 => 0.7, 1 => 1.0, _ => 0.55 };
            double sky = 180 + 40.0 * x / width;
            double signal = gain * (sky + values[i]);
            double noise = Math.Sqrt(signal + 25) * Gaussian(rng);
            ushort value = (ushort)Math.Clamp(Math.Round(256 + signal + noise), 0, 4095);
            data[2 * i] = (byte)value;
            data[2 * i + 1] = (byte)(value >> 8);
        }
        return data;
    }

    private static byte[] RandomBytes(int length)
    {
        var data = new byte[length];
        new Random(7).NextBytes(data);
        return data;
    }

    /// <summary>A text of 1000 bytes repeated, one byte in 997 changed.</summary>
    private static byte[] Repetitive(int length)
    {
        var rng = new Random(11);
        var pattern = new byte[1000];
        for (int i = 0; i < pattern.Length; i++) pattern[i] = (byte)"XISF repetitive data, "[i % 22];
        var data = new byte[length];
        for (int i = 0; i < length; i++) data[i] = pattern[i % pattern.Length];
        for (int i = 0; i < length; i += 997) data[i] = (byte)rng.Next(256);
        return data;
    }

    private static List<(int X, int Y, double Flux)> Stars(Random rng, int count, int width = Width, int height = Height)
    {
        var stars = new List<(int, int, double)>(count);
        for (int i = 0; i < count; i++) stars.Add((rng.Next(width), rng.Next(height), Math.Pow(rng.NextDouble(), 4) * 0.8));
        return stars;
    }

    private static void AddStar(Span<float> plane, int sx, int sy, double flux, double sigma, int width = Width, int height = Height)
    {
        int radius = (int)Math.Ceiling(4 * sigma);
        for (int y = Math.Max(0, sy - radius); y <= Math.Min(height - 1, sy + radius); y++)
        {
            for (int x = Math.Max(0, sx - radius); x <= Math.Min(width - 1, sx + radius); x++)
            {
                double r2 = (x - sx) * (x - sx) + (y - sy) * (y - sy);
                plane[y * width + x] += (float)(flux * Math.Exp(-r2 / (2 * sigma * sigma)));
            }
        }
    }

    private static double Gaussian(Random rng)
    {
        double u1 = 1.0 - rng.NextDouble();
        double u2 = rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }
}
