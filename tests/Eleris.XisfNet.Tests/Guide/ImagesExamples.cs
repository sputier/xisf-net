using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>The examples of docs/images.md and docs/large-images.md (see <see cref="Guide"/>).</summary>
public class ImagesExamples
{
    [Fact]
    public async Task Read_pixels()
    {
        using var folder = new TempFolder();
        string path = folder.File("m42.xisf");
        var written = GuideFiles.Rgb(path, width: 5, height: 4);
        CancellationToken token = CancellationToken.None;

        // example: images-read
        using var file = XisfFile.Open(path);
        XisfImage image = file.Images[0];

        float[] planar = image.ReadPixels<float>();                         // R plane, then G, then B
        float[] interleaved = image.ReadPixels<float>(XisfPixelStorage.Normal);
        float[] green = image.ReadChannel<float>(1);                        // one channel

        // Into memory you own, without an intermediate array.
        var buffer = new float[image.SampleCount];
        image.CopyPixels<float>(buffer, XisfPixelStorage.Normal);

        // With asynchronous I/O and a cancellation token.
        float[] blue = await image.ReadChannelAsync<float>(2, token);
        // /example

        Guide.Check("images-read", ("\"m42.xisf\"", "path"));
        float[] expected = written.ReadPixels<float>();
        Assert.Equal(expected, planar);
        Assert.Equal(expected[20..40], green);
        Assert.Equal(expected[40..60], blue);
        Assert.Equal(interleaved, buffer);
        // Pixel (x, y) of channel c: c * PixelCount + y * Width + x in planar order, (y * Width + x) * ChannelCount + c in normal order.
        Assert.Equal(planar[2 * 20 + 3 * 5 + 4], interleaved[(3 * 5 + 4) * 3 + 2]);
    }

    [Fact]
    public void Create_images()
    {
        var pixels = Seeds.Samples(640 * 480 * 3, n => n % 100 / 100f);
        var samples = Seeds.Samples(256 * 256 * 64, n => (ushort)n);
        var interleaved = Seeds.Samples(640 * 480 * 3, n => (byte)n);
        var newSamples = Seeds.Samples(640 * 480 * 3, n => n / 3.0);

        // example: images-create
        // Two dimensions, samples in planar order.
        var image = XisfImage.Create<float>(pixels, width: 640, height: 480, channelCount: 3);
        image.ColorSpace = XisfColorSpace.Rgb;

        // Any number of dimensions.
        var cube = XisfImage.Create<ushort>(samples, dimensions: [256, 256, 64], channelCount: 1);

        // Samples in normal (interleaved) order: the image is stored that way too.
        var rgb = XisfImage.Create<byte>(interleaved, dimensions: [640, 480], channelCount: 3, layout: XisfPixelStorage.Normal);

        // New samples for an existing image: same geometry, any sample format.
        image.SetPixels<double>(newSamples);
        // /example

        Guide.Check("images-create");
        Assert.Equal(XisfSampleFormat.Float64, image.SampleFormat);
        Assert.Equal(newSamples, image.ReadPixels<double>());
        Assert.Equal([256, 256, 64], cube.Dimensions);
        Assert.Equal(256 * 64, cube.RowCount);
        Assert.Equal(XisfPixelStorage.Normal, rgb.PixelStorage);
        Assert.Equal(interleaved, rgb.ReadPixels<byte>(XisfPixelStorage.Normal));
    }

    [Fact]
    public void Optional_elements()
    {
        using var folder = new TempFolder();
        string path = folder.File("raw.xisf"), outPath = folder.File("out.xisf"), iccPath = folder.File("profile.icc");
        var raw = XisfImage.Create<ushort>(Seeds.Samples(8 * 6, n => (ushort)n), 8, 6);
        raw.ColorFilterArray = new XisfColorFilterArray("RGGB", 2, 2);
        raw.Resolution = new XisfResolution(72, 72);
        var created = new XisfFile();
        created.Images.Add(raw);
        created.Save(path);
        var profile = new byte[132];
        profile[36] = (byte)'a'; profile[37] = (byte)'c'; profile[38] = (byte)'s'; profile[39] = (byte)'p';
        File.WriteAllBytes(iccPath, profile);
        var rgbPlanes = Seeds.Samples(160 * 120 * 3, n => (byte)n);
        var output = new List<string>();

        // example: images-optional
        using var file = XisfFile.Open(path);
        XisfImage image = file.Images[0];

        if (image.ColorFilterArray is { } cfa)
            output.Add($"{cfa.Pattern} ({cfa.Width} x {cfa.Height}), filter at 1,0: {cfa.FilterAt(1, 0)}");   // RGGB (2 x 2), filter at 1,0: G

        if (image.Resolution is { } resolution)
            output.Add($"{resolution.Horizontal} x {resolution.Vertical} pixels per {resolution.Unit}");

        byte[]? icc = image.IccProfile?.ToArray();
        byte[]? preview = image.Thumbnail?.ReadPixels<byte>();   // the samples, in the order of Thumbnail.PixelStorage

        // Writing.
        image.ColorFilterArray = new XisfColorFilterArray("RGGB", width: 2, height: 2, name: "Bayer RGGB");
        image.Resolution = new XisfResolution(300, 300, XisfResolutionUnit.Inch);
        image.RgbWorkingSpace = XisfRgbWorkingSpace.Srgb;
        image.DisplayFunction = XisfDisplayFunction.Identity;
        image.IccProfile = new XisfIccProfile(File.ReadAllBytes(iccPath));
        image.Thumbnail = XisfThumbnail.Create<byte>(rgbPlanes, width: 160, height: 120, channelCount: 3);   // RGB, planar
        file.Save(outPath);
        // /example

        Guide.Check("images-optional", ("\"raw.xisf\"", "path"), ("\"out.xisf\"", "outPath"), ("\"profile.icc\"", "iccPath"));
        Assert.Equal(["RGGB (2 x 2), filter at 1,0: G", "72 x 72 pixels per Inch"], output);
        Assert.Null(icc);
        Assert.Null(preview);
        using var back = XisfFile.Open(outPath);
        var written = back.Images[0];
        Assert.Equal("Bayer RGGB", written.ColorFilterArray!.Name);
        Assert.Equal(300, written.Resolution!.Horizontal);
        Assert.Equal(XisfRgbWorkingSpace.Srgb.X, written.RgbWorkingSpace!.X);
        Assert.Equal(XisfDisplayFunction.Identity, written.DisplayFunction);
        Assert.Equal(132, written.IccProfile!.Length);
        Assert.Equal(XisfColorSpace.Rgb, written.Thumbnail!.ColorSpace);
        Assert.Equal(rgbPlanes, written.Thumbnail.ReadPixels<byte>());
    }

    [Fact]
    public void Fits_keywords()
    {
        var image = XisfImage.Create<ushort>(new ushort[4], 2, 2);
        image.FitsKeywords.Add(new XisfFitsKeyword("EXPTIME", "300.", "exposure time in seconds"));
        var output = new List<string>();

        // example: images-fits
        foreach (XisfFitsKeyword keyword in image.FitsKeywords)
            output.Add($"{keyword.Name} = {keyword.Value} / {keyword.Comment}");

        image.FitsKeywords.Add(new XisfFitsKeyword("OBSERVER", "'A. Astronomer'", "who took the image"));
        string observer = image.FitsKeywords.First(k => k.Name == "OBSERVER").UnquotedValue;   // A. Astronomer
        // /example

        Guide.Check("images-fits");
        Assert.Equal(["EXPTIME = 300. / exposure time in seconds"], output);
        Assert.Equal("A. Astronomer", observer);
    }

    [Fact]
    public void Read_a_large_image_by_rows()
    {
        using var folder = new TempFolder();
        string mosaicPath = folder.File("mosaic.xisf");
        var samples = Seeds.Samples(100 * 150 * 2, n => (byte)(n * 7));
        var mosaic = XisfImage.Create<byte>(samples, 100, 150, channelCount: 2);
        var created = new XisfFile();
        created.Images.Add(mosaic);
        created.Save(mosaicPath, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
        var output = new List<string>();

        // example: large-rows
        // The limit of samples is raised on purpose: the default (MaxPixelCount = 2 147 483 591) refuses such an image when the header is read.
        using var file = XisfFile.Open(mosaicPath, new XisfReadOptions { MaxPixelCount = 1L << 40 });
        XisfImage image = file.Images[0];

        double sum = 0;
        var band = new byte[64 * image.Width];
        for (long row = 0; row < image.RowCount; row += 64)
        {
            int rows = (int)Math.Min(64, image.RowCount - row);
            image.CopyRows<byte>(channel: 0, firstRow: row, rowCount: rows, band);   // or ReadRows, CopyRowsAsync, ReadRowsAsync
            foreach (byte value in band.AsSpan(0, rows * image.Width))
                sum += value;
        }
        output.Add($"Mean of the first channel: {sum / image.PixelCount}");
        // /example

        Guide.Check("large-rows", ("\"mosaic.xisf\"", "mosaicPath"));
        double expected = samples.Take(100 * 150).Sum(b => (double)b) / (100 * 150);
        Assert.Equal([$"Mean of the first channel: {expected}"], output);
    }

    [Fact]
    public void Save_a_large_image()
    {
        using var folder = new TempFolder();
        string mosaicPath = folder.File("mosaic.xisf"), titledPath = folder.File("mosaic-titled.xisf");
        var samples = Seeds.Samples(300 * 200, n => (byte)(n * 13));
        var created = new XisfFile();
        created.Images.Add(XisfImage.Create<byte>(samples, 300, 200));
        created.Save(mosaicPath);

        // example: large-copy
        using var source = XisfFile.Open(mosaicPath, new XisfReadOptions { MaxPixelCount = 1L << 40 });
        source.Metadata.Set("XISF:Title", "Mosaic of the Cygnus Wall");
        source.Save(titledPath, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
        // /example

        Guide.Check("large-copy", ("\"mosaic.xisf\"", "mosaicPath"), ("\"mosaic-titled.xisf\"", "titledPath"));
        using var back = XisfFile.Open(titledPath);
        Assert.Equal("Mosaic of the Cygnus Wall", back.Metadata.GetValue<string>("XISF:Title"));
        Assert.Equal(samples, back.Images[0].ReadPixels<byte>());
        Assert.Equal(XisfChecksumAlgorithm.Sha256, back.Images[0].DataBlock!.ChecksumAlgorithm);
    }
}
