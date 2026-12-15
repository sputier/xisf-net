using BenchmarkDotNet.Attributes;
using Eleris.XisfNet;

/// <summary>
/// The header alone, and a real PixInsight master light (three Float32 RGB images of 4144 x 2822, 422 MB, a 1.2 MB XML header) named by
/// <c>XISFNET_BENCH_SAMPLE</c>. Without it, the real-file benchmarks read a synthetic file with a header of the same size.
/// </summary>
[Config(typeof(IoConfig))]
public class RealFileBenchmarks
{
    private string _sample = "";
    private string _largeHeader = "";
    private string _target = "";

    [GlobalSetup]
    public void Setup()
    {
        _largeHeader = BenchmarkData.LargeHeaderFile();
        _sample = BenchmarkData.Sample ?? _largeHeader;
        _target = BenchmarkData.TempFile();
    }

    [GlobalCleanup]
    public void Cleanup() => BenchmarkData.Delete(_target);

    [Benchmark(Description = "Open (header only), synthetic 1.2 MB header")]
    public int OpenLargeHeader()
    {
        using var file = XisfFile.Open(_largeHeader);
        return file.HeaderSize;
    }

    [Benchmark(Description = "Open (header only), real file")]
    public int OpenSample()
    {
        using var file = XisfFile.Open(_sample);
        return file.HeaderSize;
    }

    [Benchmark(Description = "Open + ReadPixels of every image, real file")]
    public long OpenReadAll()
    {
        using var file = XisfFile.Open(_sample);
        long n = 0;
        foreach (var image in file.Images) n += image.ReadPixels<float>().Length;
        return n;
    }

    [Benchmark(Description = "Read (whole file), real file")]
    public int ReadSample() => XisfFile.Read(_sample).Images.Count;

    [Benchmark(Description = "Open + Save (copy), real file")]
    public void CopySample()
    {
        using var file = XisfFile.Open(_sample);
        file.Save(_target);
    }
}
