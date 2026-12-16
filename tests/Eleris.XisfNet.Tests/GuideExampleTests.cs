using Eleris.XisfNet.Fuzzing;
using System.Runtime.CompilerServices;

namespace Eleris.XisfNet.Tests;

/// <summary>
/// The examples of docs/getting-started.md. Each example of the guide is marked by <c>&lt;!-- example: name --&gt;</c>; the lines between
/// the markers <c>// example: name</c> and <c>// /example</c> of this file are the same code, compiled and run here. The test fails when the
/// two differ, so a change to the guide that is not made here (or the reverse) is caught. Two things are replaced in the guide before the
/// comparison, because a test cannot print to the console or use the user's files: <c>Console.WriteLine(</c> becomes <c>output.Add(</c>, and
/// the names of the files become <c>path</c>.
/// </summary>
public class GuideExampleTests
{
    private static readonly string ThisFile = SourcePath();

    private static string SourcePath([CallerFilePath] string path = "") => path;

    [Fact]
    public void The_read_example_runs_as_written_in_the_guide()
    {
        using var folder = new TempFolder();
        string path = folder.File("masterLight.xisf");
        var written = new XisfImage[2];
        for (int i = 0; i < written.Length; i++)
        {
            written[i] = XisfImage.Create<float>(Seeds.Samples(4 * 3 * 3, n => n * 0.25f), width: 4, height: 3, channelCount: 3);
            written[i].ColorSpace = XisfColorSpace.Rgb;
            written[i].Id = i == 0 ? "integration" : "rejection_low";
        }
        written[0].FitsKeywords.Add(new XisfFitsKeyword("EXPTIME", "300.000", "[s]"));
        written[0].Properties.Set("Observation:Object:Name", "IC1396");
        var created = new XisfFile();
        created.Images.Add(written[0]);
        created.Images.Add(written[1]);
        created.Save(path);

        var output = new List<string>();

        // example: read
        using var file = XisfFile.Open(path);

        foreach (XisfImage image in file.Images)
            output.Add($"{image.Id}: {image.Width} x {image.Height}, {image.ChannelCount} channel(s), {image.SampleFormat}, {image.ColorSpace}");

        XisfImage light = file.Images[0];
        output.Add($"Target: {light.Properties.GetValue<string>("Observation:Object:Name")}");
        output.Add($"Exposure: {light.FitsKeywords.First(k => k.Name == "EXPTIME").Value} s");

        // One channel, or every channel in planar or normal (interleaved) order.
        float[] red = light.ReadChannel<float>(0);
        float[] rgb = light.ReadPixels<float>(XisfPixelStorage.Normal);
        output.Add($"First pixel: R {rgb[0]}, G {rgb[1]}, B {rgb[2]}");
        // /example

        AssertSameAsGuide("read");
        Assert.Equal(
        [
            "integration: 4 x 3, 3 channel(s), Float32, Rgb",
            "rejection_low: 4 x 3, 3 channel(s), Float32, Rgb",
            "Target: IC1396",
            "Exposure: 300.000 s",
            "First pixel: R 0, G 3, B 6",
        ], output);
        Assert.Equal(12, red.Length);
        Assert.Equal(written[0].ReadChannel<float>(0), red);
        Assert.Equal(new float[] { 0, 3, 6 }, rgb[..3]);
    }

    [Fact]
    public void The_write_example_runs_as_written_in_the_guide()
    {
        using var folder = new TempFolder();
        string path = folder.File("m42.xisf");

        // example: write
        // 640 x 480 pixels, three channels in planar order: all the red samples, then the green ones, then the blue ones.
        var pixels = new ushort[640 * 480 * 3];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = (ushort)(i % 65536);

        var image = XisfImage.Create<ushort>(pixels, width: 640, height: 480, channelCount: 3);
        image.ColorSpace = XisfColorSpace.Rgb;
        image.ImageType = "Light";
        image.FitsKeywords.Add(new XisfFitsKeyword("OBJECT", "'M42'", "name of the target"));
        image.Properties.Set("Observation:Object:Name", "M42")
                        .Set("Instrument:ExposureTime", 300.0);

        var file = new XisfFile();
        file.Images.Add(image);
        file.Save(path, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
        // /example

        AssertSameAsGuide("write");
        using var read = XisfFile.Open(path);
        var back = Assert.Single(read.Images);
        Assert.Equal(pixels, back.ReadPixels<ushort>());
        Assert.Equal(XisfColorSpace.Rgb, back.ColorSpace);
        Assert.Equal("Light", back.ImageType);
        Assert.Equal("M42", back.Properties.GetValue<string>("Observation:Object:Name"));
        Assert.Equal(300.0, back.Properties.GetValue<double>("Instrument:ExposureTime"));
        Assert.Equal("'M42'", Assert.Single(back.FitsKeywords).Value);
        Assert.Contains("sha-256:", Raw.HeaderOf(File.ReadAllBytes(path)));
    }

    private static void AssertSameAsGuide(string name)
    {
        string root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile)!, "..", ".."));
        string guide = Path.Combine(root, "docs", "getting-started.md");
        Assert.True(File.Exists(guide), $"{guide} is not there: the test reads the guide from the source tree.");

        string[] guideLines = Between(File.ReadAllLines(guide), $"<!-- example: {name} -->", "<!-- /example -->");
        Assert.Equal("```csharp", guideLines[0]);
        Assert.Equal("```", guideLines[^1]);
        var fromGuide = Normalize(guideLines[1..^1]
            .Where(line => !line.StartsWith("using Eleris.XisfNet;", StringComparison.Ordinal))
            .Select(line => line.Replace("Console.WriteLine(", "output.Add(").Replace("\"masterLight.xisf\"", "path").Replace("\"m42.xisf\"", "path")));
        var fromTest = Normalize(Between(File.ReadAllLines(ThisFile), $"// example: {name}", "// /example"));
        Assert.Equal(fromGuide, fromTest);
    }

    /// <summary>The lines strictly between the line that is <paramref name="open"/> and the next one that is <paramref name="close"/>, indentation of the first line removed from all.</summary>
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
}
