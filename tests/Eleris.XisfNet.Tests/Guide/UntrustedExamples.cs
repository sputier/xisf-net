using System.Security.Cryptography;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>The examples of docs/untrusted-files.md (see <see cref="Guide"/>).</summary>
public class UntrustedExamples
{
    [Fact]
    public void Open_with_the_untrusted_limits()
    {
        using var folder = new TempFolder();
        string path = folder.File("upload.xisf");
        var written = GuideFiles.Rgb(path);

        // example: untrusted-open
        using var file = XisfFile.Open(path, XisfReadOptions.Untrusted);
        // /example

        Guide.Check("untrusted-open");
        Assert.Equal(written.ReadPixels<float>(), file.Images[0].ReadPixels<float>());
    }

    /// <summary>The example, on a valid file, a file whose image is too large, and a file that is not XISF.</summary>
    [Theory]
    [InlineData("valid")]
    [InlineData("too large")]
    [InlineData("damaged")]
    public void Handle_the_errors(string kind)
    {
        using var folder = new TempFolder();
        string path = folder.File("upload.xisf");
        File.WriteAllBytes(path, kind switch
        {
            "valid" => Seeds.Save(GuideFile()),
            // 20 000 x 20 000 samples: more than the 128 Mi of Untrusted.
            "too large" => Raw.File("<Image geometry=\"20000:20000:1\" sampleFormat=\"UInt16\" location=\"attachment:4096:800000000\"/>"),
            _ => [.. "XISF0100"u8, 1, 2, 3],
        });
        var output = new List<string>();

        // example: untrusted-errors
        try
        {
            using var file = XisfFile.Open(path, XisfReadOptions.Untrusted);
            XisfImage image = file.Images[0];
            if (image.SampleFormat != XisfSampleFormat.UInt16)
                throw new NotSupportedException($"Only 16-bit images are accepted, not {image.SampleFormat}.");
            ushort[] pixels = image.ReadPixels<ushort>();
            output.Add($"{image.Width} x {image.Height}, {pixels.Length} samples");
        }
        catch (XisfLimitExceededException e)
        {
            output.Add($"Too large: {e.LimitName}");   // the name of the limit, such as MaxPixelCount
        }
        catch (XisfException e)
        {
            output.Add($"Not a valid XISF file: {e.Message}");
        }
        // /example

        Guide.Check("untrusted-errors");
        string line = Assert.Single(output);
        switch (kind)
        {
            case "valid": Assert.Equal("4 x 3, 12 samples", line); break;
            case "too large": Assert.Equal("Too large: MaxPixelCount", line); break;
            default: Assert.StartsWith("Not a valid XISF file: ", line); break;
        }

        static XisfFile GuideFile()
        {
            var file = new XisfFile();
            file.Images.Add(XisfImage.Create<ushort>(new ushort[12], 4, 3));
            return file;
        }
    }

    [Fact]
    public void Require_a_signature()
    {
        using var folder = new TempFolder();
        string path = folder.File("upload.xisf");
        using var key = RSA.Create(2048);
        GuideFiles.InMemory().Save(path, new XisfWriteOptions { Signing = new XisfSigningOptions(key) });
        using RSA publisherKey = RSA.Create();
        publisherKey.ImportParameters(key.ExportParameters(includePrivateParameters: false));

        // example: untrusted-signed
        var options = XisfReadOptions.Untrusted with
        {
            RequireValidSignature = true,
            SignatureVerification = new XisfSignatureVerificationOptions { PublicKey = publisherKey },
        };
        using var file = XisfFile.Open(path, options);
        // /example

        Guide.Check("untrusted-signed");
        Assert.Single(file.Images);
        using var otherKey = RSA.Create(2048);
        var refused = Assert.Throws<XisfSignatureException>(() =>
            XisfFile.Open(path, options with { SignatureVerification = new XisfSignatureVerificationOptions { PublicKey = otherKey } }));
        Assert.Equal(XisfSignatureStatus.Invalid, refused.Result.Status);
    }
}
