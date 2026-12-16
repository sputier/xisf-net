namespace Eleris.XisfNet.Tests;

/// <summary>
/// A fact that runs only when the PixInsight sample file is on this machine: <c>temp/samples/masterLight_OH_RGB.xisf</c> in a parent
/// folder of the tests, or the file named by the XISFNET_SAMPLE variable. The file is large and is never committed, so the CI skips it.
/// </summary>
public sealed class SampleFactAttribute : FactAttribute
{
    public SampleFactAttribute()
    {
        if (SampleFile.Path is null) Skip = "The PixInsight sample file (temp/samples/masterLight_OH_RGB.xisf) is not on this machine.";
    }
}

internal static class SampleFile
{
    public static readonly string? Path = Find();

    private static string? Find()
    {
        string? variable = Environment.GetEnvironmentVariable("XISFNET_SAMPLE");
        if (variable is not null && File.Exists(variable)) return variable;
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string candidate = System.IO.Path.Combine(directory.FullName, "temp", "samples", "masterLight_OH_RGB.xisf");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}

/// <summary>A real file written by PixInsight 1.9.3: three Float32 RGB images of 4144 x 2822, a header of 1.2 MB. It is only read.</summary>
public class SampleFileTests
{
    [SampleFact]
    public void The_structure_of_the_PixInsight_file_is_read()
    {
        using var file = XisfFile.Open(SampleFile.Path!);

        Assert.Equal(1235992, file.HeaderSize);
        Assert.Contains(file.HeaderComments, c => c.Contains("PixInsight", StringComparison.Ordinal));
        Assert.Equal("http://www.pixinsight.com/xisf", file.Namespaces[""]);
        Assert.Equal(3, file.Images.Count);
        Assert.Equal(["integration", "rejection_low", "rejection_high"], file.Images.Select(i => i.Id));

        var image = file.Images[0];
        Assert.Equal([4144, 2822], image.Dimensions);
        Assert.Equal(3, image.ChannelCount);
        Assert.Equal(XisfSampleFormat.Float32, image.SampleFormat);
        Assert.Equal(XisfColorSpace.Rgb, image.ColorSpace);
        Assert.Equal(XisfPixelStorage.Planar, image.PixelStorage);
        Assert.Equal(new XisfBounds(0, 1), image.Bounds);
        Assert.Equal("MasterLight", image.ImageType);
        Assert.Equal(XisfBlockLocation.Attachment, image.DataBlock!.Location);
        Assert.Equal(1236992, image.DataBlock.Position);
        Assert.Equal(140332416, image.DataBlock.Size);

        Assert.Equal(62, image.FitsKeywords.Count);
        Assert.Contains(image.FitsKeywords, k => k.Name == "OBJECT" && k.Value == "'IC1396'" && k.UnquotedValue == "IC1396");
        Assert.Contains(image.FitsKeywords, k => k.Name == "EXPTIME" && k.Value == "300.000" && k.Comment == "Exposure time in seconds");

        Assert.Equal(34, image.Properties.Count);
        Assert.Equal("IC1396", image.Properties.GetValue<string>("Observation:Object:Name"));
        Assert.Equal(1u, image.Properties.GetValue<uint>("Instrument:Camera:XBinning"));
        Assert.Equal(new DateTimeOffset(2024, 9, 22, 18, 26, 48, 404, TimeSpan.Zero), image.Properties.GetValue<DateTimeOffset>("Observation:Time:Start"));
        Assert.Equal(3, image.Properties.GetValue<double[]>("PCL:Noise:Sigmas").Length);
        Assert.Equal(3, image.Properties.GetValue<uint[]>("PCL:Signal:PSFCounts").Length);

        Assert.Equal(7, file.Metadata.Count);
        Assert.Equal("PixInsight 1.9.3", file.Metadata.GetValue<string>("XISF:CreatorApplication"));
        Assert.Equal(4096, file.Metadata.GetValue<int>("XISF:BlockAlignmentSize"));
    }

    [SampleFact]
    public async Task The_pixels_are_read_by_channel_and_whole()
    {
        using var file = await XisfFile.OpenAsync(SampleFile.Path!);
        var image = file.Images[0];

        float[] red = image.ReadChannel<float>(0);
        Assert.Equal(image.PixelCount, red.Length);
        Assert.All(red.Take(10000), v => Assert.InRange(v, 0f, 1f));

        float[] all = await image.ReadPixelsAsync<float>(XisfPixelStorage.Normal);
        for (int i = 0; i < 1000; i += 37)
            Assert.Equal(red[i], all[i * 3]);
    }

    [SampleFact]
    public void An_image_of_the_file_is_written_and_read_back()
    {
        using var folder = new TempFolder();
        using var source = XisfFile.Open(SampleFile.Path!);
        var copy = new XisfFile();
        copy.Images.Add(source.Images[1]);
        copy.Metadata.Set("XISF:Title", "rejection map");
        copy.Save(folder.File("copy.xisf"), new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });

        using var reread = XisfFile.Open(folder.File("copy.xisf"));
        var image = Assert.Single(reread.Images);
        Assert.Equal("rejection_low", image.Id);
        Assert.Equal(XisfChecksumAlgorithm.Sha256, image.DataBlock!.ChecksumAlgorithm);
        Assert.Equal(source.Images[1].ReadChannel<float>(2), image.ReadChannel<float>(2));
        Assert.Equal(source.Images[1].Properties.GetValue<string>("PixInsight:ProcessingHistory"), image.Properties.GetValue<string>("PixInsight:ProcessingHistory"));
    }

    [SampleFact]
    public void The_PixInsight_file_has_none_of_the_optional_elements_and_keeps_none_unknown()
    {
        using var file = XisfFile.Open(SampleFile.Path!);
        foreach (var image in file.Images)
        {
            Assert.Null(image.ColorFilterArray);
            Assert.Null(image.Resolution);
            Assert.Null(image.DisplayFunction);
            Assert.Null(image.RgbWorkingSpace);
            Assert.Null(image.IccProfile);
            Assert.Null(image.Thumbnail);
            Assert.Empty(image.UnknownElements);
        }
    }

    [SampleFact]
    public void Optional_elements_added_to_an_image_of_the_file_are_written_and_read_back_with_its_pixels()
    {
        using var folder = new TempFolder();
        using var source = XisfFile.Open(SampleFile.Path!);
        var image = source.Images[1];
        image.Resolution = new XisfResolution(72, 72);
        image.ColorFilterArray = new XisfColorFilterArray("RGGB", 2, 2);
        image.RgbWorkingSpace = XisfRgbWorkingSpace.Srgb;
        image.DisplayFunction = XisfDisplayFunction.Identity;
        image.IccProfile = new XisfIccProfile(new byte[] { 1, 2, 3, 4 });
        image.Thumbnail = XisfThumbnail.Create<byte>(new byte[8 * 8 * 3], 8, 8, 3);
        var copy = new XisfFile();
        copy.Images.Add(image);
        copy.Save(folder.File("copy.xisf"));

        using var reread = XisfFile.Open(folder.File("copy.xisf"));
        var back = Assert.Single(reread.Images);
        Assert.Equal(new XisfResolution(72, 72), back.Resolution);
        Assert.Equal(new XisfColorFilterArray("RGGB", 2, 2), back.ColorFilterArray);
        Assert.Equal(XisfRgbWorkingSpace.Srgb, back.RgbWorkingSpace);
        Assert.Equal(XisfDisplayFunction.Identity, back.DisplayFunction);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, back.IccProfile!.ToArray());
        Assert.Equal(8 * 8 * 3, back.Thumbnail!.SampleCount);
        Assert.Equal(image.ReadChannel<float>(1), back.ReadChannel<float>(1));
    }
}
