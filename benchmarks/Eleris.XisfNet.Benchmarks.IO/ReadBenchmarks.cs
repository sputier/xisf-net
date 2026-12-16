using BenchmarkDotNet.Attributes;
using Eleris.XisfNet;

/// <summary>
/// Reading the synthetic images (52 MB UInt16 mono, 140 MB Float32 RGB), stored uncompressed or compressed, with or without a SHA-1
/// checksum: a lazy open then the pixels, a whole read into memory, a channel and a band of rows.
/// </summary>
[Config(typeof(IoConfig))]
public class ReadBenchmarks
{
    private string _path = "";
    private int _channel;

    [Params(DataSet.Mono16, DataSet.Rgb32)]
    public DataSet Set { get; set; }

    [Params(Codec.None, Codec.Zlib, Codec.ZstdSh)]
    public Codec Codec { get; set; }

    [Params(false, true)]
    public bool Checksum { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _path = BenchmarkData.SyntheticFile(Set, Codec, Checksum);
        _channel = BenchmarkData.Geometry(Set).Channels - 1;
    }

    [Benchmark(Description = "Open + ReadPixels")]
    public int OpenReadPixels()
    {
        using var file = XisfFile.Open(_path);
        return Pixels(file.Images[0]);
    }

    [Benchmark(Description = "OpenAsync + ReadPixelsAsync")]
    public async Task<int> OpenReadPixelsAsync()
    {
        using var file = await XisfFile.OpenAsync(_path);
        var image = file.Images[0];
        return image.SampleFormat == XisfSampleFormat.UInt16
            ? (await image.ReadPixelsAsync<ushort>()).Length
            : (await image.ReadPixelsAsync<float>()).Length;
    }

    [Benchmark(Description = "Read (whole file)")]
    public int Read() => XisfFile.Read(_path).Images[0].Dimensions[0];

    [Benchmark(Description = "ReadAsync (whole file)")]
    public async Task<int> ReadAsync() => (await XisfFile.ReadAsync(_path)).Images[0].Dimensions[0];

    [Benchmark(Description = "Open + ReadPixels(Normal)")]
    public int OpenReadPixelsNormal()
    {
        using var file = XisfFile.Open(_path);
        var image = file.Images[0];
        return image.SampleFormat == XisfSampleFormat.UInt16
            ? image.ReadPixels<ushort>(XisfPixelStorage.Normal).Length
            : image.ReadPixels<float>(XisfPixelStorage.Normal).Length;
    }

    [Benchmark(Description = "Open + ReadChannel(last)")]
    public int OpenReadChannel()
    {
        using var file = XisfFile.Open(_path);
        var image = file.Images[0];
        return image.SampleFormat == XisfSampleFormat.UInt16 ? image.ReadChannel<ushort>(_channel).Length : image.ReadChannel<float>(_channel).Length;
    }

    [Benchmark(Description = "Open + ReadRows(256 rows)")]
    public int OpenReadRows()
    {
        using var file = XisfFile.Open(_path);
        var image = file.Images[0];
        return image.SampleFormat == XisfSampleFormat.UInt16
            ? image.ReadRows<ushort>(_channel, 1000, 256).Length
            : image.ReadRows<float>(_channel, 1000, 256).Length;
    }

    private static int Pixels(XisfImage image) =>
        image.SampleFormat == XisfSampleFormat.UInt16 ? image.ReadPixels<ushort>().Length : image.ReadPixels<float>().Length;
}
