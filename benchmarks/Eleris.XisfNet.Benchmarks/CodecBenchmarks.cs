using BenchmarkDotNet.Attributes;
using Eleris.XisfNet.Blocks;
using Eleris.XisfNet.Compression;

/// <summary>
/// The fast LZ4 encoder and the LZ4 decoder, into buffers allocated once: the cost of the codec alone. The input is the data as the
/// library hands it to the codec by default (shuffled by item for the pixel data).
/// </summary>
[Config(typeof(XisfConfig))]
public class Lz4Benchmarks
{
    private byte[] _input = [];
    private byte[] _compressed = [];
    private byte[] _buffer = [];
    private byte[] _output = [];

    [Params(DataKind.Float32Rgb, DataKind.UInt16Raw, DataKind.Random, DataKind.Repetitive)]
    public DataKind Kind { get; set; }

    [Params(DataSize.MiB1, DataSize.MiB16, DataSize.Full)]
    public DataSize Size { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _input = BenchmarkData.CodecInput(Kind, Size);
        _buffer = new byte[Lz4Codec.MaxCompressedLength(_input.Length)];
        _compressed = _buffer.AsSpan(0, Lz4Codec.Compress(_input, _buffer)).ToArray();
        _output = new byte[_input.Length];
    }

    [Benchmark]
    public int Compress() => Lz4Codec.Compress(_input, _buffer);

    [Benchmark]
    public int Decompress() => Lz4Codec.Decompress(_compressed, _output);
}

/// <summary>The LZ4 high compression encoder by level, on 16 MiB.</summary>
[Config(typeof(XisfConfig))]
public class Lz4HcBenchmarks
{
    private byte[] _input = [];
    private byte[] _buffer = [];

    [Params(DataKind.Float32Rgb, DataKind.UInt16Raw, DataKind.Random, DataKind.Repetitive)]
    public DataKind Kind { get; set; }

    [Params(1, 3, 6, 9, 12)]
    public int Level { get; set; }

    [Params(DataSize.MiB16)]
    public DataSize Size { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _input = BenchmarkData.CodecInput(Kind, Size);
        _buffer = new byte[Lz4Codec.MaxCompressedLength(_input.Length)];
    }

    [Benchmark]
    public int Compress() => Lz4Codec.CompressHighCompression(_input, _buffer, Level);
}

/// <summary>The Zstandard encoder by level, on 16 MiB.</summary>
[Config(typeof(XisfConfig))]
public class ZstdCompressBenchmarks
{
    private byte[] _input = [];
    private byte[] _buffer = [];

    [Params(DataKind.Float32Rgb, DataKind.UInt16Raw, DataKind.Random, DataKind.Repetitive)]
    public DataKind Kind { get; set; }

    [Params(1, 2, 3, 4, 5, 6, 7, 8, 9)]
    public int Level { get; set; }

    [Params(DataSize.MiB16)]
    public DataSize Size { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _input = BenchmarkData.CodecInput(Kind, Size);
        _buffer = new byte[ZstdEncoder.GetMaxCompressedLength(_input.Length)];
    }

    [Benchmark]
    public int Compress() => ZstdEncoder.Compress(_input, _buffer, Level);
}

/// <summary>The Zstandard decoder, on frames written by the library at a few levels, with and without the content checksum.</summary>
[Config(typeof(XisfConfig))]
public class ZstdDecompressBenchmarks
{
    private byte[] _compressed = [];
    private byte[] _output = [];

    [Params(DataKind.Float32Rgb, DataKind.UInt16Raw, DataKind.Random, DataKind.Repetitive)]
    public DataKind Kind { get; set; }

    [Params(1, 3, 9)]
    public int Level { get; set; }

    [Params(false, true)]
    public bool Checksum { get; set; }

    [Params(DataSize.MiB16)]
    public DataSize Size { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        byte[] input = BenchmarkData.CodecInput(Kind, Size);
        _compressed = ZstdEncoder.Compress(input, Level, Checksum);
        _output = new byte[input.Length];
    }

    [Benchmark]
    public int Decompress() => ZstdDecoder.Decompress(_compressed, _output);
}

/// <summary>zlib through the codec of the library (the deflate of the runtime), by level, on 16 MiB.</summary>
[Config(typeof(XisfConfig))]
public class ZlibBenchmarks
{
    private byte[] _input = [];
    private byte[] _compressed = [];
    private byte[] _output = [];

    [Params(DataKind.Float32Rgb, DataKind.UInt16Raw, DataKind.Random, DataKind.Repetitive)]
    public DataKind Kind { get; set; }

    [Params(1, 6, 9)]
    public int Level { get; set; }

    [Params(DataSize.MiB16)]
    public DataSize Size { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _input = BenchmarkData.CodecInput(Kind, Size);
        _compressed = ZlibBlockCodec.Instance.Compress(_input, Level);
        _output = new byte[_input.Length];
    }

    [Benchmark]
    public int Compress() => ZlibBlockCodec.Instance.Compress(_input, Level).Length;

    [Benchmark]
    public int Decompress()
    {
        ZlibBlockCodec.Instance.Decompress(_compressed, _output);
        return _output.Length;
    }
}
