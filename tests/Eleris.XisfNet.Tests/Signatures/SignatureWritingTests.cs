using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests.Signatures;

/// <summary>Issue #17: signing the header on save.</summary>
public class SignatureWritingTests
{
    private static XisfFile Sample()
    {
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(Enumerable.Range(0, 20000).Select(i => (ushort)i).ToArray(), 100, 100, 2));
        file.Images.Add(XisfImage.Create<byte>(new byte[16], 4, 4));
        file.Properties.Set("Note", "ampersand &, less <, CR\r, tab\t, quote \", 中文 𝔸");
        file.Properties.Set("Vector", new double[] { 1, 2, 3 });
        return file;
    }

    public static TheoryData<string> Keys => new() { "rsa-2048", "rsa-3072", "p256", "p384", "p521" };

    private static AsymmetricAlgorithm MakeKey(string name) => name switch
    {
        "rsa-2048" => RSA.Create(2048),
        "rsa-3072" => RSA.Create(3072),
        "p256" => ECDsa.Create(ECCurve.NamedCurves.nistP256),
        "p384" => ECDsa.Create(ECCurve.NamedCurves.nistP384),
        _ => ECDsa.Create(ECCurve.NamedCurves.nistP521),
    };

    [Theory]
    [MemberData(nameof(Keys))]
    public void A_signed_file_verifies_with_its_key(string name)
    {
        using var key = MakeKey(name);
        foreach (var hash in new[] { HashAlgorithmName.SHA256, HashAlgorithmName.SHA384, HashAlgorithmName.SHA512 })
            foreach (bool c14n10 in new[] { false, true })
            {
                byte[] bytes = Seeds.Save(Sample(), new XisfWriteOptions { Signing = new XisfSigningOptions(key) { HashAlgorithm = hash, UseCanonicalXml10 = c14n10 } });
                using var file = Raw.Read(bytes);
                Assert.Equal(XisfSignaturePlacement.Detached, file.Signature!.Placement);
                Assert.Equal(c14n10 ? "http://www.w3.org/TR/2001/REC-xml-c14n-20010315" : "http://www.w3.org/2006/12/xml-c14n11", file.Signature.CanonicalizationMethod);
                Assert.Equal(XisfSignatureStatus.Valid, file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = key }).Status);
                Assert.Equal(XisfSignatureStatus.Untrusted, file.VerifySignature().Status);
                Assert.Equal(XisfSignatureKeySource.KeyValue, file.VerifySignature().KeySource);
                Assert.Equal(Sample().Images[0].ReadPixels<ushort>(), file.Images[0].ReadPixels<ushort>());
            }
    }

    [Fact]
    public void The_header_has_the_form_of_the_specification()
    {
        using var key = RSA.Create(2048);
        string header = Raw.HeaderOf(Seeds.Save(Sample(), new XisfWriteOptions { Signing = new XisfSigningOptions(key) }));
        Assert.Contains("<xisf version=\"1.0\"", header);
        Assert.Contains(" id=\"XISFRootElement\"", header);
        Assert.Matches("</xisf><Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><SignedInfo>.*<Reference URI=\"#XISFRootElement\"><DigestMethod", header);
        Assert.EndsWith("</Signature>", header.TrimEnd('\0'));
        // Every block gets a checksum, SHA-256 by default when signing.
        var attached = System.Text.RegularExpressions.Regex.Matches(header, "<[^>]*location=\"attachment[^>]*>");
        Assert.NotEmpty(attached);
        Assert.All(attached, m => Assert.Contains("checksum=\"sha-256:", m.Value));
    }

    [Fact]
    public void A_certificate_is_written_and_given_back()
    {
        using var certificate = MakeCertificate();
        byte[] bytes = Seeds.Save(Sample(), new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha512, Signing = new XisfSigningOptions(certificate) });
        using var file = Raw.Read(bytes);
        Assert.Equal(1, file.Signature!.CertificateCount);
        var result = file.VerifySignature(new XisfSignatureVerificationOptions
        {
            TrustValidator = signer => signer.Certificate!.Thumbprint == certificate.Thumbprint,
        });
        Assert.Equal(XisfSignatureStatus.Valid, result.Status);
        using (var signer = result.GetSignerCertificate()!)
            Assert.Equal(certificate.Thumbprint, signer.Thumbprint);
        Assert.Contains("checksum=\"sha-512:", Raw.HeaderOf(bytes));
    }

    [Fact]
    public void Changed_pixels_of_a_signed_file_fail_their_checksum()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] bytes = Seeds.Save(Sample(), new XisfWriteOptions { Signing = new XisfSigningOptions(key) });
        bytes[^1] ^= 1;
        using var file = XisfFile.Open(new MemoryStream(bytes));
        Assert.Equal(XisfSignatureStatus.Valid, file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = key }).Status);
        Assert.Throws<XisfChecksumException>(() => file.Images[0].ReadPixels<ushort>());
    }

    [Fact]
    public void A_signed_file_read_and_saved_again_can_be_signed_again()
    {
        using var first = RSA.Create(2048);
        using var second = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        using var read = Raw.Read(Seeds.Save(Sample(), new XisfWriteOptions { Signing = new XisfSigningOptions(first) }));
        using var again = Raw.Read(Seeds.Save(read, new XisfWriteOptions { Signing = new XisfSigningOptions(second) { RootId = "root" } }));
        Assert.Equal("#root", again.Signature!.References[0].Uri);
        Assert.Equal(XisfSignatureStatus.Valid, again.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = second }).Status);
        Assert.Equal(XisfSignatureFailure.NoKey, again.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = first }).Failure);
    }

    [Fact]
    public async Task A_file_saved_to_a_path_asynchronously_is_signed()
    {
        using var key = RSA.Create(2048);
        using var folder = new TempFolder();
        string path = folder.File("signed.xisf");
        await Sample().SaveAsync(path, new XisfWriteOptions { Signing = new XisfSigningOptions(key) });
        using var file = XisfFile.Open(path, new XisfReadOptions
        {
            RequireValidSignature = true,
            SignatureVerification = new XisfSignatureVerificationOptions { PublicKey = key },
        });
        Assert.Equal(2, file.Images.Count);
    }

    /// <summary>Issue #41: the signing settings are refused as the <c>options</c> argument of the save, before anything is written.</summary>
    private static void RefusedOption(Action save) => Assert.Equal("options", Assert.Throws<ArgumentException>(save).ParamName);

    [Fact]
    public void Weak_or_unsupported_signing_settings_are_refused()
    {
        using var small = RSA.Create(1024);
        RefusedOption(() => Seeds.Save(Sample(), new XisfWriteOptions { Signing = new XisfSigningOptions(small) }));
        using var rsa = RSA.Create(2048);
        RefusedOption(() => Seeds.Save(Sample(), new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1, Signing = new XisfSigningOptions(rsa) }));
        RefusedOption(() => Seeds.Save(Sample(), new XisfWriteOptions { Signing = new XisfSigningOptions(rsa) { HashAlgorithm = HashAlgorithmName.SHA1 } }));
        RefusedOption(() => Seeds.Save(Sample(), new XisfWriteOptions { Signing = new XisfSigningOptions(rsa) { HashAlgorithm = HashAlgorithmName.MD5 } }));
        RefusedOption(() => Seeds.Save(Sample(), new XisfWriteOptions { Signing = new XisfSigningOptions(rsa) { RootId = "a:b" } }));
        RefusedOption(() => Seeds.Save(Sample(), new XisfWriteOptions { Signing = new XisfSigningOptions(rsa) { RootId = "" } }));
        using var brainpool = ECDsa.Create(ECCurve.NamedCurves.brainpoolP256r1);
        RefusedOption(() => Seeds.Save(Sample(), new XisfWriteOptions { Signing = new XisfSigningOptions(brainpool) }));
        if (!OperatingSystem.IsMacOS())
        {
            using var dsa = DSA.Create(2048);
            RefusedOption(() => Seeds.Save(Sample(), new XisfWriteOptions { Signing = new XisfSigningOptions(dsa) }));
        }
        var disposed = RSA.Create(2048);
        var unusable = new XisfSigningOptions(disposed);
        disposed.Dispose();
        RefusedOption(() => Seeds.Save(Sample(), new XisfWriteOptions { Signing = unusable }));
        Assert.Throws<ArgumentNullException>(() => new XisfSigningOptions((AsymmetricAlgorithm)null!));
    }

    [Fact]
    public void A_block_whose_checksum_cannot_be_written_cannot_be_signed()
    {
        // An unknown element pointing to an external block: the library cannot compute its checksum. A monolithic file cannot hold it
        // (section 10.2): the unit is distributed.
        using var read = Raw.Read(Raw.File("<External location=\"url(http://example.com/data.bin)\"/>"));
        using var rsa = RSA.Create(2048);
        using var folder = new TempFolder();
        var e = Assert.Throws<InvalidOperationException>(() =>
            read.SaveDistributed(Path.Combine(folder.Path, "unit.xish"), new XisfWriteOptions { Signing = new XisfSigningOptions(rsa) }));
        Assert.Contains("checksum", e.Message);
    }

    internal static X509Certificate2 MakeCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=Writer test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12, "x"), "x", X509KeyStorageFlags.Exportable);
    }
}

/// <summary>Issue #17: signing cases found by the review.</summary>
public class SignatureWritingReviewTests
{
    [Fact]
    public void A_block_with_a_SHA1_checksum_cannot_be_signed()
    {
        using var read = Raw.Read(Raw.File("<External location=\"url(http://example.com/data.bin)\" checksum=\"sha-1:0000000000000000000000000000000000000000\"/>"));
        using var rsa = RSA.Create(2048);
        using var folder = new TempFolder();
        var e = Assert.Throws<InvalidOperationException>(() =>
            read.SaveDistributed(Path.Combine(folder.Path, "unit.xish"), new XisfWriteOptions { Signing = new XisfSigningOptions(rsa) }));
        Assert.Contains("SHA-1", e.Message);
    }

    [Fact]
    public void A_certificate_signs_several_saves()
    {
        using var certificate = SignatureWritingTests.MakeCertificate();
        var signing = new XisfSigningOptions(certificate);
        Assert.Null(signing.PrivateKey);
        for (int i = 0; i < 3; i++)
        {
            var file = new XisfFile();
            file.Properties.Set("I", i);
            using var read = Raw.Read(Seeds.Save(file, new XisfWriteOptions { Signing = signing }));
            Assert.Equal(XisfSignatureStatus.Valid, read.VerifySignature(new XisfSignatureVerificationOptions { TrustValidator = s => s.Certificate!.Thumbprint == certificate.Thumbprint }).Status);
        }
        using var publicOnly = X509CertificateLoader.LoadCertificate(certificate.RawData);
        Assert.Throws<ArgumentException>(() => new XisfSigningOptions(publicOnly));
    }

    [Fact]
    public void A_distributed_unit_is_signed_and_its_external_blocks_protected()
    {
        using var folder = new TempFolder();
        string header = folder.File("signed.xish");
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var file = new XisfFile();
        file.Images.Add(XisfImage.Create<ushort>(new ushort[100 * 100], 100, 100));
        file.SaveDistributed(header, new XisfWriteOptions { Signing = new XisfSigningOptions(key) });
        using var read = XisfFile.Open(header, new XisfReadOptions
        {
            RequireValidSignature = true,
            SignatureVerification = new XisfSignatureVerificationOptions { PublicKey = key },
        });
        Assert.Contains("checksum=\"sha-256:", File.ReadAllText(header));
        Assert.Equal(10000, read.Images[0].ReadPixels<ushort>().Length);
    }
}
