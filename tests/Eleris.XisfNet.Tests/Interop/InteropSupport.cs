using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace Eleris.XisfNet.Tests.Interop;

/// <summary>
/// A fact of the interoperability tests: it runs the Python reference implementation (see <see cref="Python"/>) and is skipped when
/// XISFNET_SKIP_INTEROP=1.
/// </summary>
public sealed class InteropFactAttribute : FactAttribute
{
    public InteropFactAttribute()
    {
        if (Python.Skipped) Skip = Python.SkipReason;
    }
}

/// <summary>A theory of the interoperability tests, skipped like <see cref="InteropFactAttribute"/>.</summary>
public sealed class InteropTheoryAttribute : TheoryAttribute
{
    public InteropTheoryAttribute()
    {
        if (Python.Skipped) Skip = Python.SkipReason;
    }
}

/// <summary>
/// The Python of the interoperability tests: the interpreter named by XISFNET_PYTHON (default <c>python</c>) with the packages of
/// <c>requirements.txt</c> (xisf, numpy, lz4, zstandard). XISFNET_SKIP_INTEROP=1 skips the tests; without it, a missing interpreter or
/// package fails the tests with the way to fix it, it never makes them pass silently.
/// </summary>
internal static class Python
{
    public const string SkipVariable = "XISFNET_SKIP_INTEROP";
    public const string InterpreterVariable = "XISFNET_PYTHON";

    public static bool Skipped => Environment.GetEnvironmentVariable(SkipVariable) == "1";

    public const string SkipReason = SkipVariable + "=1: the tests against the Python implementation of XISF are skipped.";

    private static string Interpreter => Environment.GetEnvironmentVariable(InterpreterVariable) is { Length: > 0 } path ? path : "python";

    private static readonly string Script = Path.Combine(AppContext.BaseDirectory, "Interop", "xisf_interop.py");

    private static readonly Lazy<string?> Problem = new(CheckEnvironment);

    /// <summary>Fails the test, with how to fix it, when the interpreter or its packages are missing.</summary>
    public static void Require()
    {
        if (Problem.Value is { } problem) Assert.Fail(problem);
    }

    private static string? CheckEnvironment()
    {
        string help = $"Install Python 3.12 or later and run 'pip install -r tests/Eleris.XisfNet.Tests/Interop/requirements.txt' (the interpreter is the one "
            + $"named by {InterpreterVariable}, default 'python'), or set {SkipVariable}=1 to skip the interoperability tests.";
        if (!File.Exists(Script)) return $"The helper script {Script} is missing from the test output.";
        var (code, output) = Run("versions", "");
        if (code == -1) return $"The Python interpreter '{Interpreter}' cannot be started ({output.Trim()}). {help}";
        if (code != 0) return $"The Python packages of the interoperability tests are not usable: {output.Trim()} {help}";
        return null;
    }

    /// <summary>Runs one command of the helper script and returns its exit code (-1 when Python cannot be started) and its output.</summary>
    public static (int ExitCode, string Output) Run(string command, string folder)
    {
        var info = new ProcessStartInfo(Interpreter)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        // Isolated mode: the scripts of the current folder and the PYTHON* variables are not used.
        info.ArgumentList.Add("-I");
        info.ArgumentList.Add("-X");
        info.ArgumentList.Add("utf8");
        info.ArgumentList.Add(Script);
        info.ArgumentList.Add(command);
        if (folder.Length > 0) info.ArgumentList.Add(folder);
        info.StandardOutputEncoding = System.Text.Encoding.UTF8;
        info.StandardErrorEncoding = System.Text.Encoding.UTF8;
        try
        {
            using var process = Process.Start(info)!;
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEndAsync();
            if (!Task.WhenAll(output, error).Wait(TimeSpan.FromMinutes(5)) || !process.WaitForExit(TimeSpan.FromSeconds(30)))
            {
                process.Kill(entireProcessTree: true);
                return (-2, "The Python helper did not finish in 5 minutes.");
            }
            return (process.ExitCode, output.Result + error.Result);
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            return (-1, e.Message);
        }
    }

    /// <summary>Runs a command that has to succeed: its output, the differences it found, is the message of the failure.</summary>
    public static string RunChecked(string command, string folder)
    {
        Require();
        var (code, output) = Run(command, folder);
        if (code != 0) Assert.Fail($"python {command} found differences (exit code {code}):\n{Truncate(output)}");
        return output;
    }

    private static string Truncate(string output) => output.Length <= 6000 ? output : output[..6000] + "\n... (cut)";
}

/// <summary>A work folder of an interoperability test, with the manifest that the Python helper reads or writes.</summary>
internal sealed class Workspace : IDisposable
{
    private readonly TempFolder _folder = new();

    public string Path => _folder.Path;

    public string File(string name) => _folder.File(name);

    public JsonArray Files { get; } = [];

    public void WriteManifest(string key, JsonArray entries) =>
        System.IO.File.WriteAllText(File("manifest.json"), new JsonObject { [key] = entries }.ToJsonString());

    public void Dispose() => _folder.Dispose();
}

/// <summary>Samples for the images and the bytes of the properties, the same in both directions of the tests.</summary>
internal static class InteropData
{
    public static string DtypeName(XisfSampleFormat format) => format switch
    {
        XisfSampleFormat.UInt8 => "uint8",
        XisfSampleFormat.UInt16 => "uint16",
        XisfSampleFormat.UInt32 => "uint32",
        XisfSampleFormat.Float32 => "float32",
        XisfSampleFormat.Float64 => "float64",
        _ => throw new NotSupportedException(format.ToString()),
    };

    public static int ItemSize(XisfSampleFormat format) => format switch
    {
        XisfSampleFormat.UInt8 => 1,
        XisfSampleFormat.UInt16 => 2,
        XisfSampleFormat.UInt32 or XisfSampleFormat.Float32 => 4,
        XisfSampleFormat.Float64 => 8,
        _ => throw new NotSupportedException(format.ToString()),
    };

    /// <summary>A smooth signal with some noise, so that it compresses, and the values that are hard for a format (zero, the maximum, NaN, infinities...).</summary>
    public static T[] Samples<T>(int count, int seed) where T : unmanaged
    {
        var random = new Random(seed);
        var result = new T[count];
        for (int i = 0; i < count; i++)
        {
            // Runs of 16 equal values, with a little noise between runs: any codec makes it smaller.
            double smooth = Math.Sin(i / 16 / 6.0);
            double noise = i % 16 == 0 ? 1 : 0;
            double value = typeof(T) switch
            {
                var t when t == typeof(byte) => 100 + 90 * smooth + noise * random.Next(0, 3),
                var t when t == typeof(ushort) => 20000 + 15000 * smooth + noise * random.Next(0, 40),
                var t when t == typeof(uint) => 2_000_000_000 + 1_500_000_000 * smooth + noise * random.Next(0, 4000),
                var t when t == typeof(float) || t == typeof(double) => 0.5 + 0.3 * smooth + noise * random.NextDouble() * 0.001,
                _ => throw new NotSupportedException(typeof(T).Name),
            };
            result[i] = (T)Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture);
        }
        if (count > 8)
        {
            if (typeof(T) == typeof(byte)) { result[0] = (T)(object)(byte)0; result[1] = (T)(object)byte.MaxValue; }
            if (typeof(T) == typeof(ushort)) { result[0] = (T)(object)(ushort)0; result[1] = (T)(object)ushort.MaxValue; }
            if (typeof(T) == typeof(uint)) { result[0] = (T)(object)0u; result[1] = (T)(object)uint.MaxValue; }
            if (typeof(T) == typeof(float))
            {
                float[] special = [0f, -0f, float.PositiveInfinity, float.NegativeInfinity, float.NaN, float.Epsilon, float.MaxValue, float.MinValue];
                for (int i = 0; i < special.Length; i++) result[i] = (T)(object)special[i];
            }
            if (typeof(T) == typeof(double))
            {
                double[] special = [0d, -0d, double.PositiveInfinity, double.NegativeInfinity, double.NaN, double.Epsilon, double.MaxValue, double.MinValue];
                for (int i = 0; i < special.Length; i++) result[i] = (T)(object)special[i];
            }
        }
        return result;
    }

    /// <summary>Samples that no codec makes smaller.</summary>
    public static byte[] Noise(int count, int seed)
    {
        var data = new byte[count];
        new Random(seed).NextBytes(data);
        return data;
    }

    /// <summary>Planar samples (channel after channel) as the samples of the normal storage (the channels of a pixel together).</summary>
    public static T[] Interleave<T>(T[] planar, int channels)
    {
        int pixels = planar.Length / channels;
        var normal = new T[planar.Length];
        for (int c = 0; c < channels; c++)
            for (int i = 0; i < pixels; i++)
                normal[i * channels + c] = planar[c * pixels + i];
        return normal;
    }

    public static string Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes).ToLowerInvariant();

    private static readonly long EpochTicks = new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero).Ticks;

    /// <summary>Microseconds since 1970-01-01T00:00:00Z (the sub-microsecond ticks are dropped, as Python's datetime does).</summary>
    public static long Microseconds(DateTimeOffset time) => (time.UtcTicks - EpochTicks) / 10;

    /// <summary>The bytes of a numeric property value as the file holds them (little endian): a scalar, a vector or a matrix.</summary>
    public static byte[] PropertyBytes(object value)
    {
        switch (value)
        {
            case sbyte v: return [(byte)v];
            case byte v: return [v];
            case short v: return BitConverter.GetBytes(v);
            case ushort v: return BitConverter.GetBytes(v);
            case int v: return BitConverter.GetBytes(v);
            case uint v: return BitConverter.GetBytes(v);
            case long v: return BitConverter.GetBytes(v);
            case ulong v: return BitConverter.GetBytes(v);
            case float v: return BitConverter.GetBytes(v);
            case double v: return BitConverter.GetBytes(v);
            case XisfComplex32 v: return [.. BitConverter.GetBytes(v.Real), .. BitConverter.GetBytes(v.Imaginary)];
            case Complex v: return [.. BitConverter.GetBytes(v.Real), .. BitConverter.GetBytes(v.Imaginary)];
            case Array array:
                int size = Marshal.SizeOf(array.GetType().GetElementType()!);
                return PropertyTypes.Bytes(array, size).ToArray();
            default: throw new NotSupportedException(value.GetType().Name);
        }
    }

    /// <summary>The manifest entry of a property: what a reader has to find in the file.</summary>
    public static JsonObject PropertyExpectation(XisfPropertyType type, object value)
    {
        var json = new JsonObject { ["type"] = type.ToString() };
        switch (value)
        {
            case string text: json["text"] = text; break;
            case bool flag: json["value"] = flag; break;
            case DateTimeOffset time: json["microseconds"] = Microseconds(time); break;
            case Array array:
                json["bytes"] = Hex(PropertyBytes(array));
                if (array.Rank == 2)
                {
                    json["rows"] = array.GetLength(0);
                    json["columns"] = array.GetLength(1);
                }
                else
                {
                    json["length"] = array.Length;
                }
                break;
            default: json["bytes"] = Hex(PropertyBytes(value)); break;
        }
        return json;
    }

    /// <summary>The properties that both sides read and write: every type, at the limits of its range.</summary>
    public static List<(string Id, XisfPropertyType Type, object Value)> Properties(bool includeBig)
    {
        var list = new List<(string, XisfPropertyType, object)>
        {
            ("T:Bool1", XisfPropertyType.Boolean, true),
            ("T:Bool2", XisfPropertyType.Boolean, false),
            ("T:Int8Low", XisfPropertyType.Int8, sbyte.MinValue), ("T:Int8High", XisfPropertyType.Int8, sbyte.MaxValue),
            ("T:UInt8Low", XisfPropertyType.UInt8, byte.MinValue), ("T:UInt8High", XisfPropertyType.UInt8, byte.MaxValue),
            ("T:Int16Low", XisfPropertyType.Int16, short.MinValue), ("T:Int16High", XisfPropertyType.Int16, short.MaxValue),
            ("T:UInt16Low", XisfPropertyType.UInt16, ushort.MinValue), ("T:UInt16High", XisfPropertyType.UInt16, ushort.MaxValue),
            ("T:Int32Low", XisfPropertyType.Int32, int.MinValue), ("T:Int32High", XisfPropertyType.Int32, int.MaxValue),
            ("T:UInt32Low", XisfPropertyType.UInt32, uint.MinValue), ("T:UInt32High", XisfPropertyType.UInt32, uint.MaxValue),
            ("T:Int64Low", XisfPropertyType.Int64, long.MinValue), ("T:Int64High", XisfPropertyType.Int64, long.MaxValue),
            ("T:UInt64Low", XisfPropertyType.UInt64, ulong.MinValue), ("T:UInt64High", XisfPropertyType.UInt64, ulong.MaxValue),
            ("T:Float32", XisfPropertyType.Float32, 0.1f), ("T:Float32b", XisfPropertyType.Float32, float.MinValue),
            ("T:Float32c", XisfPropertyType.Float32, float.Epsilon), ("T:Float32d", XisfPropertyType.Float32, 16777217f),
            ("T:Float64", XisfPropertyType.Float64, Math.PI), ("T:Float64b", XisfPropertyType.Float64, 1e-300),
            ("T:Float64c", XisfPropertyType.Float64, double.MaxValue), ("T:Float64d", XisfPropertyType.Float64, -0.1),
            ("T:Text", XisfPropertyType.String, "M42 \"Orion\" <nebula> & co, café 星"),
            ("T:Lines", XisfPropertyType.String, "first line\n  second line with spaces  \nthird"),
            ("T:Empty", XisfPropertyType.String, ""),
            ("T:Padded", XisfPropertyType.String, "  padded  "),
            ("T:Moment", XisfPropertyType.TimePoint, new DateTimeOffset(2025, 8, 22, 11, 8, 7, 123, TimeSpan.Zero)),
            ("T:MomentNoFraction", XisfPropertyType.TimePoint, new DateTimeOffset(2024, 2, 29, 23, 59, 59, TimeSpan.Zero)),
        };
        // Every vector and matrix type, with the limits of its range.
        void Collection<T>(string prefix, XisfPropertyType vector, XisfPropertyType matrix, T[] items) where T : unmanaged
        {
            list.Add(($"T:{prefix}Vector", vector, items));
            var grid = new T[3, items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                grid[0, i] = items[i];
                grid[1, i] = items[items.Length - 1 - i];
                grid[2, i] = items[i];
            }
            list.Add(($"T:{prefix}Matrix", matrix, grid));
        }
        Collection("I8", XisfPropertyType.I8Vector, XisfPropertyType.I8Matrix, new sbyte[] { sbyte.MinValue, sbyte.MaxValue, 0, 1, 7 });
        Collection("UI8", XisfPropertyType.UI8Vector, XisfPropertyType.UI8Matrix, new byte[] { 0, byte.MaxValue, 5, 1, 7 });
        Collection("I16", XisfPropertyType.I16Vector, XisfPropertyType.I16Matrix, new short[] { short.MinValue, short.MaxValue, 0, 1, 7 });
        Collection("UI16", XisfPropertyType.UI16Vector, XisfPropertyType.UI16Matrix, new ushort[] { 0, ushort.MaxValue, 5, 1, 7 });
        Collection("I32", XisfPropertyType.I32Vector, XisfPropertyType.I32Matrix, new[] { int.MinValue, int.MaxValue, 0, 1, 7 });
        Collection("UI32", XisfPropertyType.UI32Vector, XisfPropertyType.UI32Matrix, new uint[] { 0, uint.MaxValue, 5, 1, 7 });
        Collection("I64", XisfPropertyType.I64Vector, XisfPropertyType.I64Matrix, new[] { long.MinValue, long.MaxValue, 0, 1, 7 });
        Collection("UI64", XisfPropertyType.UI64Vector, XisfPropertyType.UI64Matrix, new ulong[] { 0, ulong.MaxValue, 5, 1, 7 });
        Collection("F32", XisfPropertyType.F32Vector, XisfPropertyType.F32Matrix, new[] { float.MinValue, float.MaxValue, 0.1f, -0f, float.NaN });
        Collection("F64", XisfPropertyType.F64Vector, XisfPropertyType.F64Matrix, new[] { double.MinValue, double.MaxValue, 0.1, -0d, double.NaN });
        Collection("C32", XisfPropertyType.C32Vector, XisfPropertyType.C32Matrix, new XisfComplex32[] { new(1.5f, -2.5f), new(0.1f, 1e30f), new(-0f, 3), new(4, 5), new(6, 7) });
        Collection("C64", XisfPropertyType.C64Vector, XisfPropertyType.C64Matrix, new Complex[] { new(1.5, -2.5), new(0.1, 1e300), new(-0d, 3), new(4, 5), new(6, 7) });
        if (includeBig)
        {
            var random = new Random(3);
            list.Add(("T:BigVector", XisfPropertyType.F64Vector, Enumerable.Range(0, 2000).Select(_ => random.NextDouble()).ToArray()));
            var grid = new ushort[40, 50];
            for (int r = 0; r < 40; r++)
                for (int c = 0; c < 50; c++)
                    grid[r, c] = (ushort)(r * 50 + c);
            list.Add(("T:BigMatrix", XisfPropertyType.UI16Matrix, grid));
            list.Add(("T:BigString", XisfPropertyType.String, string.Concat(Enumerable.Repeat("star ", 1500)) + "é星"));
        }
        return list;
    }
}
