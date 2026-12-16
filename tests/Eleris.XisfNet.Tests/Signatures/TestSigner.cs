using System.Security.Cryptography;
using System.Text;
using Eleris.XisfNet.Signatures;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests.Signatures;

/// <summary>
/// Signs hand-written headers, with the canonicalizer of the library, so that the tests can build signatures that are correct
/// cryptographically but use what the verifier must refuse (a transform, a reference, a block without checksum...).
/// </summary>
internal static class TestSigner
{
    public const string Ds = "http://www.w3.org/2000/09/xmldsig#";
    public const string RootStart = $"<xisf version=\"1.0\" xmlns=\"{Raw.Ns}\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" id=\"XISFRootElement\">";

    public static readonly RSA Key = RSA.Create(2048);

    /// <summary>A root element with a body.</summary>
    public static string Root(string body) => RootStart + body + "</xisf>";

    /// <summary>The parts of a signature to write.</summary>
    public sealed record Spec
    {
        public string Uri { get; init; } = "#XISFRootElement";
        public string Transforms { get; init; } = "";
        public string DigestMethod { get; init; } = "http://www.w3.org/2001/04/xmlenc#sha256";
        public string Canonicalization { get; init; } = "http://www.w3.org/2006/12/xml-c14n11";
        public string SignatureMethod { get; init; } = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256";
        public string? KeyInfo { get; init; }

        /// <summary>How many times the reference is written.</summary>
        public int ReferenceCount { get; init; } = 1;

        /// <summary>The key that signs; <see cref="Key"/> when null.</summary>
        public RSA? Signer { get; init; }

        /// <summary>What is written between the root element and the signature.</summary>
        public string Between { get; init; } = "";

        /// <summary>The canonical method the digest is computed with; null computes nothing and writes a zero digest.</summary>
        public CanonicalMethod? DigestCanonical { get; init; } = CanonicalMethod.Inclusive10;
    }

    public static string RsaKeyInfo(RSA key)
    {
        var p = key.ExportParameters(false);
        return $"<KeyInfo><KeyValue><RSAKeyValue><Modulus>{Convert.ToBase64String(p.Modulus!)}</Modulus><Exponent>{Convert.ToBase64String(p.Exponent!)}</Exponent></RSAKeyValue></KeyValue></KeyInfo>";
    }

    /// <summary>A whole header: declaration, root element, then a detached signature of it.</summary>
    public static string Header(string root, Spec? spec = null)
    {
        spec ??= new Spec();
        string digest = Convert.ToBase64String(new byte[32]);
        if (spec.DigestCanonical is { } method)
        {
            var document = SigDocument.Parse(Encoding.UTF8.GetBytes(root), 1000);
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Canonicalizer.Element(document.Root, method, false, null, null, chunk => hasher.AppendData(chunk));
            digest = Convert.ToBase64String(hasher.GetHashAndReset());
        }
        string signedInfo = $"<SignedInfo><CanonicalizationMethod Algorithm=\"{spec.Canonicalization}\"/><SignatureMethod Algorithm=\"{spec.SignatureMethod}\"/>"
            + string.Concat(Enumerable.Repeat($"<Reference URI=\"{spec.Uri}\">{spec.Transforms}<DigestMethod Algorithm=\"{spec.DigestMethod}\"/><DigestValue>{digest}</DigestValue></Reference>", spec.ReferenceCount))
            + "</SignedInfo>";
        var signer = spec.Signer ?? Key;
        string value = Convert.ToBase64String(SignSignedInfo($"<Signature xmlns=\"{Ds}\">{signedInfo}</Signature>", signer));
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + root + spec.Between
            + $"<Signature xmlns=\"{Ds}\">{signedInfo}<SignatureValue>{value}</SignatureValue>{spec.KeyInfo ?? RsaKeyInfo(signer)}</Signature>";
    }

    /// <summary>Signs SignedInfo as the verifier canonicalizes it (Canonical XML 1.1 = 1.0 here, without comments).</summary>
    private static byte[] SignSignedInfo(string signature, RSA signer)
    {
        var parsed = SigDocument.Parse(Encoding.UTF8.GetBytes(signature), 100);
        byte[] data = Canonicalizer.ElementToArray(parsed.Root.Elements().First(), CanonicalMethod.Inclusive10, false, null);
        return signer.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    public static XisfFile Read(string header, XisfReadOptions? options = null) => Raw.Read(Seeds.Monolithic(header), options);

    public static XisfSignatureVerificationResult Verify(string header, XisfSignatureVerificationOptions? options = null)
    {
        using var file = Read(header);
        return file.VerifySignature(options ?? new XisfSignatureVerificationOptions { PublicKey = Key });
    }
}
