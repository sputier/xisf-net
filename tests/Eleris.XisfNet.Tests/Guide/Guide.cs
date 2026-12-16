using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Eleris.XisfNet.Tests;

/// <summary>
/// The examples of the guide (docs/*.md) are compiled and run by the tests of this folder. Each example of a page is marked by
/// <c>&lt;!-- example: name --&gt;</c> and <c>&lt;!-- /example --&gt;</c>; the lines between <c>// example: name</c> and <c>// /example</c> in a
/// test of this folder are the same code, which the test runs, then compares with the page by calling <see cref="Check"/>. The comparison
/// fails when the two differ, so a change to the guide that is not made here (or the reverse) is caught; <see cref="GuideCoverageTests"/>
/// checks that every example of the guide has its test.
/// </summary>
/// <remarks>
/// Before the comparison, the code of the page is changed in three ways, because a test cannot print to the console or use the files of
/// the reader: the lines <c>using Namespace;</c> are dropped (the test file has them), <c>Console.WriteLine(</c> becomes
/// <c>output.Add(</c>, and the replacements given to <see cref="Check"/> are applied (a file name becomes a variable of the test). Blank
/// lines, the indentation common to all lines and trailing spaces are ignored.
/// </remarks>
internal static partial class Guide
{
    private static readonly string ThisFile = SourcePath();

    private static string SourcePath([CallerFilePath] string path = "") => path;

    /// <summary>The root of the repository, found from the path of this source file.</summary>
    public static string Root => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile)!, "..", "..", ".."));

    /// <summary>The folder of the tests of the examples.</summary>
    public static string TestFolder => Path.GetDirectoryName(ThisFile)!;

    /// <summary>The pages of the guide: the Markdown files of docs/, without the generated API reference.</summary>
    public static IEnumerable<string> Pages()
    {
        string docs = Path.Combine(Root, "docs");
        Assert.True(Directory.Exists(docs), $"{docs} is not there: the tests read the guide from the source tree.");
        return Directory.GetFiles(docs, "*.md", SearchOption.AllDirectories)
            .Where(p => !Path.GetRelativePath(docs, p).Replace('\\', '/').StartsWith("api/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);
    }

    /// <summary>The test sources of this folder.</summary>
    public static IEnumerable<string> TestSources() => Directory.GetFiles(TestFolder, "*.cs").Order(StringComparer.Ordinal);

    /// <summary>The names of the examples marked in a page, in order.</summary>
    public static IEnumerable<string> ExampleNames(string page) =>
        File.ReadAllLines(page).Select(l => ExampleOpen().Match(l.Trim())).Where(m => m.Success).Select(m => m.Groups[1].Value);

    /// <summary>The names of the examples whose code is in a test source, in order.</summary>
    public static IEnumerable<string> RegionNames(string source) =>
        File.ReadAllLines(source).Select(l => RegionOpen().Match(l.Trim())).Where(m => m.Success).Select(m => m.Groups[1].Value);

    /// <summary>
    /// Fails unless the code of the example <paramref name="name"/> of the guide is the code between <c>// example: name</c> and
    /// <c>// /example</c> in the tests of this folder.
    /// </summary>
    /// <param name="name">The name of the example.</param>
    /// <param name="replacements">Texts of the page replaced before the comparison, such as a file name by a variable of the test.</param>
    public static void Check(string name, params (string Page, string Test)[] replacements)
    {
        string[]? pageLines = null;
        foreach (string page in Pages())
        {
            string[] lines = File.ReadAllLines(page);
            if (Array.FindIndex(lines, l => l.Trim() == $"<!-- example: {name} -->") < 0) continue;
            Assert.True(pageLines is null, $"The example '{name}' is in more than one page.");
            pageLines = Between(lines, $"<!-- example: {name} -->", "<!-- /example -->");
        }
        Assert.True(pageLines is not null, $"No page of the guide has the example '{name}'.");
        Assert.Equal("```csharp", pageLines[0]);
        Assert.Equal("```", pageLines[^1]);

        var fromPage = Normalize(pageLines[1..^1]
            .Where(line => !UsingDirective().IsMatch(line))
            .Select(line =>
            {
                line = line.Replace("Console.WriteLine(", "output.Add(", StringComparison.Ordinal);
                foreach (var (page, test) in replacements) line = line.Replace(page, test, StringComparison.Ordinal);
                return line;
            }));

        string[]? testLines = null;
        foreach (string source in TestSources())
        {
            string[] lines = File.ReadAllLines(source);
            if (Array.FindIndex(lines, l => l.Trim() == $"// example: {name}") < 0) continue;
            Assert.True(testLines is null, $"The code of the example '{name}' is in more than one test source.");
            testLines = Between(lines, $"// example: {name}", "// /example");
        }
        Assert.True(testLines is not null, $"No test source has the code of the example '{name}'.");
        Assert.Equal(fromPage, Normalize(testLines));
    }

    /// <summary>The lines strictly between the line that is <paramref name="open"/> and the next one that is <paramref name="close"/>.</summary>
    private static string[] Between(string[] lines, string open, string close)
    {
        int start = Array.FindIndex(lines, l => l.Trim() == open);
        Assert.True(start >= 0, $"No line '{open}'.");
        int end = Array.FindIndex(lines, start + 1, l => l.Trim() == close);
        Assert.True(end > start, $"No line '{close}' after '{open}'.");
        return lines[(start + 1)..end];
    }

    /// <summary>Without the blank lines, the indentation common to all the lines, and the spaces at the end of lines.</summary>
    private static string[] Normalize(IEnumerable<string> lines)
    {
        string[] kept = [.. lines.Select(l => l.TrimEnd()).Where(l => l.Length > 0)];
        int indent = kept.Length == 0 ? 0 : kept.Min(l => l.Length - l.TrimStart().Length);
        return [.. kept.Select(l => l[indent..])];
    }

    [GeneratedRegex(@"^<!-- example: (\S+) -->$")]
    private static partial Regex ExampleOpen();

    [GeneratedRegex(@"^// example: (\S+)$")]
    private static partial Regex RegionOpen();

    [GeneratedRegex(@"^using [A-Za-z][A-Za-z0-9.]*;\s*$")]
    private static partial Regex UsingDirective();
}
