namespace Eleris.XisfNet.Tests;

/// <summary>The examples of docs/files.md (see <see cref="Guide"/>).</summary>
public class FilesExamples
{
    [Fact]
    public async Task Open_and_read()
    {
        using var folder = new TempFolder();
        string path = folder.File("m42.xisf");
        var written = GuideFiles.Rgb(path);
        using var httpStream = new ForwardOnlyStream(new MemoryStream(File.ReadAllBytes(path)));
        CancellationToken token = CancellationToken.None;

        // example: files-open-read
        // Open: the header now, the pixels when asked. Keep the file open as long as its images are used.
        using (var file = XisfFile.Open(path))
        {
            float[] luminance = file.Images[0].ReadChannel<float>(0);
        }

        // Read: everything in memory, nothing left open.
        XisfFile copy = await XisfFile.ReadAsync(httpStream, cancellationToken: token);
        // /example

        Guide.Check("files-open-read", ("\"m42.xisf\"", "path"));
        Assert.Equal(written.ReadPixels<float>(), copy.Images[0].ReadPixels<float>());
    }

    [Fact]
    public void The_structure_of_a_file()
    {
        using var folder = new TempFolder();
        string path = folder.File("masterLight.xisf");
        var created = new XisfFile();
        created.Images.Add(XisfImage.Create<ushort>(new ushort[12], 4, 3));
        created.Images.Add(XisfImage.Create<ushort>(new ushort[12], 4, 3));
        created.Save(path, new XisfWriteOptions { CreatorApplication = "PixInsight 1.9.3" });
        var output = new List<string>();

        // example: files-structure
        using var file = XisfFile.Open(path);
        output.Add($"XISF {file.Version}, header of {file.HeaderSize} bytes, {file.Images.Count} images");
        output.Add(file.HeaderComments[0]);                                       // Created with PixInsight software...
        output.Add(file.Metadata.GetValue<string>("XISF:CreatorApplication"));    // PixInsight 1.9.3
        // /example

        Guide.Check("files-structure", ("\"masterLight.xisf\"", "path"));
        Assert.Equal($"XISF 1.0, header of {file.HeaderSize} bytes, 2 images", output[0]);
        Assert.StartsWith("Extensible Image Serialization Format", output[1].Trim());
        Assert.Equal("PixInsight 1.9.3", output[2]);
    }

    [Fact]
    public void Save_with_options()
    {
        using var folder = new TempFolder();
        string path = folder.File("m42.xisf");
        XisfFile file = GuideFiles.InMemory(width: 64, height: 64);

        // example: files-save
        var options = new XisfWriteOptions
        {
            ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256,  // a checksum for every block; None by default, as PixInsight
            BlockAlignment = 4096,                             // attached blocks start at multiples of 4096 bytes (the default)
            MaxInlineBlockSize = 3072,                         // smaller blocks are written in the header, in base64 (the default)
            CreatorApplication = "My Stacker 2.1",             // XISF:CreatorApplication
            Compression = XisfCompression.Zstd,                // compress the pixels (none by default); see Compression
        };

        file.Save(path, options);
        // /example

        Guide.Check("files-save", ("\"m42.xisf\"", "path"));
        using var back = XisfFile.Open(path);
        Assert.Equal("My Stacker 2.1", back.Metadata.GetValue<string>("XISF:CreatorApplication"));
        Assert.Equal(XisfChecksumAlgorithm.Sha256, back.Images[0].DataBlock!.ChecksumAlgorithm);
        Assert.Equal(XisfCompressionCodec.Zstd, back.Images[0].DataBlock!.Compression!.Codec);
        Assert.Equal(file.Images[0].ReadPixels<float>(), back.Images[0].ReadPixels<float>());
    }

    [Fact]
    public void Save_without_replacing()
    {
        using var folder = new TempFolder();
        string target = folder.File("m42-reduced.xisf");
        File.WriteAllBytes(target, [1, 2, 3]);
        XisfFile file = GuideFiles.InMemory();
        var output = new List<string>();

        // example: files-create-new
        try
        {
            file.Save(target, mode: XisfSaveMode.CreateNew);
        }
        catch (XisfFileExistsException e)
        {
            output.Add($"Not replaced: {e.FileName}");
        }
        // /example

        Guide.Check("files-create-new", ("\"m42-reduced.xisf\"", "target"));
        Assert.Equal([$"Not replaced: {target}"], output);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(target));
    }

    [Fact]
    public void Options_derived_from_the_defaults()
    {
        using var folder = new TempFolder();
        string path = folder.File("m42.xisf");
        GuideFiles.Rgb(path);

        // example: files-raise-limits
        // A header deeper than 32 levels, or an image of nearly one value compressed more than 1000 times:
        var options = XisfReadOptions.Default with { MaxXmlDepth = 64, MaxDecompressionRatio = 0 };
        // /example

        Guide.Check("files-raise-limits");
        using var file = XisfFile.Open(path, options);
        Assert.Single(file.Images);
        Assert.Equal(4096, options.MaxBlockIndexElements);
    }

    [Fact]
    public void Options_from_an_initializer()
    {
        using var folder = new TempFolder();
        string path = folder.File("m42.xisf");
        var written = GuideFiles.Rgb(path);

        // example: files-careful
        var careful = new XisfReadOptions { MaxHeaderSize = 4 << 20, MaxBlockSize = 512 << 20, MaxPixelCount = 100_000_000 };
        using var file = XisfFile.Open(path, careful);
        // /example

        Guide.Check("files-careful");
        Assert.Equal(written.ReadPixels<float>(), file.Images[0].ReadPixels<float>());
    }

    [Fact]
    public void Options_for_files_you_do_not_control()
    {
        using var folder = new TempFolder();
        string path = folder.File("upload.xisf");
        var written = GuideFiles.Rgb(path);

        // example: files-untrusted
        using var file = XisfFile.Open(path, XisfReadOptions.Untrusted);

        // Raise only what your application needs; the rest stays.
        var wider = XisfReadOptions.Untrusted with { MaxPixelCount = 500_000_000, MaxBlockSize = 1L << 30, MaxTotalDecodedBytes = 2L << 30 };
        // /example

        Guide.Check("files-untrusted");
        Assert.Equal(written.ReadPixels<float>(), file.Images[0].ReadPixels<float>());
        Assert.Equal(XisfReadOptions.Untrusted.MaxInputBytes, wider.MaxInputBytes);
        Assert.Equal(500_000_000, wider.MaxPixelCount);
        using var again = XisfFile.Open(path, wider);
    }
}
