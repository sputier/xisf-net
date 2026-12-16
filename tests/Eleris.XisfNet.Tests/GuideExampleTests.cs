namespace Eleris.XisfNet.Tests;

/// <summary>The examples of docs/getting-started.md, as they are written there, so that they keep compiling and working.</summary>
public class GuideExampleTests
{
    [Fact]
    public void The_getting_started_examples_run()
    {
        using var folder = new TempFolder();
        string path = folder.File("m42.xisf");

        // Write an image
        var pixels = new ushort[640 * 480 * 3];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = (ushort)(i % 65536);

        var image = XisfImage.Create<ushort>(pixels, width: 640, height: 480, channelCount: 3);
        image.ColorSpace = XisfColorSpace.Rgb;
        image.ImageType = "Light";
        image.FitsKeywords.Add(new XisfFitsKeyword("OBJECT", "'M42'", "name of the target"));
        image.FitsKeywords.Add(new XisfFitsKeyword("EXPTIME", "300.000", "[s]"));
        image.Properties.Set("Observation:Object:Name", "M42")
                        .Set("Instrument:ExposureTime", 300.0);

        var created = new XisfFile();
        created.Images.Add(image);
        created.Save(path, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });

        // Read an image
        using var file = XisfFile.Open(path);
        var lines = new List<string>();
        foreach (XisfImage each in file.Images)
            lines.Add($"{each.Id}: {each.Width} x {each.Height}, {each.ChannelCount} channel(s), {each.SampleFormat}, {each.ColorSpace}");
        XisfImage light = file.Images[0];
        lines.Add($"Target: {light.Properties.GetValue<string>("Observation:Object:Name")}");
        lines.Add($"Exposure: {light.FitsKeywords.First(k => k.Name == "EXPTIME").Value} s");
        ushort[] red = light.ReadChannel<ushort>(0);
        ushort[] rgb = light.ReadPixels<ushort>(XisfPixelStorage.Normal);

        Assert.Equal([": 640 x 480, 3 channel(s), UInt16, Rgb", "Target: M42", "Exposure: 300.000 s"], lines);
        Assert.Equal(pixels[..(640 * 480)], red);
        Assert.Equal(new ushort[] { pixels[0], pixels[640 * 480], pixels[2 * 640 * 480] }, rgb[..3]);
    }
}
