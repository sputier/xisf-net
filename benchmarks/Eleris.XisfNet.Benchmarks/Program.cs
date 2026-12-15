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
    default:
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
