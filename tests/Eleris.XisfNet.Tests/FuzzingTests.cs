using System.Diagnostics;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>
/// The tests of the fuzzer run alone: the oracle measures the bytes allocated by the process for each input, which other tests running
/// at the same time would distort.
/// </summary>
[CollectionDefinition(nameof(FuzzingCollection), DisableParallelization = true)]
public sealed class FuzzingCollection;

/// <summary>
/// Issue #29: a short campaign of the fuzzer of tests/Eleris.XisfNet.Fuzzing, deterministic (fixed seeds), with the seeds and the
/// minimised inputs of past findings. A failure prints the finding: `dotnet run -c Release --project tests/Eleris.XisfNet.Fuzzing repro`
/// on its input reproduces it. XISFNET_FUZZ_INPUTS sets the number of mutated inputs (default 1500) for a deeper run.
/// </summary>
[Collection(nameof(FuzzingCollection))]
public sealed class FuzzingTests : IDisposable
{
    private readonly string _work = Path.Combine(Path.GetTempPath(), "xisfnet-fuzz-tests-" + Guid.NewGuid().ToString("N"));
    private readonly Engine _engine;

    public FuzzingTests()
    {
        _engine = new Engine(_work, Corpus);
    }

    private static string Corpus => Path.Combine(AppContext.BaseDirectory, "Corpus");

    public void Dispose()
    {
        _engine.Dispose();
        try
        {
            Directory.Delete(_work, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A link of the sandbox may be busy for a moment: the folder is in the temporary directory.
        }
    }

    private static IEnumerable<Variant> Variants(FuzzInput input)
    {
        yield return new Variant(Async: false, FromPath: input.IsDistributed, ForwardOnly: false, Cancelled: false, WithResolver: false, AllowOtherDirectory: false, Distributed: false);
        yield return new Variant(Async: true, FromPath: true, ForwardOnly: false, Cancelled: false, WithResolver: true, AllowOtherDirectory: true, Distributed: true);
        if (!input.IsDistributed)
            yield return new Variant(Async: false, FromPath: false, ForwardOnly: true, Cancelled: false, WithResolver: false, AllowOtherDirectory: false, Distributed: false);
    }

    private static string Describe(string name, Variant variant, List<Finding> findings) =>
        $"{name} ({Engine.Format(variant)}):\n" + string.Join("\n\n", findings);

    [Fact]
    public void The_corpus_holds_every_kind_of_seed()
    {
        var names = _engine.SeedList.Select(s => s.Name).ToList();
        Assert.Contains(names, n => n.StartsWith("python/", StringComparison.Ordinal));
        Assert.Contains(names, n => n.StartsWith("regressions/", StringComparison.Ordinal));
        Assert.Contains(_engine.SeedList, s => s.Input.IsDistributed);
        Assert.Contains(names, n => n.StartsWith("signed/", StringComparison.Ordinal));
        Assert.True(names.Count >= 70, $"{names.Count} seeds");
        // Without the link that leads out of the sandbox, the paths through a link would not be tested.
        Assert.True(_engine.Harness.LinkCreated, "The link of the sandbox could not be created.");
    }

    [Fact]
    public void Every_seed_and_past_finding_reads_without_a_finding()
    {
        var failures = new List<string>();
        foreach (var (name, input) in _engine.SeedList)
            foreach (var variant in Variants(input))
            {
                var findings = _engine.Run(input, variant, out _);
                if (findings.Count > 0) failures.Add(Describe(name, variant, findings));
            }
        Assert.True(failures.Count == 0, string.Join("\n\n", failures));
    }

    [Fact]
    public void A_short_campaign_finds_nothing()
    {
        int inputs = int.TryParse(Environment.GetEnvironmentVariable("XISFNET_FUZZ_INPUTS"), out int n) ? n : 1500;
        var failures = new List<string>();
        var clock = Stopwatch.StartNew();
        for (long i = 0; i < inputs; i++)
        {
            // Two seeds, so that a change of the corpus or of the mutator moves both.
            int seed = (int)(i % 2) + 1;
            var (input, variant, name) = _engine.Generate(seed, i);
            // The default limits allow arrays of 2 GB: the long campaigns read with them, not the tests, whose machines are small.
            variant = variant with { DefaultLimits = false };
            var findings = _engine.Run(input, variant, out bool hung);
            if (findings.Count > 0) failures.Add($"seed {seed}, iteration {i}, from {Describe(name, variant, findings)}");
            if (hung || failures.Count >= 5) break;
        }
        Assert.True(failures.Count == 0, $"{inputs} inputs in {clock.Elapsed}:\n" + string.Join("\n\n", failures));
    }
}
