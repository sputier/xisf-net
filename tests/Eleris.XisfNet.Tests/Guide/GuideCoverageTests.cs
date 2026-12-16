namespace Eleris.XisfNet.Tests;

/// <summary>Every example of the guide is compiled and run by a test, and every example run by a test is in the guide (see <see cref="Guide"/>).</summary>
public class GuideCoverageTests
{
    [Fact]
    public void Every_example_of_the_guide_has_a_test_and_every_test_an_example()
    {
        var examples = Guide.Pages().SelectMany(p => Guide.ExampleNames(p).Select(n => (Name: n, Where: Path.GetFileName(p)))).ToList();
        var regions = Guide.TestSources().SelectMany(s => Guide.RegionNames(s).Select(n => (Name: n, Where: Path.GetFileName(s)))).ToList();

        Assert.NotEmpty(examples);
        Assert.Empty(examples.GroupBy(e => e.Name).Where(g => g.Count() > 1).Select(g => $"{g.Key} ({string.Join(", ", g.Select(e => e.Where))})"));
        Assert.Empty(regions.GroupBy(e => e.Name).Where(g => g.Count() > 1).Select(g => $"{g.Key} ({string.Join(", ", g.Select(e => e.Where))})"));
        Assert.Empty(examples.Select(e => e.Name).Except(regions.Select(r => r.Name)).Select(n => $"the example '{n}' of the guide has no test"));
        Assert.Empty(regions.Select(r => r.Name).Except(examples.Select(e => e.Name)).Select(n => $"the test of '{n}' has no example in the guide"));

        // The code of each example is compared with the guide by the test that runs it.
        foreach (var (name, where) in regions)
        {
            string[] lines = File.ReadAllLines(Path.Combine(Guide.TestFolder, where));
            Assert.True(lines.Any(l => l.TrimStart().StartsWith($"Guide.Check(\"{name}\"", StringComparison.Ordinal)),
                $"{where} runs the example '{name}' without comparing it with the guide (Guide.Check).");
        }
    }
}
