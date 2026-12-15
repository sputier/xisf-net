using BenchmarkDotNet.Attributes;
using Eleris.XisfNet;

/// <summary>
/// Writing the synthetic images: a file built in memory saved to a path (monolithic, distributed, asynchronous), and a file opened from
/// disk saved again, which copies its pixels from the source file. The pixels are not compressed: a compressed save is the time of the
/// codec, seconds for these images, measured once by the peak memory mode (<c>--peak save</c>) and by the codec benchmarks.
/// </summary>
[Config(typeof(IoConfig))]
public class WriteBenchmarks
{
    private XisfFile _inMemory = null!;
    private XisfWriteOptions _options = null!;
    private string _source = "";
    private string _target = "";

    [Params(DataSet.Mono16, DataSet.Rgb32)]
    public DataSet Set { get; set; }

    [Params(false, true)]
    public bool Checksum { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _inMemory = new XisfFile();
        _inMemory.Images.Add(BenchmarkData.CreateImage(Set));
        _options = BenchmarkData.WriteOptions(Codec.None, Checksum);
        // The source of the copies is uncompressed: its pixels are streamed from it to the new file.
        _source = BenchmarkData.SyntheticFile(Set, Codec.None, Checksum);
        _target = BenchmarkData.TempFile();
    }

    [GlobalCleanup]
    public void Cleanup() => BenchmarkData.Delete(_target);

    [Benchmark(Description = "Save (from memory)")]
    public void Save() => _inMemory.Save(_target, _options);

    [Benchmark(Description = "SaveAsync (from memory)")]
    public Task SaveAsync() => _inMemory.SaveAsync(_target, _options);

    [Benchmark(Description = "SaveDistributed (from memory)")]
    public void SaveDistributed() => _inMemory.SaveDistributed(Path.ChangeExtension(_target, ".xish"), _options);

    [Benchmark(Description = "Open + Save (copy of a file)")]
    public void OpenAndSave()
    {
        using var file = XisfFile.Open(_source);
        file.Save(_target, _options);
    }
}
