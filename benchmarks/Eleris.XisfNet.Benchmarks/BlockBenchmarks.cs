using BenchmarkDotNet.Attributes;
using Eleris.XisfNet.Blocks;
using Eleris.XisfNet.Compression;

/// <summary>Byte shuffling and unshuffling (the <c>+sh</c> filter) by item size, into buffers allocated once.</summary>
[Config(typeof(XisfConfig))]
public class ShuffleBenchmarks
{
    private byte[] _input = [];
    private byte[] _output = [];

    /// <summary>2: UInt16, 4: UInt32/Float32, 8: Float64, 16: Complex64, 3: an unusual size (generic path).</summary>
    [Params(2, 4, 8, 16, 3)]
    public int ItemSize { get; set; }

    [Params(DataSize.MiB1, DataSize.MiB16, DataSize.Full)]
    public DataSize Size { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _input = BenchmarkData.Get(DataKind.Float32Rgb, Size);
        _output = new byte[_input.Length];
    }

    [Benchmark]
    public void Shuffle() => ByteShuffling.Shuffle(_input, _output, ItemSize);

    [Benchmark]
    public void Unshuffle() => ByteShuffling.Unshuffle(_input, _output, ItemSize);
}

/// <summary>
/// The whole path of a data block as the writer and the reader of the library run it, at the default level of each codec, with byte
/// shuffling: shuffle, compress and assemble the stored bytes; then decompress, check and unshuffle into a new array. Allocations
/// include the arrays the block path returns.
/// </summary>
[Config(typeof(XisfConfig))]
public class BlockBenchmarks
{
    private byte[] _input = [];
    private byte[] _stored = [];
    private BlockCompression _compression = null!;

    [Params("zlib", "lz4", "lz4hc", "zstd")]
    public string Codec { get; set; } = "";

    [Params(DataKind.Float32Rgb, DataKind.UInt16Raw)]
    public DataKind Kind { get; set; }

    [Params(DataSize.MiB1, DataSize.MiB16, DataSize.Full)]
    public DataSize Size { get; set; }

    private int Level => BlockCodecs.NativeLevel(BlockCodecs.Find(Codec)!, null);

    [GlobalSetup]
    public void Setup()
    {
        _input = BenchmarkData.Get(Kind, Size);
        var result = BlockCompression.Compress(_input, Codec, Level, shuffle: true, BenchmarkData.ItemSize(Kind))
            ?? throw new InvalidOperationException("The data does not compress.");
        (_stored, _compression) = result;
    }

    [Benchmark]
    public int Compress() => BlockCompression.Compress(_input, Codec, Level, shuffle: true, BenchmarkData.ItemSize(Kind))!.Value.Data.Length;

    [Benchmark]
    public int Decompress() => _compression.Decompress(_stored, "benchmark", Eleris.XisfNet.XisfReadOptions.Default).Length;
}
