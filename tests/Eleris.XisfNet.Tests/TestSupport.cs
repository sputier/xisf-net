using System.Buffers.Binary;
using System.Text;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Builds XISF files byte by byte, valid or not, for the tests of the reader.</summary>
internal static class Raw
{
    public const string Ns = Seeds.Ns;

    /// <summary>A file of a header (the inside of the xisf element) and blocks at given positions.</summary>
    public static byte[] File(string body, params (long Position, byte[] Data)[] blocks) => Seeds.Monolithic(Seeds.Xml(body), blocks);

    /// <summary>An XISF header file (.xish): the XML header, alone (section 9.3).</summary>
    public static byte[] HeaderFile(string body) => Encoding.UTF8.GetBytes(Seeds.Xml(body));

    public static XisfFile Read(byte[] bytes, XisfReadOptions? options = null) => XisfFile.Read(new MemoryStream(bytes), options);

    public static XisfFile RoundTrip(XisfFile file, XisfWriteOptions? options = null) => Read(Seeds.Save(file, options));

    /// <summary>The XML header of a monolithic file, or the whole of an XISF header file (.xish), which holds only its XML header.</summary>
    public static string HeaderOf(byte[] file)
    {
        if (!file.AsSpan().StartsWith("XISF0100"u8)) return Encoding.UTF8.GetString(file);
        int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(8));
        return Encoding.UTF8.GetString(file, 16, length);
    }
}

/// <summary>A stream that can only be read or written forward, as a network stream.</summary>
internal sealed class ForwardOnlyStream(Stream inner) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => inner.Flush();
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, Math.Min(count, 1000));
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
}

/// <summary>A folder of its own for a test, deleted after it.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xisfnet-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A file of the folder may be busy for a moment: the folder is in the temporary directory.
        }
    }
}

/// <summary>
/// Timings that a busy machine does not turn into failures: a test never compares a time with a fixed duration, only the times of two
/// pieces of work of the same run, each taken as the best of several runs (a pause of the machine slows a run, never the best of five).
/// </summary>
internal static class Timing
{
    /// <summary>The shortest duration of <paramref name="runs"/> runs of <paramref name="work"/>, after one run that is not counted.</summary>
    public static TimeSpan Best(Action work, int runs = 5)
    {
        work();
        var best = TimeSpan.MaxValue;
        for (int i = 0; i < runs; i++)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            work();
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
            if (elapsed < best) best = elapsed;
        }
        return best;
    }

    /// <summary>
    /// Fails when the work for <paramref name="large"/> items costs more than <paramref name="maxRatio"/> times the work for
    /// <paramref name="small"/> items although it is longer than <paramref name="floor"/>: for a size ratio of 4, a cost in proportion to the
    /// size gives 4, a cost in the square of the size gives 16.
    /// </summary>
    public static void AssertScales(Action<int> work, int small, int large, double maxRatio, TimeSpan floor)
    {
        var fast = Best(() => work(small), runs: 3);
        var slow = Best(() => work(large), runs: 3);
        double ratio = slow / fast;
        Assert.True(slow < floor || ratio <= maxRatio,
            $"{large} items took {slow.TotalMilliseconds:F0} ms and {small} items {fast.TotalMilliseconds:F1} ms: a ratio of {ratio:F1} for a size ratio of {(double)large / small:F0}.");
    }

    /// <summary>Fails when <paramref name="work"/> costs more than <paramref name="maxRatio"/> times <paramref name="baseline"/>.</summary>
    public static void AssertNoMoreThan(Action work, Action baseline, double maxRatio)
    {
        var reference = Best(baseline);
        var measured = Best(work);
        Assert.True(measured <= reference * maxRatio,
            $"The work took {measured.TotalMilliseconds:F1} ms, the reference {reference.TotalMilliseconds:F1} ms: more than {maxRatio:F0} times.");
    }
}
