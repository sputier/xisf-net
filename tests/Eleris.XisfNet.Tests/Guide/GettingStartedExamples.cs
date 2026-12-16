using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>The examples of docs/getting-started.md (see <see cref="Guide"/>).</summary>
public class GettingStartedExamples
{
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

        // example: start-read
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

        Guide.Check("start-read", ("\"masterLight.xisf\"", "path"));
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

        // example: start-write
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

        Guide.Check("start-write", ("\"m42.xisf\"", "path"));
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
}
