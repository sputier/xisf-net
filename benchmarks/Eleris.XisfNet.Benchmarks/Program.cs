using System.Diagnostics;
using System.Globalization;
using BenchmarkDotNet.Running;
using Eleris.XisfNet.Blocks;
using Eleris.XisfNet.Compression;

// Run everything:              dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks -- --filter "*"
// Pick a class:                dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks -- --filter "*Lz4Benchmarks*"
// Quick, less accurate run:    add  --job short
// List the benchmarks:         add  --list flat
// Compression ratios:          dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks -- ratios [MiB1|MiB16|Full]
// Inputs for the native tools: dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks -- dump <directory> [MiB1|MiB16|Full]
switch (args.FirstOrDefault())
{
    case "ratios":
        PrintRatios(args.Length > 1 ? Enum.Parse<DataSize>(args[1]) : DataSize.MiB16);
        break;
    case "dump":
        if (args.Length < 2)
        {
            Console.Error.WriteLine("dump <directory> [MiB1|MiB16|Full]");
            return 2;
        }
        Dump(args[1], args.Length > 2 ? Enum.Parse<DataSize>(args[2]) : DataSize.MiB16);
        break;
    case "quick":
        Quick(args.Length > 1 ? Enum.Parse<DataSize>(args[1]) : DataSize.MiB16, args.Length > 2 ? args[2] : "", args.Length > 3 ? Enum.Parse<DataKind>(args[3]) : null);
        break;
    default:
        // High priority also for the in-process toolchain (--inProcess), which BenchmarkDotNet does not raise.
        using (var self = Process.GetCurrentProcess()) self.PriorityClass = ProcessPriorityClass.High;
        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
        break;
}
return 0;

// The compression ratio (uncompressed / compressed) of every codec and level, on the data a codec sees by default.
static void PrintRatios(DataSize size)
{
    Console.WriteLine($"Float data: {(BenchmarkData.UsesRealSample ? "real master light" : "synthetic")}; size {BenchmarkData.Length(size)} bytes.");
    var codecs = new List<(string Name, Func<byte[], int> Compress)>
    {
        ("lz4", d => Lz4Codec.Compress(d, new byte[Lz4Codec.MaxCompressedLength(d.Length)])),
    };
    foreach (int level in new[] { 1, 3, 6, 9, 12 })
        codecs.Add(($"lz4hc {level}", d => Lz4Codec.CompressHighCompression(d, new byte[Lz4Codec.MaxCompressedLength(d.Length)], level)));
    for (int level = 1; level <= 9; level++)
    {
        int l = level;
        codecs.Add(($"zstd {l}", d => ZstdEncoder.Compress(d, l).Length));
    }
    foreach (int level in new[] { 1, 6, 9 })
        codecs.Add(($"zlib {level}", d => ZlibBlockCodec.Instance.Compress(d, level).Length));

    var kinds = Enum.GetValues<DataKind>();
    Console.WriteLine("| Codec | " + string.Join(" | ", kinds) + " |");
    Console.WriteLine("| --- |" + string.Concat(kinds.Select(_ => " ---: |")));
    var inputs = kinds.Select(k => BenchmarkData.CodecInput(k, size)).ToArray();
    foreach (var (name, compress) in codecs)
    {
        var cells = inputs.Select(input =>
        {
            int length = compress(input);
            return ((double)input.Length / length).ToString("F3", CultureInfo.InvariantCulture);
        });
        Console.WriteLine($"| {name} | {string.Join(" | ", cells)} |");
    }
}

// A quick check while working on the codecs, not a substitute for the benchmarks: the median of a few runs of each operation, at high
// priority, in MB/s of uncompressed data. The optional filter keeps the operations whose name contains it, and a kind of data can be
// chosen:  quick MiB16 "zstd 3 compress" UInt16Raw
static void Quick(DataSize size, string filter, DataKind? only)
{
    using var process = Process.GetCurrentProcess();
    process.PriorityClass = ProcessPriorityClass.High;
    var operations = new List<(string Name, Func<byte[], Action> Prepare)>
    {
        ("lz4 compress", d => { var b = new byte[Lz4Codec.MaxCompressedLength(d.Length)]; return () => Lz4Codec.Compress(d, b); }),
        ("lz4 decompress", d => { var b = new byte[Lz4Codec.MaxCompressedLength(d.Length)]; int n = Lz4Codec.Compress(d, b); var o = new byte[d.Length]; return () => Lz4Codec.Decompress(b.AsSpan(0, n), o); }),
        ("lz4hc 9 compress", d => { var b = new byte[Lz4Codec.MaxCompressedLength(d.Length)]; return () => Lz4Codec.CompressHighCompression(d, b, 9); }),
        ("zstd 1 compress", d => { var b = new byte[ZstdEncoder.GetMaxCompressedLength(d.Length)]; return () => ZstdEncoder.Compress(d, b, 1); }),
        ("zstd 3 compress", d => { var b = new byte[ZstdEncoder.GetMaxCompressedLength(d.Length)]; return () => ZstdEncoder.Compress(d, b, 3); }),
        ("zstd 9 compress", d => { var b = new byte[ZstdEncoder.GetMaxCompressedLength(d.Length)]; return () => ZstdEncoder.Compress(d, b, 9); }),
        ("zstd 3 decompress", d => { var c = ZstdEncoder.Compress(d, 3); var o = new byte[d.Length]; return () => ZstdDecoder.Decompress(c, o); }),
        ("zstd 3 decompress checksum", d => { var c = ZstdEncoder.Compress(d, 3, true); var o = new byte[d.Length]; return () => ZstdDecoder.Decompress(c, o); }),
        ("zlib 6 compress", d => () => ZlibBlockCodec.Instance.Compress(d, 6)),
        ("zlib 6 decompress", d => { var c = ZlibBlockCodec.Instance.Compress(d, 6); var o = new byte[d.Length]; return () => ZlibBlockCodec.Instance.Decompress(c, o); }),
    };
    var kinds = only is { } k0 ? [k0] : Enum.GetValues<DataKind>();
    var inputs = kinds.ToDictionary(k => k, k => BenchmarkData.CodecInput(k, size));
    Console.WriteLine($"| Operation | {string.Join(" | ", kinds)} |");
    Console.WriteLine("| --- |" + string.Concat(kinds.Select(_ => " ---: |")));
    foreach (var (name, prepare) in operations.Where(o => o.Name.Contains(filter, StringComparison.Ordinal)))
        Console.WriteLine($"| {name} | {string.Join(" | ", kinds.Select(k => Speed(inputs[k].Length, prepare(inputs[k]))))} |");

    var raw = BenchmarkData.Get(DataKind.Float32Rgb, size);
    var output = new byte[raw.Length];
    foreach (int itemSize in new[] { 2, 4, 8, 16, 3 })
    {
        if (!"shuffle".Contains(filter, StringComparison.Ordinal)) break;
        Console.WriteLine($"| shuffle {itemSize} | {Speed(raw.Length, () => ByteShuffling.Shuffle(raw, output, itemSize))} | unshuffle | {Speed(raw.Length, () => ByteShuffling.Unshuffle(raw, output, itemSize))} | |");
    }
    foreach (string codec in new[] { "lz4", "zstd" })
    {
        if (!"block".Contains(filter, StringComparison.Ordinal)) break;
        foreach (var kind in new[] { DataKind.Float32Rgb, DataKind.UInt16Raw })
        {
            var data = BenchmarkData.Get(kind, size);
            int level = BlockCodecs.NativeLevel(BlockCodecs.Find(codec)!, null);
            var (stored, compression) = BlockCompression.Compress(data, codec, level, true, BenchmarkData.ItemSize(kind))!.Value;
            Console.WriteLine($"| block {codec} {kind} | write {Speed(data.Length, () => BlockCompression.Compress(data, codec, level, true, BenchmarkData.ItemSize(kind)))} | read {Speed(data.Length, () => compression.Decompress(stored, "quick", Eleris.XisfNet.XisfReadOptions.Default))} | | |");
        }
    }

    static string Speed(int length, Action action)
    {
        action();
        var times = new List<double>();
        var total = Stopwatch.StartNew();
        while (times.Count < 5 || (total.Elapsed.TotalSeconds < 1 && times.Count < 100))
        {
            var watch = Stopwatch.StartNew();
            action();
            times.Add(watch.Elapsed.TotalSeconds);
        }
        times.Sort();
        return (length / times[times.Count / 2] / 1e6).ToString("N0", CultureInfo.InvariantCulture);
    }
}

// Writes the inputs of the native reference tools: <kind>.raw (the data) and <kind>.sh.bin (what the codec sees, shuffled by item).
static void Dump(string directory, DataSize size)
{
    Directory.CreateDirectory(directory);
    var watch = Stopwatch.StartNew();
    foreach (var kind in Enum.GetValues<DataKind>())
    {
        File.WriteAllBytes(Path.Combine(directory, $"{kind}-{size}.raw"), BenchmarkData.Get(kind, size));
        File.WriteAllBytes(Path.Combine(directory, $"{kind}-{size}.sh.bin"), BenchmarkData.CodecInput(kind, size));
        Console.WriteLine($"{kind}: item size {BenchmarkData.ItemSize(kind)}");
    }
    Console.WriteLine($"Written to {directory} in {watch.Elapsed.TotalSeconds:F1} s (float data: {(BenchmarkData.UsesRealSample ? "real" : "synthetic")}).");
}

public partial class Program;
