using System.Security.Cryptography;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #43: the names, shapes and validation of the public API settled before 0.1.0.</summary>
public class PublicApiTests
{
    [Fact]
    public void Every_option_type_is_set_with_init_properties_and_with_expressions()
    {
        var read = XisfReadOptions.Untrusted with { MaxPixelCount = 500_000_000 };
        Assert.Equal(500_000_000, read.MaxPixelCount);
        Assert.Equal(XisfReadOptions.Untrusted.MaxBlockSize, read.MaxBlockSize);
        Assert.Equal(new XisfReadOptions(), XisfReadOptions.Default);

        var write = new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 } with { BlockAlignment = 64 };
        Assert.Equal(XisfChecksumAlgorithm.Sha256, write.ChecksumAlgorithm);
        Assert.Equal(64, write.BlockAlignment);

        using var key = RSA.Create(2048);
        var verification = XisfSignatureVerificationOptions.Default with { PublicKey = key };
        Assert.Same(key, verification.PublicKey);
        Assert.Null(XisfSignatureVerificationOptions.Default.PublicKey);
        Assert.Equal(2048, verification.MinKeySize);

        var signing = new XisfSigningOptions(key) with { HashAlgorithm = HashAlgorithmName.SHA384 };
        Assert.Same(key, signing.PrivateKey);
        Assert.Equal(HashAlgorithmName.SHA384, signing.HashAlgorithm);
    }

    [Fact]
    public void An_image_is_written_with_the_compression_it_was_read_with()
    {
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(new ushort[64 * 64], 64, 64));
        file.Images[0].Compression = XisfCompression.Lz4Hc;
        using var read = Raw.Read(Seeds.Save(file));
        var image = read.Images[0];
        Assert.Equal(new XisfCompression(XisfCompressionCodec.Lz4Hc, Shuffle: true), image.DataBlock!.Compression);
        Assert.StartsWith("lz4hc+sh:8192:2", image.DataBlock.CompressionAttribute);
        Assert.Null(image.DataBlock.SubblocksAttribute);

        image.Compression = image.DataBlock.Compression;
        using var again = Raw.Read(Seeds.Save(read));
        Assert.Equal(image.DataBlock.Compression, again.Images[0].DataBlock!.Compression);
        Assert.Null(Raw.Read(Seeds.Save(new XisfFile { Images = { XisfImage.Create<byte>(new byte[4], 2, 2) } })).Images[0].DataBlock!.Compression);
    }
}
