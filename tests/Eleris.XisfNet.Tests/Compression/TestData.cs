namespace Eleris.XisfNet.Tests.Compression;

internal static class TestData
{
    public static byte[] Random(int length, int seed)
    {
        var data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    public static byte[] Repetitive(int length) => Enumerable.Range(0, length).Select(i => (byte)"abcdefgh"[i % 8]).ToArray();

    public static byte[] Zeros(int length) => new byte[length];

    /// <summary>A smooth 16-bit ramp with noise, little endian, like a raw sensor frame.</summary>
    public static byte[] Image16(int pixels, int seed)
    {
        var rng = new Random(seed);
        var data = new byte[pixels * 2];
        for (int i = 0; i < pixels; i++)
        {
            ushort value = (ushort)(1000 + 300 * Math.Sin(i / 500.0) + rng.Next(-20, 21));
            data[i * 2] = (byte)value;
            data[i * 2 + 1] = (byte)(value >> 8);
        }
        return data;
    }

    /// <summary>32-bit floats of a smooth signal with noise, little endian.</summary>
    public static byte[] Image32(int pixels, int seed)
    {
        var rng = new Random(seed);
        var data = new byte[pixels * 4];
        for (int i = 0; i < pixels; i++)
            BitConverter.TryWriteBytes(data.AsSpan(i * 4), (float)(0.5 + 0.3 * Math.Sin(i / 700.0) + rng.NextDouble() * 0.001));
        return data;
    }

    /// <summary>Sizes around the 64 KiB window of the format.</summary>
    public static readonly int[] BoundarySizes = [65535, 65536, 65537, 65536 + 12, 131071, 131072, 131073];

    private static readonly Dictionary<string, Func<byte[]>> Catalog = BuildCatalog();

    private static Dictionary<string, Func<byte[]>> BuildCatalog()
    {
        var c = new Dictionary<string, Func<byte[]>>
        {
            ["empty"] = () => [],
            ["one byte"] = () => [42],
            ["4 bytes"] = () => [1, 1, 1, 1],
            ["11 bytes of zeros"] = () => Zeros(11),
            ["12 bytes of zeros"] = () => Zeros(12),
            ["13 bytes of zeros"] = () => Zeros(13),
            ["17 bytes of zeros"] = () => Zeros(17),
            ["random 1000"] = () => Random(1000, 1),
            ["random 200000"] = () => Random(200_000, 2),
            ["repetitive 100000"] = () => Repetitive(100_000),
            ["zeros 300000"] = () => Zeros(300_000),
            ["image16"] = () => Image16(60_000, 3),
            ["image32"] = () => Image32(40_000, 4),
            // Matches that reach back exactly 65535 bytes.
            ["far match"] = FarMatch,
        };
        foreach (int size in BoundarySizes)
        {
            int n = size;
            c[$"repetitive {n}"] = () => Repetitive(n);
            c[$"image16 {n}"] = () => Image16(n, 5)[..n];
        }
        return c;
    }

    /// <summary>The names of the samples; the data is built by <see cref="Sample"/> so that test discovery stays light.</summary>
    public static IEnumerable<object[]> SampleNames() => Catalog.Keys.Select(k => new object[] { k });

    public static byte[] Sample(string name) => Catalog[name]();

    private static byte[] FarMatch()
    {
        var data = new byte[65535 + 200];
        new Random(9).NextBytes(data.AsSpan(0, 65535));
        data.AsSpan(0, 100).CopyTo(data.AsSpan(65535));
        new Random(10).NextBytes(data.AsSpan(65635));
        return data;
    }
}
