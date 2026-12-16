using System.Text;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Order;
using Eleris.XisfNet;

/// <summary>Shared configuration: memory diagnoser, median, declared order of the methods.</summary>
public sealed class IoConfig : ManualConfig
{
    public IoConfig()
    {
        AddDiagnoser(MemoryDiagnoser.Default);
        AddColumn(StatisticColumn.Median);
        WithOrderer(new DefaultOrderer(SummaryOrderPolicy.Declared, MethodOrderPolicy.Declared));
    }
}

/// <summary>The synthetic images of the benchmarks.</summary>
public enum DataSet
{
    /// <summary>A raw frame of a 24 Mpx monochrome camera: UInt16, 6248 x 4176, one channel (52 MB).</summary>
    Mono16,

    /// <summary>A master light as PixInsight writes it: Float32, 4144 x 2822, three channels, planar (140 MB).</summary>
    Rgb32,
}

/// <summary>
/// The ways the pixels are stored in the benchmark files. LZ4 is left out: it finds no repeated sequence in noisy pixels, even shuffled,
/// so the writer stores such a block uncompressed and the figures would be those of <see cref="None"/>.
/// </summary>
public enum Codec
{
    None,
    Zlib,
    ZstdSh,
}

/// <summary>
/// The files of the benchmarks. The synthetic files are written once, by the library itself, in <c>XISFNET_BENCH_DATA</c> (by default
/// <c>%TEMP%/xisfnet-bench</c>) and reused. The real file, a PixInsight master light, is the one named by <c>XISFNET_BENCH_SAMPLE</c>:
/// it is only read, never written.
/// </summary>
public static class BenchmarkData
{
    public static string Directory
    {
        get
        {
            string dir = Environment.GetEnvironmentVariable("XISFNET_BENCH_DATA") is { Length: > 0 } d
                ? d
                : Path.Combine(Path.GetTempPath(), "xisfnet-bench");
            System.IO.Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>The real file named by <c>XISFNET_BENCH_SAMPLE</c>, or null when it is not set or does not exist.</summary>
    public static string? Sample =>
        Environment.GetEnvironmentVariable("XISFNET_BENCH_SAMPLE") is { Length: > 0 } path && File.Exists(path) ? path : null;

    public static (int Width, int Height, int Channels) Geometry(DataSet set) => set switch
    {
        DataSet.Mono16 => (6248, 4176, 1),
        _ => (4144, 2822, 3),
    };

    public static XisfCompression? Compression(Codec codec) => codec switch
    {
        Codec.Zlib => XisfCompression.Zlib,
        Codec.ZstdSh => XisfCompression.Zstd,
        _ => null,
    };

    public static XisfWriteOptions WriteOptions(Codec codec, bool checksum) =>
        new() { ChecksumAlgorithm = checksum ? XisfChecksumAlgorithm.Sha1 : XisfChecksumAlgorithm.None, Compression = Compression(codec) };

    /// <summary>The path of a synthetic file, written the first time it is asked for.</summary>
    public static string SyntheticFile(DataSet set, Codec codec, bool checksum)
    {
        string path = Path.Combine(Directory, $"{set}-{codec}-{(checksum ? "sha1" : "nosum")}.xisf");
        if (!File.Exists(path))
        {
            var file = new XisfFile();
            file.Images.Add(CreateImage(set));
            file.Save(path, WriteOptions(codec, checksum));
        }
        return path;
    }

    /// <summary>A synthetic image of the set, the same every time.</summary>
    public static XisfImage CreateImage(DataSet set)
    {
        var (w, h, c) = Geometry(set);
        var random = new Random(28);
        XisfImage image;
        if (set == DataSet.Mono16)
        {
            // A sky background around 1000 ADU with noise of about 20 ADU and a gradient, as a 12-bit camera gives in 16 bits.
            var samples = new ushort[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    samples[y * w + x] = (ushort)Math.Clamp(1000 + x / 50 + y / 80 + Noise(random) * 20, 0, 4095);
            AddStars(samples, w, h, random, v => (ushort)Math.Min(4095, v));
            image = XisfImage.Create<ushort>(samples, w, h);
            image.ColorSpace = XisfColorSpace.Gray;
        }
        else
        {
            // A stacked image: a background near 0.1 with little noise, in [0, 1], one plane per channel.
            var samples = new float[w * h * c];
            for (int k = 0; k < c; k++)
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        samples[(k * h + y) * w + x] = (float)Math.Clamp(0.1 + 0.01 * k + x * 1e-6 + Noise(random) * 0.004, 0, 1);
            for (int k = 0; k < c; k++)
                AddStars(samples.AsSpan(k * w * h, w * h), w, h, random, v => (float)Math.Min(1.0, v / 4095.0));
            image = XisfImage.Create<float>(samples, w, h, c);
            image.ColorSpace = XisfColorSpace.Rgb;
        }
        image.ImageType = "Light";
        for (int i = 0; i < 40; i++)
            image.FitsKeywords.Add(new XisfFitsKeyword($"KEY{i}", (i * 1.5).ToString(System.Globalization.CultureInfo.InvariantCulture), "a keyword"));
        return image;
    }

    private static double Noise(Random random) => random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5;

    private static void AddStars<T>(Span<T> samples, int w, int h, Random random, Func<double, T> convert)
    {
        for (int s = 0; s < 3000; s++)
        {
            int cx = random.Next(4, w - 4), cy = random.Next(4, h - 4);
            double peak = 500 + random.NextDouble() * 3000;
            for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                    samples[(cy + dy) * w + cx + dx] = convert(1000 + peak * Math.Exp(-(dx * dx + dy * dy) / 2.0));
        }
    }

    /// <summary>
    /// A file whose header is about the size of the one of a PixInsight master light (1.2 MB): a long processing history in a string
    /// property, as PixInsight writes it, with entities; the pixels are small.
    /// </summary>
    public static string LargeHeaderFile()
    {
        string path = Path.Combine(Directory, "large-header.xisf");
        if (!File.Exists(path))
        {
            var history = new StringBuilder();
            for (int i = 0; history.Length < 1_100_000; i++)
                history.Append("<instance class=\"ImageIntegration\" id=\"").Append(i).Append("\"><parameter id=\"pedestal\" value=\"0\"/><td id=\"rejected\" value=\"")
                    .Append(i * 7).Append("\"/></instance>\n");
            var image = XisfImage.Create<float>(new float[64 * 64], 64, 64);
            image.Properties.Set(new XisfProperty("PixInsight:ProcessingHistory", history.ToString()));
            for (int i = 0; i < 60; i++)
                image.FitsKeywords.Add(new XisfFitsKeyword($"KEY{i}", "'value'", "a comment of a keyword"));
            for (int i = 0; i < 40; i++)
                image.Properties.Set(new XisfProperty($"PCL:Value{i}", XisfPropertyType.Float64, i * 0.5));
            var file = new XisfFile();
            file.Images.Add(image);
            file.Save(path);
        }
        return path;
    }

    /// <summary>A scratch path in the data directory, removed by the caller.</summary>
    public static string TempFile(string extension = ".xisf") => Path.Combine(Directory, "out-" + Guid.NewGuid().ToString("N") + extension);

    public static void Delete(string path)
    {
        try
        {
            File.Delete(path);
            File.Delete(Path.ChangeExtension(path, ".xisb"));
        }
        catch (IOException)
        {
            // Best effort: a scratch file of the data directory.
        }
    }
}
