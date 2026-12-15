using System.Security.Cryptography;
using static Eleris.XisfNet.Signatures.SignatureAlgorithms;

namespace Eleris.XisfNet.Signatures;

/// <summary>A transform of a reference, with the InclusiveNamespaces prefix list of Exclusive XML Canonicalization.</summary>
internal sealed record SigTransform(string Algorithm, IReadOnlyList<string> InclusivePrefixes);

internal sealed record SigReference(string? Uri, IReadOnlyList<SigTransform> Transforms, string? DigestMethod, byte[]? DigestValue);

/// <summary>A public key given by a KeyValue element.</summary>
internal sealed record SigKeyValue(KeyKind Kind, RSAParameters Rsa, ECParameters Ec, DSAParameters Dsa);

/// <summary>
/// The parts of a <c>Signature</c> element (W3C XML Signature) that verification uses, read strictly: an element that does not have the
/// structure of the recommendation records why in <see cref="Error"/>, and is never verified.
/// </summary>
internal sealed class SignatureModel
{
    /// <summary>Bounds on what a hostile header can ask the verifier to do.</summary>
    public const int MaxReferences = 2, MaxTransforms = 4, MaxCertificates = 8, MaxKeyValues = 4, MaxInclusivePrefixes = 64;

    /// <summary>The largest RSA modulus (16384 bits) and public exponent (64 bits) accepted, which bound the work of a verification.</summary>
    public const int MaxRsaModulusBytes = 2048, MaxRsaExponentBytes = 8;

    /// <summary>The largest DSA prime accepted (3072 bits, the largest of FIPS 186).</summary>
    public const int MaxDsaPBytes = 384;

    private SignatureModel(SigElement element, bool enveloped)
    {
        Element = element;
        IsEnveloped = enveloped;
    }

    public SigElement Element { get; }
    public bool IsEnveloped { get; }
    public string? Error { get; private set; }
    public SigElement? SignedInfo { get; private set; }
    public string? CanonicalizationMethod { get; private set; }
    public IReadOnlyList<string> CanonicalizationPrefixes { get; private set; } = [];
    public string? SignatureMethod { get; private set; }
    public List<SigReference> References { get; } = [];
    public byte[]? SignatureValue { get; private set; }
    public List<byte[]> Certificates { get; } = [];
    public List<SigKeyValue> KeyValues { get; } = [];

    public static SignatureModel Read(SigElement element, bool enveloped)
    {
        var model = new SignatureModel(element, enveloped);
        try
        {
            model.ReadSignature();
        }
        catch (MalformedException e)
        {
            model.Error = e.Message;
        }
        return model;
    }

    /// <summary>A signature that cannot be verified for a reason found outside its element.</summary>
    public static SignatureModel Malformed(SigElement element, bool enveloped, string error) => new(element, enveloped) { Error = error };

    private sealed class MalformedException(string message) : Exception(message);

    private static MalformedException Malformed(string message) => new(message);

    private static List<SigElement> DsigChildren(SigElement parent)
    {
        var children = new List<SigElement>();
        foreach (var child in parent.Children)
        {
            if (child is SigText text && !string.IsNullOrWhiteSpace(text.Value))
                throw Malformed($"The {parent.LocalName} element holds text where only elements are expected.");
            if (child is SigElement e) children.Add(e);
        }
        return children;
    }

    private void ReadSignature()
    {
        var children = DsigChildren(Element);
        int i = 0;
        if (i >= children.Count || !children[i].Is(DsigNamespace, "SignedInfo")) throw Malformed("The Signature element does not start with SignedInfo.");
        ReadSignedInfo(children[i++]);
        if (i >= children.Count || !children[i].Is(DsigNamespace, "SignatureValue")) throw Malformed("SignedInfo is not followed by SignatureValue.");
        SignatureValue = Base64(children[i++], "SignatureValue");
        if (i < children.Count && children[i].Is(DsigNamespace, "KeyInfo")) ReadKeyInfo(children[i++]);
        for (; i < children.Count; i++)
            if (!children[i].Is(DsigNamespace, "Object"))
                throw Malformed($"The Signature element holds an unexpected {children[i].LocalName} element.");
    }

    private void ReadSignedInfo(SigElement signedInfo)
    {
        SignedInfo = signedInfo;
        var children = DsigChildren(signedInfo);
        if (children.Count < 3) throw Malformed("SignedInfo needs CanonicalizationMethod, SignatureMethod and at least one Reference.");
        if (!children[0].Is(DsigNamespace, "CanonicalizationMethod")) throw Malformed("SignedInfo does not start with CanonicalizationMethod.");
        CanonicalizationMethod = Algorithm(children[0]);
        CanonicalizationPrefixes = InclusivePrefixes(children[0]);
        if (!children[1].Is(DsigNamespace, "SignatureMethod")) throw Malformed("CanonicalizationMethod is not followed by SignatureMethod.");
        SignatureMethod = Algorithm(children[1]);
        foreach (var e in children.Skip(2))
        {
            if (!e.Is(DsigNamespace, "Reference")) throw Malformed($"SignedInfo holds an unexpected {e.LocalName} element.");
            if (References.Count == MaxReferences) throw Malformed($"SignedInfo has more than {MaxReferences} references.");
            References.Add(ReadReference(e));
        }
    }

    private static SigReference ReadReference(SigElement reference)
    {
        var children = DsigChildren(reference);
        int i = 0;
        var transforms = new List<SigTransform>();
        if (i < children.Count && children[i].Is(DsigNamespace, "Transforms"))
        {
            foreach (var t in DsigChildren(children[i++]))
            {
                if (!t.Is(DsigNamespace, "Transform")) throw Malformed($"Transforms holds an unexpected {t.LocalName} element.");
                if (transforms.Count == MaxTransforms) throw Malformed($"A reference has more than {MaxTransforms} transforms.");
                transforms.Add(new SigTransform(Algorithm(t), InclusivePrefixes(t)));
            }
        }
        if (i >= children.Count || !children[i].Is(DsigNamespace, "DigestMethod")) throw Malformed("A Reference has no DigestMethod.");
        string digestMethod = Algorithm(children[i++]);
        if (i >= children.Count || !children[i].Is(DsigNamespace, "DigestValue")) throw Malformed("A Reference has no DigestValue.");
        byte[] digest = Base64(children[i++], "DigestValue");
        if (i != children.Count) throw Malformed($"A Reference holds an unexpected {children[i].LocalName} element.");
        return new SigReference(reference.Attribute("URI"), transforms, digestMethod, digest);
    }

    private static string Algorithm(SigElement e) =>
        e.Attribute("Algorithm") is { Length: > 0 } a ? a : throw Malformed($"The {e.LocalName} element has no Algorithm attribute.");

    /// <summary>The PrefixList of an InclusiveNamespaces child (Exclusive XML Canonicalization), "" standing for #default.</summary>
    private static IReadOnlyList<string> InclusivePrefixes(SigElement e)
    {
        foreach (var child in e.Elements())
        {
            if (!child.Is(ExcC14NNamespace, "InclusiveNamespaces")) continue;
            var prefixes = (child.Attribute("PrefixList") ?? "")
                .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p == "#default" ? "" : p).Distinct(StringComparer.Ordinal).ToList();
            if (prefixes.Count > MaxInclusivePrefixes) throw Malformed($"An InclusiveNamespaces PrefixList names more than {MaxInclusivePrefixes} prefixes.");
            return prefixes;
        }
        return [];
    }

    private static byte[] Base64(SigElement e, string what)
    {
        if (e.Elements().Any()) throw Malformed($"{what} holds elements.");
        try
        {
            return Convert.FromBase64String(e.Text());
        }
        catch (FormatException)
        {
            throw Malformed($"{what} is not valid base64.");
        }
    }

    private void ReadKeyInfo(SigElement keyInfo)
    {
        foreach (var e in DsigChildren(keyInfo))
        {
            if (e.Is(DsigNamespace, "X509Data"))
            {
                foreach (var x in e.Elements())
                {
                    if (!x.Is(DsigNamespace, "X509Certificate")) continue;
                    if (Certificates.Count == MaxCertificates) throw Malformed($"KeyInfo holds more than {MaxCertificates} certificates.");
                    Certificates.Add(Base64(x, "X509Certificate"));
                }
            }
            else if (e.Is(DsigNamespace, "KeyValue"))
            {
                var value = DsigOrDsig11Child(e);
                if (KeyValues.Count == MaxKeyValues) throw Malformed($"KeyInfo holds more than {MaxKeyValues} key values.");
                if (value is not null) KeyValues.Add(value);
            }
            // KeyName, RetrievalMethod and the like are not read, and never followed.
        }
    }

    /// <summary>The key of a KeyValue element, or null for a kind of key the library does not read.</summary>
    private static SigKeyValue? DsigOrDsig11Child(SigElement keyValue)
    {
        var children = DsigChildren(keyValue);
        if (children.Count != 1) throw Malformed("A KeyValue element must hold exactly one key.");
        var key = children[0];
        if (key.Is(DsigNamespace, "RSAKeyValue"))
        {
            byte[] modulus = Unsigned(Child(key, DsigNamespace, "Modulus"), "Modulus");
            byte[] exponent = Unsigned(Child(key, DsigNamespace, "Exponent"), "Exponent");
            if (modulus.Length > MaxRsaModulusBytes || exponent.Length > MaxRsaExponentBytes)
                throw Malformed("The RSA key of KeyValue is larger than the library accepts (16384-bit modulus, 64-bit exponent).");
            return new SigKeyValue(KeyKind.Rsa, new RSAParameters { Modulus = modulus, Exponent = exponent }, default, default);
        }
        if (key.Is(DsigNamespace, "DSAKeyValue"))
        {
            var p = OptionalChild(key, "P");
            var q = OptionalChild(key, "Q");
            var g = OptionalChild(key, "G");
            var y = Child(key, DsigNamespace, "Y");
            if (p is null || q is null || g is null) throw Malformed("The DSA key of KeyValue lacks P, Q or G.");
            byte[] pb = Unsigned(p, "P");
            if (pb.Length > MaxDsaPBytes) throw Malformed("The DSA key of KeyValue is larger than 3072 bits.");
            var parameters = new DSAParameters
            {
                P = pb,
                Q = Unsigned(q, "Q"),
                G = Pad(Unsigned(g, "G"), pb.Length),
                Y = Pad(Unsigned(y, "Y"), pb.Length),
            };
            if (OptionalChild(key, "J") is { } j) parameters.J = Unsigned(j, "J");
            if (OptionalChild(key, "Seed") is { } seed && OptionalChild(key, "PgenCounter") is { } counter)
            {
                parameters.Seed = Unsigned(seed, "Seed");
                byte[] c = Unsigned(counter, "PgenCounter");
                if (c.Length > 4) throw Malformed("The PgenCounter of a DSA key is too large.");
                foreach (byte b in c) parameters.Counter = (parameters.Counter << 8) | b;
            }
            return new SigKeyValue(KeyKind.Dsa, default, default, parameters);
        }
        if (key.Is(Dsig11Namespace, "ECKeyValue"))
        {
            var named = key.Elements().FirstOrDefault(e => e.Is(Dsig11Namespace, "NamedCurve"))
                ?? throw Malformed("The ECKeyValue does not name its curve (explicit curve parameters are not supported).");
            if (!TryCurve(named.Attribute("URI") ?? "", out var curve)) throw Malformed($"The curve '{named.Attribute("URI")}' of ECKeyValue is not P-256, P-384 or P-521.");
            byte[] point = Base64(Child(key, Dsig11Namespace, "PublicKey"), "PublicKey");
            int size = named.Attribute("URI") switch { "urn:oid:1.2.840.10045.3.1.7" => 32, "urn:oid:1.3.132.0.34" => 48, _ => 66 };
            if (point.Length != 1 + 2 * size || point[0] != 4) throw Malformed("The PublicKey of ECKeyValue is not an uncompressed point of its curve.");
            var parameters = new ECParameters { Curve = curve, Q = new ECPoint { X = point[1..(1 + size)], Y = point[(1 + size)..] } };
            return new SigKeyValue(KeyKind.Ecdsa, default, parameters, default);
        }
        return null;

        static SigElement? OptionalChild(SigElement parent, string name) => parent.Elements().FirstOrDefault(e => e.Is(DsigNamespace, name));
    }

    private static SigElement Child(SigElement parent, string ns, string name) =>
        parent.Elements().FirstOrDefault(e => e.Is(ns, name)) ?? throw Malformed($"The {parent.LocalName} element has no {name}.");

    /// <summary>A CryptoBinary value: a big-endian unsigned integer in base64, without its leading zeros.</summary>
    private static byte[] Unsigned(SigElement e, string what)
    {
        byte[] bytes = Base64(e, what);
        int start = 0;
        while (start < bytes.Length - 1 && bytes[start] == 0) start++;
        if (bytes.Length == 0) throw Malformed($"{what} is empty.");
        return bytes[start..];
    }

    private static byte[] Pad(byte[] value, int length)
    {
        if (value.Length >= length) return value;
        var padded = new byte[length];
        value.CopyTo(padded, length - value.Length);
        return padded;
    }
}
