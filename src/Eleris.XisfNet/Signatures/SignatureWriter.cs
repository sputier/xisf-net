using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using static Eleris.XisfNet.Signatures.SignatureAlgorithms;

namespace Eleris.XisfNet.Signatures;

/// <summary>
/// Signs a header as XISF 1.0 specifies (section 9.5): a detached <c>Signature</c> element after the root element, whose single
/// reference points to the root element by its id, without transforms (so canonicalized with Canonical XML 1.0, which for a root element
/// gives the same bytes as 1.1).
/// </summary>
internal static class SignatureWriter
{
    private static readonly XNamespace Ds = DsigNamespace;
    private static readonly XNamespace Ds11 = Dsig11Namespace;

    /// <summary>
    /// Checks a signing key before anything is written. The errors are <see cref="ArgumentException"/>s that name
    /// <paramref name="parameterName"/>, the parameter of the public method that received the options.
    /// </summary>
    public static void Validate(XisfSigningOptions signing, string parameterName)
    {
        try
        {
            ValidateCore(signing, parameterName);
        }
        catch (Exception e) when (e is CryptographicException or ObjectDisposedException)
        {
            // A key that cannot be used (disposed, or refused by the platform) is a mistake of the options, as the other checks.
            throw new ArgumentException($"The signing key cannot be used: {e.Message}", parameterName, e);
        }
    }

    private static void ValidateCore(XisfSigningOptions signing, string parameterName)
    {
        var hash = signing.HashAlgorithm;
        if (hash != HashAlgorithmName.SHA256 && hash != HashAlgorithmName.SHA384 && hash != HashAlgorithmName.SHA512)
            throw new ArgumentException("The hash algorithm of a signature must be SHA-256, SHA-384 or SHA-512.", parameterName);
        if (string.IsNullOrEmpty(signing.RootId) || !IsNcName(signing.RootId))
            throw new ArgumentException("The root id of a signature must be an XML name without a colon.", parameterName);
        AsymmetricAlgorithm key;
        bool owned;
        try
        {
            key = signing.AcquireKey(out owned);
        }
        catch (ArgumentException e)
        {
            throw new ArgumentException(e.Message, parameterName, e);
        }
        try
        {
            switch (key)
            {
                case RSA rsa when rsa.KeySize < 2048:
                    throw new ArgumentException("An RSA signing key must have at least 2048 bits.", parameterName);
                case RSA usable:
                    // Exporting the public part fails now, rather than at the signing, for a key that cannot be used (disposed).
                    _ = usable.ExportParameters(false);
                    break;
                case ECDsa ecdsa:
                    try
                    {
                        _ = CurveUri(ecdsa.ExportParameters(false).Curve);
                    }
                    catch (ArgumentException e)
                    {
                        throw new ArgumentException(e.Message, parameterName, e);
                    }
                    break;
                default:
                    throw new ArgumentException("The signing key must be an RSA or ECDSA key.", parameterName);
            }
        }
        finally
        {
            if (owned) key.Dispose();
        }
    }

    private static bool IsNcName(string name)
    {
        try
        {
            return XmlConvert.VerifyNCName(name) == name;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    /// <summary>The bytes of the <c>Signature</c> element for a header, to write right after it.</summary>
    public static byte[] Sign(byte[] header, XisfSigningOptions signing)
    {
        var document = SigDocument.Parse(header, int.MaxValue);
        if (SignedBlocks.FindUnprotected(document.Root, allowSha1: false) is { } unprotected)
            throw new InvalidOperationException(unprotected.Message + (unprotected.Weak ? " A signed file needs SHA-256 or stronger." : ""));

        using var hasher = IncrementalHash.CreateHash(signing.HashAlgorithm);
        Canonicalizer.Element(document.Root, CanonicalMethod.Inclusive10, false, null, null, chunk => hasher.AppendData(chunk));
        byte[] digest = hasher.GetHashAndReset();

        var key = signing.AcquireKey(out bool owned);
        try
        {
            return Sign(digest, signing, key);
        }
        finally
        {
            if (owned) key.Dispose();
        }
    }

    private static byte[] Sign(byte[] digest, XisfSigningOptions signing, AsymmetricAlgorithm key)
    {
        var kind = key is RSA ? KeyKind.Rsa : KeyKind.Ecdsa;
        var signatureValue = new XElement(Ds + "SignatureValue");
        var signature = new XElement(Ds + "Signature",
            new XElement(Ds + "SignedInfo",
                new XElement(Ds + "CanonicalizationMethod", new XAttribute("Algorithm", signing.UseCanonicalXml10 ? C14N10 : C14N11)),
                new XElement(Ds + "SignatureMethod", new XAttribute("Algorithm", SignatureUri(kind, signing.HashAlgorithm))),
                new XElement(Ds + "Reference", new XAttribute("URI", "#" + signing.RootId),
                    new XElement(Ds + "DigestMethod", new XAttribute("Algorithm", DigestUri(signing.HashAlgorithm))),
                    new XElement(Ds + "DigestValue", Convert.ToBase64String(digest)))),
            signatureValue,
            KeyInfo(signing, key));

        // SignedInfo is signed as a verifier will see it: parsed from the bytes written, then canonicalized.
        var parsed = SigDocument.Parse(Serialize(signature), int.MaxValue);
        var signedInfo = parsed.Root.Elements().First();
        byte[] data = Canonicalizer.ElementToArray(signedInfo, signing.UseCanonicalXml10 ? CanonicalMethod.Inclusive10 : CanonicalMethod.Inclusive11, false, null);
        byte[] value = key is RSA rsa
            ? rsa.SignData(data, signing.HashAlgorithm, RSASignaturePadding.Pkcs1)
            : ((ECDsa)key).SignData(data, signing.HashAlgorithm, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        signatureValue.Value = Convert.ToBase64String(value);
        return Serialize(signature);
    }

    private static XElement KeyInfo(XisfSigningOptions signing, AsymmetricAlgorithm key)
    {
        if (signing.Certificate is { } certificate)
            return new XElement(Ds + "KeyInfo", new XElement(Ds + "X509Data", new XElement(Ds + "X509Certificate", Convert.ToBase64String(certificate.RawData))));
        if (key is RSA rsa)
        {
            var p = rsa.ExportParameters(false);
            return new XElement(Ds + "KeyInfo", new XElement(Ds + "KeyValue", new XElement(Ds + "RSAKeyValue",
                new XElement(Ds + "Modulus", Convert.ToBase64String(p.Modulus!)),
                new XElement(Ds + "Exponent", Convert.ToBase64String(p.Exponent!)))));
        }
        var ec = ((ECDsa)key).ExportParameters(false);
        byte[] point = [4, .. ec.Q.X!, .. ec.Q.Y!];
        return new XElement(Ds + "KeyInfo", new XElement(Ds + "KeyValue", new XElement(Ds11 + "ECKeyValue",
            new XAttribute(XNamespace.Xmlns + "dsig11", Dsig11Namespace),
            new XElement(Ds11 + "NamedCurve", new XAttribute("URI", CurveUri(ec.Curve))),
            new XElement(Ds11 + "PublicKey", Convert.ToBase64String(point)))));
    }

    private static byte[] Serialize(XElement element)
    {
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = false,
            OmitXmlDeclaration = true,
            ConformanceLevel = ConformanceLevel.Fragment,
            NewLineHandling = NewLineHandling.Entitize,
        };
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, settings))
            element.WriteTo(writer);
        return stream.ToArray();
    }
}
