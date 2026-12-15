using System.Security.Cryptography;

namespace Eleris.XisfNet.Signatures;

/// <summary>The kind of key a signature method needs.</summary>
internal enum KeyKind
{
    Rsa,
    Ecdsa,
    Dsa,
}

/// <summary>The algorithm identifiers of XML signatures that the library implements, and nothing else.</summary>
internal static class SignatureAlgorithms
{
    public const string DsigNamespace = "http://www.w3.org/2000/09/xmldsig#";
    public const string Dsig11Namespace = "http://www.w3.org/2009/xmldsig11#";
    public const string ExcC14NNamespace = "http://www.w3.org/2001/10/xml-exc-c14n#";

    public const string C14N10 = "http://www.w3.org/TR/2001/REC-xml-c14n-20010315";
    public const string C14N10WithComments = "http://www.w3.org/TR/2001/REC-xml-c14n-20010315#WithComments";
    public const string C14N11 = "http://www.w3.org/2006/12/xml-c14n11";
    public const string C14N11WithComments = "http://www.w3.org/2006/12/xml-c14n11#WithComments";
    public const string ExcC14N = "http://www.w3.org/2001/10/xml-exc-c14n#";
    public const string ExcC14NWithComments = "http://www.w3.org/2001/10/xml-exc-c14n#WithComments";
    public const string Enveloped = "http://www.w3.org/2000/09/xmldsig#enveloped-signature";

    public const string Sha1 = "http://www.w3.org/2000/09/xmldsig#sha1";
    public const string Sha256 = "http://www.w3.org/2001/04/xmlenc#sha256";
    public const string Sha384 = "http://www.w3.org/2001/04/xmldsig-more#sha384";
    public const string Sha512 = "http://www.w3.org/2001/04/xmlenc#sha512";

    public const string RsaSha1 = "http://www.w3.org/2000/09/xmldsig#rsa-sha1";
    public const string RsaSha256 = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256";
    public const string RsaSha384 = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha384";
    public const string RsaSha512 = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha512";
    public const string EcdsaSha1 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha1";
    public const string EcdsaSha256 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256";
    public const string EcdsaSha384 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha384";
    public const string EcdsaSha512 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha512";
    public const string DsaSha1 = "http://www.w3.org/2000/09/xmldsig#dsa-sha1";
    public const string DsaSha256 = "http://www.w3.org/2009/xmldsig11#dsa-sha256";

    /// <summary>Whether an element is the <c>Signature</c> element of an XML signature.</summary>
    public static bool IsSignature(System.Xml.Linq.XElement element) => element.Name.LocalName == "Signature" && element.Name.NamespaceName == DsigNamespace;

    /// <summary>A canonicalization method, or false for one the library does not implement.</summary>
    public static bool TryCanonicalization(string uri, out CanonicalMethod method, out bool withComments)
    {
        (method, withComments) = (CanonicalMethod.Inclusive10, false);
        switch (uri)
        {
            case C14N10: return true;
            case C14N10WithComments: withComments = true; return true;
            case C14N11: method = CanonicalMethod.Inclusive11; return true;
            case C14N11WithComments: (method, withComments) = (CanonicalMethod.Inclusive11, true); return true;
            case ExcC14N: method = CanonicalMethod.Exclusive; return true;
            case ExcC14NWithComments: (method, withComments) = (CanonicalMethod.Exclusive, true); return true;
            default: return false;
        }
    }

    /// <summary>A digest method, or false for one the library does not implement.</summary>
    public static bool TryDigest(string uri, out HashAlgorithmName hash)
    {
        hash = uri switch
        {
            Sha1 => HashAlgorithmName.SHA1,
            Sha256 => HashAlgorithmName.SHA256,
            Sha384 => HashAlgorithmName.SHA384,
            Sha512 => HashAlgorithmName.SHA512,
            _ => default,
        };
        return hash.Name is not null;
    }

    /// <summary>A signature method, or false for one the library does not implement (HMAC, RSA-PSS, other curves of identifiers).</summary>
    public static bool TrySignature(string uri, out KeyKind kind, out HashAlgorithmName hash)
    {
        (kind, hash) = uri switch
        {
            RsaSha1 => (KeyKind.Rsa, HashAlgorithmName.SHA1),
            RsaSha256 => (KeyKind.Rsa, HashAlgorithmName.SHA256),
            RsaSha384 => (KeyKind.Rsa, HashAlgorithmName.SHA384),
            RsaSha512 => (KeyKind.Rsa, HashAlgorithmName.SHA512),
            EcdsaSha1 => (KeyKind.Ecdsa, HashAlgorithmName.SHA1),
            EcdsaSha256 => (KeyKind.Ecdsa, HashAlgorithmName.SHA256),
            EcdsaSha384 => (KeyKind.Ecdsa, HashAlgorithmName.SHA384),
            EcdsaSha512 => (KeyKind.Ecdsa, HashAlgorithmName.SHA512),
            DsaSha1 => (KeyKind.Dsa, HashAlgorithmName.SHA1),
            DsaSha256 => (KeyKind.Dsa, HashAlgorithmName.SHA256),
            _ => (default, default(HashAlgorithmName)),
        };
        return hash.Name is not null;
    }

    public static string DigestUri(HashAlgorithmName hash) =>
        hash == HashAlgorithmName.SHA256 ? Sha256
        : hash == HashAlgorithmName.SHA384 ? Sha384
        : hash == HashAlgorithmName.SHA512 ? Sha512
        : throw new ArgumentOutOfRangeException(nameof(hash));

    public static string SignatureUri(KeyKind kind, HashAlgorithmName hash) => (kind, hash.Name) switch
    {
        (KeyKind.Rsa, "SHA256") => RsaSha256,
        (KeyKind.Rsa, "SHA384") => RsaSha384,
        (KeyKind.Rsa, "SHA512") => RsaSha512,
        (KeyKind.Ecdsa, "SHA256") => EcdsaSha256,
        (KeyKind.Ecdsa, "SHA384") => EcdsaSha384,
        (KeyKind.Ecdsa, "SHA512") => EcdsaSha512,
        _ => throw new ArgumentOutOfRangeException(nameof(hash)),
    };

    /// <summary>The object identifiers of the named curves that ECKeyValue can name, and their curves.</summary>
    public static bool TryCurve(string uri, out ECCurve curve)
    {
        curve = uri switch
        {
            "urn:oid:1.2.840.10045.3.1.7" => ECCurve.NamedCurves.nistP256,
            "urn:oid:1.3.132.0.34" => ECCurve.NamedCurves.nistP384,
            "urn:oid:1.3.132.0.35" => ECCurve.NamedCurves.nistP521,
            _ => default,
        };
        return curve.Oid is not null;
    }

    /// <summary>The URI of a named curve, P-256, P-384 or P-521, whether the system names it by object identifier or by friendly name.</summary>
    public static string CurveUri(ECCurve curve)
    {
        string? oid = curve.IsNamed ? curve.Oid?.Value : null;
        oid ??= curve.IsNamed ? curve.Oid?.FriendlyName switch
        {
            "nistP256" or "ECDSA_P256" or "secp256r1" => "1.2.840.10045.3.1.7",
            "nistP384" or "ECDSA_P384" or "secp384r1" => "1.3.132.0.34",
            "nistP521" or "ECDSA_P521" or "secp521r1" => "1.3.132.0.35",
            _ => null,
        } : null;
        return oid is "1.2.840.10045.3.1.7" or "1.3.132.0.34" or "1.3.132.0.35"
            ? "urn:oid:" + oid
            : throw new ArgumentException("Only the curves P-256, P-384 and P-521 can sign an XISF header.");
    }
}
