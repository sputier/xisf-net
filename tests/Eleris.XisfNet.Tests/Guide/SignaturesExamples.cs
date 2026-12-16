using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Eleris.XisfNet.Tests;

/// <summary>The examples of docs/signatures.md (see <see cref="Guide"/>).</summary>
public class SignaturesExamples
{
    /// <summary>A root certificate authority and a certificate it issued, with its private key, as a publisher of files would have.</summary>
    private sealed class Publisher : IDisposable
    {
        public X509Certificate2 Root { get; }
        public X509Certificate2 Certificate { get; }
        public RSA PublicKey { get; }

        public Publisher()
        {
            using var rootKey = RSA.Create(2048);
            var rootRequest = new CertificateRequest("CN=Observatory Root", rootKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
            Root = rootRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));

            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=Observatory Pipeline", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var issued = request.Create(Root, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddMonths(6), [1, 2, 3, 4]);
            Certificate = issued.CopyWithPrivateKey(key);
            PublicKey = Certificate.GetRSAPublicKey()!;
        }

        public void Sign(string path)
        {
            var file = GuideFiles.InMemory();
            file.Save(path, new XisfWriteOptions { Signing = new XisfSigningOptions(Certificate) });
        }

        public void Dispose()
        {
            PublicKey.Dispose();
            Certificate.Dispose();
            Root.Dispose();
        }
    }

    [Fact]
    public void Detect_a_signature()
    {
        using var folder = new TempFolder();
        string path = folder.File("signed.xisf");
        using var publisher = new Publisher();
        publisher.Sign(path);
        var output = new List<object?>();

        // example: sig-detect
        using var file = XisfFile.Open(path);
        if (file.Signature is { } signature)
        {
            output.Add(signature.Placement);              // Detached (the form of XISF) or Enveloped
            output.Add(signature.SignatureMethod);        // http://www.w3.org/2001/04/xmldsig-more#rsa-sha256
            output.Add(signature.References[0].Uri);      // #XISFRootElement
            foreach (var certificate in signature.GetCertificates())   // new objects, yours to dispose
                using (certificate) output.Add(certificate.Subject);
            if (signature.StructureError is { } error) output.Add(error);   // not the structure of an XML signature
        }
        // /example

        Guide.Check("sig-detect", ("\"signed.xisf\"", "path"));
        Assert.Equal([XisfSignaturePlacement.Detached, "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256", "#XISFRootElement", "CN=Observatory Pipeline"], output);
    }

    [Fact]
    public void Verify_with_the_key_of_the_publisher()
    {
        using var folder = new TempFolder();
        string path = folder.File("signed.xisf");
        using var publisher = new Publisher();
        publisher.Sign(path);
        using var file = XisfFile.Open(path);
        RSA publisherKey = publisher.PublicKey;
        var output = new List<string>();

        // example: sig-verify
        var result = file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = publisherKey });
        if (!result.IsValid)
            output.Add($"{result.Status} ({result.Failure}): {result.Message}");
        // /example

        Guide.Check("sig-verify");
        Assert.Empty(output);
        Assert.Equal(XisfSignatureStatus.Valid, result.Status);

        using var otherKey = RSA.Create(2048);
        publisherKey = otherKey;
        result = file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = publisherKey });
        Assert.False(result.IsValid);
        Assert.Equal(XisfSignatureStatus.Invalid, result.Status);
    }

    [Fact]
    public void Trust_a_certificate_chain()
    {
        using var folder = new TempFolder();
        string path = folder.File("signed.xisf");
        using var publisher = new Publisher();
        publisher.Sign(path);
        using var file = XisfFile.Open(path);
        X509Certificate2 myRoot = publisher.Root;

        // example: sig-trust
        var options = new XisfSignatureVerificationOptions
        {
            TrustValidator = signer =>
            {
                if (signer.Certificate is null) return false;
                using var chain = new X509Chain();
                chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                chain.ChainPolicy.CustomTrustStore.Add(myRoot);
                chain.ChainPolicy.ExtraStore.AddRange(signer.Certificates.ToArray());
                chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                return chain.Build(signer.Certificate);
            },
        };
        // /example

        Guide.Check("sig-trust");
        Assert.Equal(XisfSignatureStatus.Valid, file.VerifySignature(options).Status);
        Assert.Equal(XisfSignatureStatus.Untrusted, file.VerifySignature().Status);

        using var otherPublisher = new Publisher();
        myRoot = otherPublisher.Root;
        Assert.Equal(XisfSignatureStatus.Untrusted, file.VerifySignature(options).Status);
    }

    [Fact]
    public void Require_a_valid_signature()
    {
        using var folder = new TempFolder();
        string path = folder.File("signed.xisf"), unsigned = folder.File("unsigned.xisf");
        using var publisher = new Publisher();
        publisher.Sign(path);
        GuideFiles.Rgb(unsigned);
        RSA publisherKey = publisher.PublicKey;

        // example: sig-require
        var read = new XisfReadOptions
        {
            RequireValidSignature = true,
            SignatureVerification = new XisfSignatureVerificationOptions { PublicKey = publisherKey },
        };
        using var file = XisfFile.Open(path, read);
        // /example

        Guide.Check("sig-require", ("\"signed.xisf\"", "path"));
        Assert.Single(file.Images);
        var refused = Assert.Throws<XisfSignatureException>(() => XisfFile.Open(unsigned, read));
        Assert.Equal(XisfSignatureStatus.NotSigned, refused.Result.Status);
    }

    [Fact]
    public void Sign_on_save()
    {
        using var folder = new TempFolder();
        string path = folder.File("signed.xisf");
        XisfFile file = GuideFiles.InMemory();

        // example: sig-sign
        using var key = RSA.Create(3072);
        file.Save(path, new XisfWriteOptions
        {
            Signing = new XisfSigningOptions(key),          // or new XisfSigningOptions(certificateWithPrivateKey)
        });
        // /example

        Guide.Check("sig-sign", ("\"signed.xisf\"", "path"));
        using var signed = XisfFile.Open(path);
        Assert.Equal(XisfSignatureStatus.Valid, signed.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = key }).Status);
        Assert.Contains("sha-256:", Raw.HeaderOf(File.ReadAllBytes(path)));
    }
}
