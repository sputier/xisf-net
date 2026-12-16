using System.Security.Cryptography;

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
}
