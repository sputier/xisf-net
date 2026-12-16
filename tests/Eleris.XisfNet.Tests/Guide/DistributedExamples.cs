namespace Eleris.XisfNet.Tests;

/// <summary>The examples of docs/compression.md and docs/distributed.md (see <see cref="Guide"/>).</summary>
public class DistributedExamples
{
    [Fact]
    public void Save_compressed()
    {
        using var folder = new TempFolder();
        string path = folder.File("m42.xisf");
        XisfFile file = GuideFiles.InMemory(width: 64, height: 64);

        // example: compression-save
        file.Save(path, new XisfWriteOptions { Compression = XisfCompression.Zstd });          // zstd, byte shuffling, default level
        file.Save(path, new XisfWriteOptions { Compression = new XisfCompression(XisfCompressionCodec.Zlib, Level: 90) });
        // /example

        Guide.Check("compression-save", ("\"m42.xisf\"", "path"));
        using var back = XisfFile.Open(path);
        Assert.Equal(new XisfCompression(XisfCompressionCodec.Zlib), back.Images[0].DataBlock!.Compression);
        Assert.Equal("zlib", back.Metadata.GetValue<string>("XISF:CompressionCodecs"));
        Assert.Equal(90, back.Metadata.GetValue<int>("XISF:CompressionLevel"));
        Assert.Equal(file.Images[0].ReadPixels<float>(), back.Images[0].ReadPixels<float>());
    }

    [Fact]
    public void Save_a_distributed_unit()
    {
        using var folder = new TempFolder();
        string headerPath = folder.File("m42.xish");
        XisfFile file = GuideFiles.InMemory(width: 64, height: 64);

        // example: dist-save
        file.SaveDistributed(headerPath, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
        // Writes m42.xish and m42.xisb, side by side.
        // /example

        Guide.Check("dist-save", ("\"m42.xish\"", "headerPath"));
        Assert.True(File.Exists(folder.File("m42.xisb")));
    }

    [Fact]
    public void Open_a_distributed_unit()
    {
        using var folder = new TempFolder();
        string headerPath = folder.File("m42.xish");
        GuideFiles.InMemory(width: 64, height: 64).SaveDistributed(headerPath);
        var output = new List<string>();

        // example: dist-open
        using (var file = XisfFile.Open(headerPath))
        {
            XisfImage image = file.Images[0];
            float[] red = image.ReadChannel<float>(0);    // read from m42.xisb, opened now
            output.Add($"{red.Length} red samples, block {image.DataBlock}");
        }
        // /example

        Guide.Check("dist-open", ("\"m42.xish\"", "headerPath"));
        Assert.Single(output);
        Assert.StartsWith("4096 red samples, block path(@header_dir/m42.xisb):0x", output[0]);
    }

    [Fact]
    public void Blocks_in_another_directory()
    {
        using var folder = new TempFolder();
        string projects = Directory.CreateDirectory(folder.File("Projects")).FullName;
        string blocks = Directory.CreateDirectory(folder.File("Blocks")).FullName;
        string headerPath = Path.Combine(projects, "m42.xish");
        var written = GuideFiles.InMemory(width: 64, height: 64);
        written.SaveDistributed(headerPath);
        File.Move(Path.Combine(projects, "m42.xisb"), Path.Combine(blocks, "m42.xisb"));
        string absolute = Path.Combine(blocks, "m42.xisb").Replace('\\', '/');
        File.WriteAllText(headerPath, File.ReadAllText(headerPath).Replace("path(@header_dir/m42.xisb)", $"path({absolute})"));

        using (var refused = XisfFile.Open(headerPath))
            Assert.Throws<XisfExternalBlockException>(() => refused.Images[0].ReadPixels<float>());

        // example: dist-allowed
        var options = new XisfReadOptions { AllowedBlockDirectories = [blocks] };
        using var file = XisfFile.Open(headerPath, options);
        // /example

        Guide.Check("dist-allowed", ("@\"D:\\Astro\\Blocks\"", "blocks"), ("@\"C:\\Projects\\m42.xish\"", "headerPath"));
        Assert.Equal(written.Images[0].ReadPixels<float>(), file.Images[0].ReadPixels<float>());
    }

    [Fact]
    public async Task Blocks_at_a_url()
    {
        using var folder = new TempFolder();
        string headerPath = folder.File("m42.xish");
        GuideFiles.InMemory(width: 64, height: 64).SaveDistributed(headerPath);
        File.WriteAllText(headerPath, File.ReadAllText(headerPath).Replace("path(@header_dir/m42.xisb)", "url(https://elsewhere.example.org/m42.xisb)"));

        // example: dist-url
        using var http = new HttpClient();
        var options = new XisfReadOptions
        {
            UrlResolver = async (uri, cancellationToken) =>
            {
                if (uri.Scheme != Uri.UriSchemeHttps || uri.Host != "data.example.com")
                    throw new InvalidOperationException($"Not fetched: {uri}");
                return await http.GetStreamAsync(uri, cancellationToken);
            },
        };
        using var file = await XisfFile.OpenAsync(headerPath, options);
        // /example

        Guide.Check("dist-url", ("\"m42.xish\"", "headerPath"));
        // The header is read; the pixels are in a URL of a host the resolver refuses, so nothing is fetched.
        XisfImage image = file.Images[0];
        Assert.Equal(XisfBlockLocation.Url, image.DataBlock!.Location);
        var refused = Assert.Throws<XisfExternalBlockException>(() => image.ReadPixels<float>());
        Assert.Equal("https://elsewhere.example.org/m42.xisb", refused.Reference);
        Assert.IsType<InvalidOperationException>(refused.InnerException);
    }
}
