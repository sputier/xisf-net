using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Eleris.XisfNet.Fuzzing;

/// <summary>
/// Generates the inputs of a campaign and runs them. Input <c>i</c> of seed <c>s</c> depends on nothing else: a finding, a hang or a
/// crash is reproduced from its two numbers.
/// </summary>
public sealed class Engine : IDisposable
{
    private readonly List<(string Name, FuzzInput Input)> _seeds;
    private readonly List<(string Name, FuzzInput Input)> _distributed;

    public Engine(string workDirectory, string? corpusDirectory)
    {
        _seeds = Seeds.All(corpusDirectory);
        _distributed = _seeds.Where(s => s.Input.IsDistributed).ToList();
        _canary = _seeds.First(s => s.Name == "dist-plain").Input.Files.First(f => f.Key.EndsWith(".xisb", StringComparison.Ordinal)).Value;
        _workDirectory = workDirectory;
        Harness = new Harness(workDirectory, _canary);
    }

    private readonly byte[] _canary;
    private readonly string _workDirectory;
    private int _hangs;
    private readonly List<Harness> _retired = [];

    public Harness Harness { get; private set; }

    public IReadOnlyList<(string Name, FuzzInput Input)> SeedList => _seeds;

    /// <summary>The per-input time limit: the inputs are small, a few milliseconds is the norm.</summary>
    public static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The input <paramref name="iteration"/> of <paramref name="seed"/>, and how it is read.</summary>
    public (FuzzInput Input, Variant Variant, string SeedName) Generate(int seed, long iteration)
    {
        ulong mixed = unchecked((ulong)(uint)seed * 0x9E3779B97F4A7C15ul + (ulong)iteration * 0xBF58476D1CE4E5B9ul);
        mixed ^= mixed >> 31;
        var random = new Random((int)(mixed & 0x7FFFFFFF));
        // The distributed units are few among the seeds, and their paths are where a file could reach outside: one input in five.
        var (name, start) = random.Next(5) == 0 ? _distributed[random.Next(_distributed.Count)] : _seeds[random.Next(_seeds.Count)];
        var mutator = new Mutator(random, _seeds.Select(s => s.Input).ToList(), Harness.OutsidePaths);
        FuzzInput input;
        try
        {
            input = random.Next(50) == 0 ? start : mutator.Mutate(start);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // A bug of the mutator must not stop a campaign: the input falls back to bytes, and the failure is counted.
            Statistics.Count("mutator failed: " + e.GetType().Name);
            input = start.WithMain(mutator.MutateBytes(start.Main));
        }
        return (input, Variant.Pick(random, input), name);
    }

    /// <summary>Runs an input with the time limit. A hang is reported as a finding with <paramref name="hung"/> set: the thread still runs.</summary>
    public List<Finding> Run(FuzzInput input, Variant variant, out bool hung)
    {
        var harness = Harness;
        var task = Task.Run(() => harness.Run(input, variant));
        try
        {
            hung = !task.Wait(Timeout);
        }
        catch (AggregateException e)
        {
            // The harness itself failed (writing the unit, a snapshot): a finding, with the input, rather than a dead worker.
            hung = false;
            var inner = e.InnerExceptions.Count == 1 ? e.InnerException! : e;
            return [new Finding(FindingKind.Exception, $"harness|{inner.GetType().FullName}", $"{Format(variant)}\n{inner}")];
        }
        if (hung)
        {
            // The hung thread still uses its harness: the next inputs get a new one, in a directory of their own. The old one is closed
            // with the engine. Its thread may still allocate: the process-wide measures of the next inputs are not to be trusted, which is
            // why a worker of a campaign stops after a hang.
            _retired.Add(Harness);
            Harness = new Harness(_workDirectory + "-" + (++_hangs).ToString(CultureInfo.InvariantCulture), _canary);
            return [new Finding(FindingKind.Hang, "hang", $"The input did not finish within {Timeout.TotalSeconds} s ({variant}).")];
        }
        return task.Result;
    }

    public void Dispose()
    {
        Harness.Dispose();
        foreach (var harness in _retired) harness.Dispose();
    }

    // ---- Variants as text, for the findings ----

    public static string Format(Variant v) => string.Join(",", new[]
    {
        v.Async ? "Async" : null, v.FromPath ? "FromPath" : null, v.ForwardOnly ? "ForwardOnly" : null, v.Cancelled ? "Cancelled" : null,
        v.WithResolver ? "WithResolver" : null, v.AllowOtherDirectory ? "AllowOtherDirectory" : null, v.Distributed ? "Distributed" : null,
        v.DefaultLimits ? "DefaultLimits" : null, v.NoChecksums ? "NoChecksums" : null,
    }.Where(s => s is not null));

    public static Variant ParseVariant(string text)
    {
        var flags = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
        return new Variant(flags.Contains("Async"), flags.Contains("FromPath"), flags.Contains("ForwardOnly"), flags.Contains("Cancelled"),
            flags.Contains("WithResolver"), flags.Contains("AllowOtherDirectory"), flags.Contains("Distributed"), flags.Contains("DefaultLimits"),
            flags.Contains("NoChecksums"));
    }
}

/// <summary>Keeps one copy of each distinct finding in a directory, with the input that shows it, and counts the others.</summary>
public sealed class FindingStore(string directory)
{
    public string Directory { get; } = directory;

    /// <summary>Records a finding; returns true the first time its signature is seen.</summary>
    public bool Record(Finding finding, FuzzInput input, Variant variant, int seed, long iteration)
    {
        string key = $"{finding.Kind}-{Hash(finding.Kind + "|" + finding.Signature)}";
        string folder = Path.Combine(Directory, key);
        System.IO.Directory.CreateDirectory(folder);
        string line = FormattableString.Invariant($"{seed} {iteration} {Engine.Format(variant)}{Environment.NewLine}");
        try
        {
            using (var claim = new FileStream(Path.Combine(folder, "finding.txt"), FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(claim, Encoding.UTF8))
            {
                writer.WriteLine($"kind: {finding.Kind}");
                writer.WriteLine($"signature: {finding.Signature}");
                writer.WriteLine($"variant: {Engine.Format(variant)}");
                writer.WriteLine(FormattableString.Invariant($"seed: {seed}"));
                writer.WriteLine(FormattableString.Invariant($"iteration: {iteration}"));
                writer.WriteLine();
                writer.WriteLine(finding.Details);
            }
            input.Save(Path.Combine(folder, "input"));
            File.AppendAllText(Path.Combine(folder, "hits.txt"), line);
            return true;
        }
        catch (IOException) when (File.Exists(Path.Combine(folder, "finding.txt")))
        {
            AppendHit(folder, line);
            return false;
        }
    }

    private static void AppendHit(string folder, string line)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                File.AppendAllText(Path.Combine(folder, "hits.txt"), line);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(10);
            }
        }
    }

    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..10];

    /// <summary>Reads the kind, the signature and the variant of a recorded finding.</summary>
    public static (FindingKind Kind, string Signature, Variant Variant) Describe(string findingFile)
    {
        var lines = File.ReadAllLines(findingFile);
        string Field(string name) => lines.First(l => l.StartsWith(name + ": ", StringComparison.Ordinal))[(name.Length + 2)..];
        return (Enum.Parse<FindingKind>(Field("kind")), Field("signature"), Engine.ParseVariant(Field("variant")));
    }

    public static string Invariant(long value) => value.ToString(CultureInfo.InvariantCulture);
}
