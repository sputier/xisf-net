using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests.Signatures;

/// <summary>Issue #17: detection and verification of the XML signature of a header.</summary>
public class SignatureVerificationTests
{
    private static string Vector(string name) => Path.Combine(AppContext.BaseDirectory, "TestData", "signatures", name);

    private static readonly XisfSignatureVerificationOptions TrustAll = new() { TrustValidator = _ => true };
    private static readonly XisfSignatureVerificationOptions TrustAllSha1 = new() { TrustValidator = _ => true, AllowSha1 = true, MinKeySize = 1024 };

    // ---- Vectors made by System.Security.Cryptography.Xml (see TestData/signatures/README.md) ----

    [Theory]
    [InlineData("detached-rsa-sha256.xisf", "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256")]
    [InlineData("detached-rsa-sha384.xisf", "http://www.w3.org/2001/04/xmldsig-more#rsa-sha384")]
    [InlineData("detached-rsa-sha512.xisf", "http://www.w3.org/2001/04/xmldsig-more#rsa-sha512")]
    [InlineData("detached-ecdsa-sha256.xisf", "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256")]
    [InlineData("detached-ecdsa-sha384.xisf", "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha384")]
    [InlineData("detached-rsa-sha256-exc-c14n.xisf", "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256")]
    [InlineData("enveloped-rsa-sha256.xisf", "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256")]
    public void Signatures_of_another_implementation_are_valid_with_a_trusted_key(string name, string method)
    {
        using var file = XisfFile.Read(Vector(name));
        Assert.NotNull(file.Signature);
        Assert.Equal(method, file.Signature.SignatureMethod);
        Assert.Null(file.Signature.StructureError);
        Assert.True(file.Signature.HasKeyValue);

        var result = file.VerifySignature(TrustAll);
        Assert.Equal(XisfSignatureStatus.Valid, result.Status);
        Assert.True(result.IsValid);
        Assert.Equal(XisfSignatureFailure.None, result.Failure);
        Assert.Equal(XisfSignatureKeySource.KeyValue, result.KeySource);
    }

    [Theory]
    [InlineData("detached-rsa-sha1.xisf")]
    [InlineData("detached-dsa-sha1.xisf")]
    public void SHA1_is_verified_only_when_allowed(string name)
    {
        using var file = XisfFile.Read(Vector(name));
        var refused = file.VerifySignature(TrustAll);
        Assert.Equal(XisfSignatureStatus.CannotVerify, refused.Status);
        Assert.Equal(XisfSignatureFailure.WeakAlgorithm, refused.Failure);

        Assert.Equal(XisfSignatureStatus.Valid, file.VerifySignature(TrustAllSha1).Status);
    }

    [Fact]
    public void The_detached_form_of_the_specification_is_detected()
    {
        using var file = XisfFile.Read(Vector("detached-rsa-sha1.xisf"));
        var signature = file.Signature!;
        Assert.Equal(XisfSignaturePlacement.Detached, signature.Placement);
        Assert.Equal("http://www.w3.org/TR/2001/REC-xml-c14n-20010315", signature.CanonicalizationMethod);
        var reference = Assert.Single(signature.References);
        Assert.Equal("#XISFRootElement", reference.Uri);
        Assert.Equal("http://www.w3.org/2000/09/xmldsig#sha1", reference.DigestMethod);
        Assert.Empty(reference.Transforms);
        Assert.Equal("Signature", signature.GetElement().Name.LocalName);
        Assert.Equal(0, signature.CertificateCount);
        // The signature is not an unknown element of the file, and the header document holds the root element only.
        Assert.Empty(file.UnknownElements);
        Assert.Equal("xisf", file.HeaderDocument!.Root!.Name.LocalName);
        Assert.Equal(3, file.Properties.Count);
    }

    [Fact]
    public void An_enveloped_signature_is_detected_and_not_kept_as_an_unknown_element()
    {
        using var file = XisfFile.Read(Vector("enveloped-rsa-sha256.xisf"));
        Assert.Equal(XisfSignaturePlacement.Enveloped, file.Signature!.Placement);
        Assert.Equal(["http://www.w3.org/2000/09/xmldsig#enveloped-signature"], file.Signature.References[0].Transforms);
        Assert.Empty(file.UnknownElements);

        // Saved again without signing: the signature of the header read is not written back.
        using var saved = Raw.RoundTrip(file);
        Assert.Null(saved.Signature);
        Assert.DoesNotContain("Signature", Raw.HeaderOf(Seeds.Save(file)));
    }

    [Fact]
    public void Without_a_key_or_a_trust_validator_a_correct_signature_is_only_untrusted()
    {
        using var file = XisfFile.Read(Vector("detached-rsa-sha256.xisf"));
        var result = file.VerifySignature();
        Assert.Equal(XisfSignatureStatus.Untrusted, result.Status);
        Assert.False(result.IsValid);
        Assert.Equal(XisfSignatureFailure.UntrustedKey, result.Failure);

        var refused = file.VerifySignature(new XisfSignatureVerificationOptions { TrustValidator = _ => false });
        Assert.Equal(XisfSignatureStatus.Untrusted, refused.Status);
    }

    [Fact]
    public void A_certificate_is_given_to_the_trust_validator_and_to_the_caller()
    {
        using var file = XisfFile.Read(Vector("library-certificate-rsa-sha256.xisf"));
        Assert.Equal(1, file.Signature!.CertificateCount);
        Assert.False(file.Signature.HasKeyValue);
        using (var certificates = new DisposableCertificates(file.Signature.GetCertificates()))
            Assert.Equal("CN=XISF test signer", Assert.Single(certificates.Items).Subject);

        string? seen = null;
        var result = file.VerifySignature(new XisfSignatureVerificationOptions
        {
            TrustValidator = signer =>
            {
                seen = signer.Certificate?.Subject;
                Assert.Single(signer.Certificates);
                // Issue #43: a read-only list, not a mutable collection the validator could change.
                Assert.True(((ICollection<X509Certificate2>)signer.Certificates).IsReadOnly);
                Assert.IsAssignableFrom<RSA>(signer.PublicKey);
                return true;
            },
        });
        Assert.Equal(XisfSignatureStatus.Valid, result.Status);
        Assert.Equal(XisfSignatureKeySource.Certificate, result.KeySource);
        Assert.Equal("CN=XISF test signer", seen);
        using var signerCertificate = result.GetSignerCertificate()!;
        Assert.Equal("CN=XISF test signer", signerCertificate.Subject);
        Assert.NotSame(signerCertificate, result.GetSignerCertificate());
    }

    [Fact]
    public void A_key_given_by_the_caller_makes_a_signature_valid_and_a_wrong_one_invalid()
    {
        using var file = XisfFile.Read(Vector("library-certificate-rsa-sha256.xisf"));
        using var certificates = new DisposableCertificates(file.Signature!.GetCertificates());
        using var key = certificates.Items[0].GetRSAPublicKey()!;
        var result = file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = key });
        Assert.Equal(XisfSignatureStatus.Valid, result.Status);
        Assert.Equal(XisfSignatureKeySource.Caller, result.KeySource);

        using var other = RSA.Create(2048);
        var wrong = file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = other });
        Assert.Equal(XisfSignatureStatus.Invalid, wrong.Status);
        Assert.Equal(XisfSignatureFailure.SignatureMismatch, wrong.Failure);

        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var kind = file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = ecdsa });
        Assert.Equal(XisfSignatureStatus.CannotVerify, kind.Status);
        Assert.Equal(XisfSignatureFailure.NoKey, kind.Failure);
    }

    // ---- Tampering ----

    private static byte[] Replace(byte[] bytes, string from, string to)
    {
        Assert.Equal(from.Length, to.Length);
        byte[] f = Encoding.UTF8.GetBytes(from), t = Encoding.UTF8.GetBytes(to);
        int at = bytes.AsSpan().IndexOf(f);
        Assert.True(at >= 0, $"'{from}' not found");
        byte[] copy = (byte[])bytes.Clone();
        t.CopyTo(copy, at);
        return copy;
    }

    [Theory]
    [InlineData("detached-rsa-sha256.xisf")]
    [InlineData("detached-ecdsa-sha256.xisf")]
    [InlineData("enveloped-rsa-sha256.xisf")]
    public void A_changed_header_is_invalid(string name)
    {
        byte[] bytes = Replace(File.ReadAllBytes(Vector(name)), "SigWork", "SigWorm");
        using var file = Raw.Read(bytes);
        var result = file.VerifySignature(TrustAll);
        Assert.Equal(XisfSignatureStatus.Invalid, result.Status);
        Assert.Equal(XisfSignatureFailure.DigestMismatch, result.Failure);
    }

    [Fact]
    public void A_changed_comment_inside_the_root_element_does_not_matter_but_whitespace_does()
    {
        byte[] original = File.ReadAllBytes(Vector("detached-rsa-sha256.xisf"));
        using (var file = Raw.Read(Replace(original, "not signed", "NOT SIGNED")))
            Assert.Equal(XisfSignatureStatus.Valid, file.VerifySignature(TrustAll).Status);
        using (var file = Raw.Read(Replace(original, "\n  <Property id=\"Raw\"", " \n <Property id=\"Raw\"")))
            Assert.Equal(XisfSignatureFailure.DigestMismatch, file.VerifySignature(TrustAll).Failure);
    }

    [Fact]
    public void A_changed_signature_value_is_invalid()
    {
        byte[] bytes = File.ReadAllBytes(Vector("detached-rsa-sha256.xisf"));
        string header = Raw.HeaderOf(bytes);
        int start = header.IndexOf("<SignatureValue>", StringComparison.Ordinal) + "<SignatureValue>".Length;
        char c = header[start + 5];
        string changed = header[..(start + 5)] + (c == 'A' ? 'B' : 'A') + header[(start + 6)..];
        using var file = Raw.Read(Seeds.Monolithic(changed));
        var result = file.VerifySignature(TrustAll);
        Assert.Equal(XisfSignatureStatus.Invalid, result.Status);
        Assert.Equal(XisfSignatureFailure.SignatureMismatch, result.Failure);
    }

    [Fact]
    public void A_changed_SignedInfo_is_invalid()
    {
        string header = Raw.HeaderOf(File.ReadAllBytes(Vector("detached-rsa-sha256.xisf")));
        string spaced = header.Replace("<Reference URI=\"#XISFRootElement\">", "<Reference  URI = '#XISFRootElement' >");
        using (var file = Raw.Read(Seeds.Monolithic(spaced)))
            Assert.Equal(XisfSignatureStatus.Valid, file.VerifySignature(TrustAll).Status); // insignificant: canonicalized away

        using var changed = Raw.Read(Seeds.Monolithic(header.Replace("<Reference URI=\"#XISFRootElement\">", "<Reference URI=\"#XISFRootElement\" Type=\"x\">")));
        Assert.Equal(XisfSignatureFailure.SignatureMismatch, changed.VerifySignature(TrustAll).Failure);
    }

    // ---- Unsigned files and the read option ----

    [Fact]
    public void An_unsigned_file_says_so()
    {
        using var file = Raw.Read(Raw.File("<Property id=\"A\" type=\"Int32\" value=\"1\"/>"));
        Assert.Null(file.Signature);
        var result = file.VerifySignature();
        Assert.Equal(XisfSignatureStatus.NotSigned, result.Status);
        Assert.Equal(XisfSignatureFailure.NotSigned, result.Failure);
        Assert.Equal(XisfSignatureStatus.NotSigned, new XisfFile().VerifySignature().Status);
    }

    [Fact]
    public void RequireValidSignature_refuses_unsigned_untrusted_and_invalid_files()
    {
        var unsigned = Raw.File("<Property id=\"A\" type=\"Int32\" value=\"1\"/>");
        var e = Assert.Throws<XisfSignatureException>(() => Raw.Read(unsigned, new XisfReadOptions { RequireValidSignature = true }));
        Assert.Equal(XisfSignatureStatus.NotSigned, e.Result.Status);

        byte[] signed = File.ReadAllBytes(Vector("detached-rsa-sha256.xisf"));
        Assert.Equal(XisfSignatureStatus.Untrusted,
            Assert.Throws<XisfSignatureException>(() => Raw.Read(signed, new XisfReadOptions { RequireValidSignature = true })).Result.Status);
        using (var ok = Raw.Read(signed, new XisfReadOptions { RequireValidSignature = true, SignatureVerification = TrustAll }))
            Assert.NotNull(ok.Signature);
        Assert.Throws<XisfSignatureException>(() => XisfFile.Open(new MemoryStream(Replace(signed, "SigWork", "SigWorm")),
            new XisfReadOptions { RequireValidSignature = true, SignatureVerification = TrustAll }));
    }

    [Fact]
    public void RequireValidSignature_needs_checksums_verified()
    {
        Assert.Throws<ArgumentException>(() => Raw.Read(Raw.File(""), new XisfReadOptions { VerifyChecksums = false, RequireValidSignature = true }));

        using var file = Raw.Read(File.ReadAllBytes(Vector("detached-rsa-sha256.xisf")), new XisfReadOptions { VerifyChecksums = false });
        var result = file.VerifySignature(TrustAll);
        Assert.Equal(XisfSignatureStatus.CannotVerify, result.Status);
        Assert.Equal(XisfSignatureFailure.ChecksumsNotVerified, result.Failure);
    }

    [Fact]
    public void A_header_signed_by_hand_verifies()
    {
        string header = TestSigner.Header(TestSigner.Root("<Property id=\"A\" type=\"String\">x</Property>"));
        var result = TestSigner.Verify(header);
        Assert.Equal(XisfSignatureStatus.Valid, result.Status);
    }

    private sealed class DisposableCertificates(X509Certificate2Collection items) : IDisposable
    {
        public X509Certificate2Collection Items => items;

        public void Dispose()
        {
            foreach (var c in items) c.Dispose();
        }
    }
}
