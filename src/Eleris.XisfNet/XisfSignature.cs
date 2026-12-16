using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Eleris.XisfNet.Signatures;

namespace Eleris.XisfNet;

/// <summary>Where the <c>Signature</c> element of a signed header is.</summary>
public enum XisfSignaturePlacement
{
    /// <summary>
    /// After the root element, as XISF 1.0 specifies (section 9.5): a detached signature whose reference points to the root element by its
    /// <c>id</c> attribute. The header then has two top-level elements.
    /// </summary>
    Detached,

    /// <summary>
    /// A child of the root element: an enveloped signature, with the enveloped-signature transform. Not the form of the specification;
    /// read and verified for files written by generic XML signature tools.
    /// </summary>
    Enveloped,
}

/// <summary>A reference of the <c>SignedInfo</c> of a signature: what it points to, how it is transformed and digested.</summary>
/// <param name="Uri">The <c>URI</c> attribute: <c>#id</c> of the root element, or "" for the whole header; null when absent.</param>
/// <param name="Transforms">The algorithm identifiers of its transforms, in order.</param>
/// <param name="DigestMethod">The algorithm identifier of its digest.</param>
public sealed record XisfSignatureReference(string? Uri, IReadOnlyList<string> Transforms, string? DigestMethod);

/// <summary>
/// The XML signature of a header, as read: its algorithms and the keys it carries. Reading a file never checks a signature; call
/// <see cref="XisfFile.VerifySignature(XisfSignatureVerificationOptions?)"/> or set <see cref="XisfReadOptions.RequireValidSignature"/>.
/// </summary>
public sealed class XisfSignature
{
    private readonly SignatureModel _model;

    private readonly XElement _element;

    internal XisfSignature(SignatureModel model, XElement element)
    {
        _model = model;
        _element = element;
        References = model.References
            .Select(r => new XisfSignatureReference(r.Uri, r.Transforms.Select(t => t.Algorithm).ToList(), r.DigestMethod))
            .ToList();
    }

    internal SignatureModel Model => _model;

    /// <summary>Where the signature is: after the root element (the form of XISF) or inside it.</summary>
    public XisfSignaturePlacement Placement => _model.IsEnveloped ? XisfSignaturePlacement.Enveloped : XisfSignaturePlacement.Detached;

    /// <summary>A new copy of the <c>Signature</c> element at each call. Changing it changes nothing.</summary>
    public XElement GetElement() => new(_element);

    /// <summary>The algorithm identifier of the canonicalization of <c>SignedInfo</c>, such as <c>http://www.w3.org/2006/12/xml-c14n11</c>.</summary>
    public string? CanonicalizationMethod => _model.CanonicalizationMethod;

    /// <summary>The algorithm identifier of the signature, such as <c>http://www.w3.org/2001/04/xmldsig-more#rsa-sha256</c>.</summary>
    public string? SignatureMethod => _model.SignatureMethod;

    /// <summary>The references of <c>SignedInfo</c>.</summary>
    public IReadOnlyList<XisfSignatureReference> References { get; }

    /// <summary>The number of X.509 certificates in <c>KeyInfo</c>.</summary>
    public int CertificateCount => _model.Certificates.Count;

    /// <summary>Whether <c>KeyInfo</c> holds a public key in a <c>KeyValue</c> (RSA, DSA or EC) that the library reads.</summary>
    public bool HasKeyValue => _model.KeyValues.Count > 0;

    /// <summary>
    /// Why the <c>Signature</c> element does not have the structure of an XML signature, or null when it has. A malformed signature can
    /// never be verified.
    /// </summary>
    public string? StructureError => _model.Error is { } error ? XisfException.Bounded(error) : null;

    /// <summary>
    /// The X.509 certificates of <c>KeyInfo</c>, in the order of the file, each new and owned by the caller (dispose them). Nothing is said
    /// about them: whether they are trusted, valid or revoked is for the caller to decide. A certificate that cannot be decoded is left out.
    /// </summary>
    public X509Certificate2Collection GetCertificates()
    {
        var collection = new X509Certificate2Collection();
        foreach (byte[] data in _model.Certificates)
        {
            try
            {
                collection.Add(X509CertificateLoader.LoadCertificate(data));
            }
            catch (CryptographicException)
            {
                // Not a certificate: VerifySignature reports it.
            }
        }
        return collection;
    }
}

/// <summary>The outcome of the verification of a signature.</summary>
public enum XisfSignatureStatus
{
    /// <summary>The header has no signature.</summary>
    NotSigned,

    /// <summary>
    /// Every reference and the signature value were checked and match, the data blocks outside the header have checksums that the reading
    /// verifies, and the key was trusted: given by the caller, or accepted by <see cref="XisfSignatureVerificationOptions.TrustValidator"/>.
    /// </summary>
    Valid,

    /// <summary>
    /// The signature checks with a key the file carries, but nothing said that key is trusted: anyone can sign a header with a key of their
    /// own. The header is intact as its signer wrote it; who the signer is was not established.
    /// </summary>
    Untrusted,

    /// <summary>The header, the signature or the data blocks do not match: the file was changed after it was signed, or the key is wrong.</summary>
    Invalid,

    /// <summary>
    /// The signature could not be checked: an algorithm or transform the library does not implement, no usable key, a malformed
    /// <c>Signature</c> element. Nothing is known about the file.
    /// </summary>
    CannotVerify,
}

/// <summary>Why a signature is not <see cref="XisfSignatureStatus.Valid"/>.</summary>
public enum XisfSignatureFailure
{
    /// <summary>No failure: the signature is valid.</summary>
    None,

    /// <summary>The header has no signature.</summary>
    NotSigned,

    /// <summary>The <c>Signature</c> element does not have the structure of an XML signature, or the header has several.</summary>
    MalformedSignature,

    /// <summary>A canonicalization, digest or signature method that the library does not implement.</summary>
    UnsupportedAlgorithm,

    /// <summary>A transform outside the allowed list (enveloped signature and the canonicalizations), such as XPath or XSLT: never run.</summary>
    UnsupportedTransform,

    /// <summary>A reference to something other than the root element or the whole header, or no reference covers the root element.</summary>
    UnsupportedReference,

    /// <summary>SHA-1 is used and <see cref="XisfSignatureVerificationOptions.AllowSha1"/> is false.</summary>
    WeakAlgorithm,

    /// <summary>No key to check the signature with: none given, none in the file that the library reads, or none of the right kind.</summary>
    NoKey,

    /// <summary>The digest of the signed header does not match its reference: the header was changed after it was signed.</summary>
    DigestMismatch,

    /// <summary>The signature value does not match <c>SignedInfo</c> with any key tried: it was changed, or signed with another key.</summary>
    SignatureMismatch,

    /// <summary>
    /// A data block outside the header (attached or external) has no checksum, or one the library cannot verify: the signature does not
    /// protect its bytes. XISF requires a checksum on each of them in a signed file.
    /// </summary>
    UnprotectedDataBlock,

    /// <summary>The file was read with <see cref="XisfReadOptions.VerifyChecksums"/> false: the bytes of its blocks are not checked against the header.</summary>
    ChecksumsNotVerified,

    /// <summary>The signature checks, but the key was not trusted: no key or trust validator was given, or the validator refused it.</summary>
    UntrustedKey,
}

/// <summary>Where the key that checked a signature came from.</summary>
public enum XisfSignatureKeySource
{
    /// <summary>No key checked the signature.</summary>
    None,

    /// <summary><see cref="XisfSignatureVerificationOptions.PublicKey"/>, given by the caller.</summary>
    Caller,

    /// <summary>An X.509 certificate of <c>KeyInfo</c>.</summary>
    Certificate,

    /// <summary>A <c>KeyValue</c> of <c>KeyInfo</c>.</summary>
    KeyValue,
}

/// <summary>What a trust validator is asked about: the key that checked the signature, and the certificates the file carries.</summary>
public sealed class XisfSignatureSigner
{
    internal XisfSignatureSigner(AsymmetricAlgorithm publicKey, X509Certificate2? certificate, IReadOnlyList<X509Certificate2> certificates)
    {
        PublicKey = publicKey;
        Certificate = certificate;
        Certificates = certificates;
    }

    /// <summary>The public key that checked the signature. Disposed when the verification returns: use it during the call only.</summary>
    public AsymmetricAlgorithm PublicKey { get; }

    /// <summary>
    /// The certificate whose key checked the signature, or null when the key came from a <c>KeyValue</c>. Disposed when the verification
    /// returns: use it during the call only (copy its <see cref="X509Certificate.GetRawCertData"/> to keep it).
    /// </summary>
    public X509Certificate2? Certificate { get; }

    /// <summary>
    /// All the certificates of <c>KeyInfo</c>, such as intermediate certificates to build a chain with (add them to
    /// <see cref="X509ChainPolicy.ExtraStore"/>). The list is read-only; the certificates are disposed when the verification returns: use
    /// them during the call only.
    /// </summary>
    public IReadOnlyList<X509Certificate2> Certificates { get; }
}

/// <summary>
/// Options of <see cref="XisfFile.VerifySignature(XisfSignatureVerificationOptions?)"/> and of <see cref="XisfReadOptions.SignatureVerification"/>.
/// Set them with an object initializer, or derive them from <see cref="Default"/> with a <c>with</c> expression. They are checked when
/// they are passed to a method: a value out of its range throws an <see cref="ArgumentException"/> named <c>options</c>.
/// </summary>
public sealed record XisfSignatureVerificationOptions
{
    /// <summary>Options with the default values, the same as <see cref="Default"/>.</summary>
    public XisfSignatureVerificationOptions() { }

    /// <summary>The default options: no key, no trust validator, SHA-1 refused.</summary>
    public static XisfSignatureVerificationOptions Default { get; } = new();

    /// <summary>
    /// The public key that must have signed the header (<see cref="RSA"/>, <see cref="ECDsa"/> or <see cref="DSA"/>). When set, the keys of
    /// the file are ignored, and a signature that checks with this key is <see cref="XisfSignatureStatus.Valid"/>.
    /// </summary>
    public AsymmetricAlgorithm? PublicKey { get; init; }

    /// <summary>
    /// Decides whether the key that checked the signature, taken from the file, is trusted: for example by building an
    /// <see cref="X509Chain"/> for <see cref="XisfSignatureSigner.Certificate"/> with the policy of the program, or by comparing the key with
    /// a pinned one. Called only after the signature checked. Without it, a signature checked with a key of the file is at best
    /// <see cref="XisfSignatureStatus.Untrusted"/>: the library never decides trust by itself and builds no chain.
    /// </summary>
    public Func<XisfSignatureSigner, bool>? TrustValidator { get; init; }

    /// <summary>
    /// Whether SHA-1 is accepted as the digest or signature hash, and as the checksum of data blocks. False by default: SHA-1 collisions
    /// can be computed. The example of the XISF specification uses <c>rsa-sha1</c>; set it to read such files, knowing the risk.
    /// </summary>
    public bool AllowSha1 { get; init; }

    /// <summary>
    /// The smallest RSA or DSA key accepted, in bits, whether it comes from the file or from <see cref="PublicKey"/>: a smaller key gives
    /// <see cref="XisfSignatureFailure.WeakAlgorithm"/>. The default is 2048; it cannot be below 1024. DSA keys with SHA-1 are 1024 bits:
    /// lower it with <see cref="AllowSha1"/> to verify them.
    /// </summary>
    public int MinKeySize { get; init; } = 2048;

    /// <summary>The smallest <see cref="MinKeySize"/>.</summary>
    internal const int MinKeySizeLimit = 1024;

    /// <summary>Refuses options that no signature could satisfy; null gives <see cref="Default"/>.</summary>
    /// <param name="options">The options, or null.</param>
    /// <param name="parameterName">The parameter of the public method that received them, named by the exception.</param>
    internal static XisfSignatureVerificationOptions Validate(XisfSignatureVerificationOptions? options, string parameterName)
    {
        if (options is null) return Default;
        if (options.MinKeySize < MinKeySizeLimit)
            throw new ArgumentOutOfRangeException(parameterName, $"MinKeySize cannot be below {MinKeySizeLimit} bits.");
        return options;
    }
}

/// <summary>The result of the verification of a signature.</summary>
public sealed class XisfSignatureVerificationResult
{
    private readonly byte[]? _signerCertificate;

    internal XisfSignatureVerificationResult(XisfSignatureStatus status, XisfSignatureFailure failure, string message,
        XisfSignatureKeySource keySource = XisfSignatureKeySource.None, byte[]? signerCertificate = null)
    {
        Status = status;
        Failure = failure;
        // The message may quote the header (a method, a reference, a reason of the system): bounded as the messages of XisfException.
        Message = XisfException.Bounded(message);
        KeySource = keySource;
        _signerCertificate = signerCertificate;
    }

    /// <summary>The outcome.</summary>
    public XisfSignatureStatus Status { get; }

    /// <summary>Whether the signature is <see cref="XisfSignatureStatus.Valid"/>: checked, and with a trusted key.</summary>
    public bool IsValid => Status == XisfSignatureStatus.Valid;

    /// <summary>Why the signature is not valid; <see cref="XisfSignatureFailure.None"/> when it is.</summary>
    public XisfSignatureFailure Failure { get; }

    /// <summary>A description of the outcome, for a person.</summary>
    public string Message { get; }

    /// <summary>Where the key that checked the signature came from; <see cref="XisfSignatureKeySource.None"/> when no key did.</summary>
    public XisfSignatureKeySource KeySource { get; }

    /// <summary>
    /// The certificate whose key checked the signature, when it came from a certificate, or null. A new object at each call, owned by the
    /// caller (dispose it).
    /// </summary>
    public X509Certificate2? GetSignerCertificate() => _signerCertificate is null ? null : X509CertificateLoader.LoadCertificate(_signerCertificate);

    /// <summary>A text for display: the status and the message.</summary>
    public override string ToString() => $"{Status}: {Message}";
}

/// <summary>
/// Signs the header of a file on save (<see cref="XisfWriteOptions.Signing"/>), with a detached XML signature after the root element, as
/// XISF 1.0 specifies. The key or certificate is given to a constructor; the other settings are set with an object initializer or a
/// <c>with</c> expression. They are checked when the options are passed to a save: a setting that cannot sign throws an
/// <see cref="ArgumentException"/> named <c>options</c>.
/// </summary>
public sealed record XisfSigningOptions
{
    /// <summary>Signs with a private key alone; its public key is written in a <c>KeyValue</c>. The key stays yours.</summary>
    /// <param name="privateKey">An <see cref="RSA"/> key (at least 2048 bits) or an <see cref="ECDsa"/> key on P-256, P-384 or P-521.</param>
    public XisfSigningOptions(AsymmetricAlgorithm privateKey)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        PrivateKey = privateKey;
    }

    /// <summary>
    /// Signs with the private key of a certificate; the certificate is written in an <c>X509Data</c>. The certificate stays yours: keep it
    /// alive until the save is done. Its private key is taken for each save and released after it.
    /// </summary>
    /// <param name="certificate">A certificate with an RSA or ECDSA private key.</param>
    public XisfSigningOptions(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (!certificate.HasPrivateKey) throw new ArgumentException("The certificate has no private key.", nameof(certificate));
        Certificate = certificate;
    }

    /// <summary>The private key that signs, or null when it is the one of <see cref="Certificate"/>.</summary>
    public AsymmetricAlgorithm? PrivateKey { get; }

    /// <summary>The key to sign with, and whether it was created here and must be disposed by the caller of this method.</summary>
    internal AsymmetricAlgorithm AcquireKey(out bool owned)
    {
        owned = PrivateKey is null;
        if (PrivateKey is not null) return PrivateKey;
        var certificate = Certificate!;
        return (AsymmetricAlgorithm?)certificate.GetRSAPrivateKey() ?? certificate.GetECDsaPrivateKey()
            ?? throw new ArgumentException("The certificate has no RSA or ECDSA private key.");
    }

    /// <summary>The certificate written in <c>KeyInfo</c>, or null.</summary>
    public X509Certificate2? Certificate { get; }

    /// <summary>The hash of the digest and of the signature: SHA-256 (the default), SHA-384 or SHA-512.</summary>
    public HashAlgorithmName HashAlgorithm { get; init; } = HashAlgorithmName.SHA256;

    /// <summary>
    /// The canonicalization of <c>SignedInfo</c>: Canonical XML 1.1 (<c>http://www.w3.org/2006/12/xml-c14n11</c>, the default, as in the
    /// example of the specification) or Canonical XML 1.0 (<c>http://www.w3.org/TR/2001/REC-xml-c14n-20010315</c>), for verifiers that
    /// do not know 1.1. Both give the same bytes for an XISF header.
    /// </summary>
    public bool UseCanonicalXml10 { get; init; }

    /// <summary>The <c>id</c> written on the root element, which the reference points to. The default is the one of the specification.</summary>
    public string RootId { get; init; } = "XISFRootElement";
}
