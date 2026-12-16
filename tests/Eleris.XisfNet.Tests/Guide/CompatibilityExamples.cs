using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>The examples of docs/compatibility.md (see <see cref="Guide"/>).</summary>
public class CompatibilityExamples
{
    [Fact]
    public void A_file_for_other_programs()
    {
        using var folder = new TempFolder();
        string path = folder.File("light.xisf");
        var pixels = Seeds.Samples(640 * 480, n => (ushort)(n % 4000 + 300));

        // example: compatibility-portable
        var image = XisfImage.Create<ushort>(pixels, width: 640, height: 480);
        image.ImageType = "Light";
        image.Properties.Set("Instrument:ExposureTime", 120.0);
        image.FitsKeywords.Add(new XisfFitsKeyword("EXPTIME", "120.", "exposure time in seconds"));
        image.FitsKeywords.Add(new XisfFitsKeyword("IMAGETYP", "'Light Frame'", "type of the image"));

        var file = new XisfFile();
        file.Images.Add(image);
        file.Save(path, new XisfWriteOptions { Compression = XisfCompression.Lz4Hc });
        // /example

        Guide.Check("compatibility-portable", ("\"light.xisf\"", "path"));
        using var back = XisfFile.Open(path);
        var read = back.Images[0];
        Assert.Equal(pixels, read.ReadPixels<ushort>());
        Assert.Equal(XisfCompression.Lz4Hc, read.DataBlock!.Compression);
        Assert.Equal(XisfPropertyType.Float32, read.Properties.Find("Instrument:ExposureTime")!.Type);
        Assert.Equal("Light Frame", read.FitsKeywords.Single(k => k.Name == "IMAGETYP").UnquotedValue);
    }
}
