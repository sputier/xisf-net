using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using static Eleris.XisfNet.Signatures.SignatureAlgorithms;

namespace Eleris.XisfNet.Signatures;

/// <summary>
/// Verifies the XML signature of a header: the structure of the <c>Signature</c> element, its algorithms against the allowed lists, each
/// reference (which must point to the root element), the signature value, the checksums of the blocks outside the header, then trust.
/// Every path that does not check everything ends in <see cref="XisfSignatureStatus.Invalid"/> or <see cref="XisfSignatureStatus.CannotVerify"/>.
/// </summary>
internal static class SignatureVerifier
{
    private static XisfSignatureVerificationResult Fail(XisfSignatureStatus status, XisfSignatureFailure failure, string message) => new(status, failure, message);

    private static XisfSignatureVerificationResult CannotVerify(XisfSignatureFailure failure, string message) =>
        Fail(XisfSignatureStatus.CannotVerify, failure, message);

    public static XisfSignatureVerificationResult Verify(SigDocument document, SignatureModel signature, bool checksumsVerified,
        XisfSignatureVerificationOptions options)
    {
        if (signature.Error is not null) return CannotVerify(XisfSignatureFailure.MalformedSignature, signature.Error);
        if (!checksumsVerified)
            return CannotVerify(XisfSignatureFailure.ChecksumsNotVerified,
                "The file was read with VerifyChecksums false: the bytes of its data blocks are not checked against the signed header.");

        // The algorithms, before any work.
        if (!TryCanonicalization(signature.CanonicalizationMethod!, out var signedInfoMethod, out bool signedInfoComments))
            return CannotVerify(XisfSignatureFailure.UnsupportedAlgorithm, $"The canonicalization method '{signature.CanonicalizationMethod}' is not supported.");
        if (!TrySignature(signature.SignatureMethod!, out var keyKind, out var signatureHash))
            return CannotVerify(XisfSignatureFailure.UnsupportedAlgorithm, $"The signature method '{signature.SignatureMethod}' is not supported.");
        if (signatureHash == HashAlgorithmName.SHA1 && !options.AllowSha1)
            return CannotVerify(XisfSignatureFailure.WeakAlgorithm, $"The signature method '{signature.SignatureMethod}' uses SHA-1, and AllowSha1 is false.");

        // The references: each must point to the root element, and be computed with allowed transforms only.
        var plans = new List<(SigReference Reference, HashAlgorithmName Hash, ReferencePlan Plan)>();
        foreach (var reference in signature.References)
        {
            if (!TryDigest(reference.DigestMethod!, out var digestHash))
                return CannotVerify(XisfSignatureFailure.UnsupportedAlgorithm, $"The digest method '{reference.DigestMethod}' is not supported.");
            if (digestHash == HashAlgorithmName.SHA1 && !options.AllowSha1)
                return CannotVerify(XisfSignatureFailure.WeakAlgorithm, $"The digest method '{reference.DigestMethod}' is SHA-1, and AllowSha1 is false.");
            var plan = Plan(document, signature, reference, out var failure);
            if (plan is null) return failure!;
            plans.Add((reference, digestHash, plan));
        }
        if (plans.Count == 0) return CannotVerify(XisfSignatureFailure.UnsupportedReference, "No reference of the signature covers the root element.");

        // The keys, before the header is hashed: a signature that cannot be checked costs nothing more.
        using var keys = new KeySet();
        var keyFailure = ResolveKeys(signature, options, keyKind, keys);
        if (keyFailure is not null) return keyFailure;

        // Each digest; references computed the same way are computed once.
        var digests = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (reference, hash, plan) in plans)
        {
            string key = $"{plan.WholeDocument}|{plan.Excluded is not null}|{plan.Method}|{string.Join(' ', plan.Prefixes)}|{hash.Name}";
            if (!digests.TryGetValue(key, out byte[]? digest))
            {
                try
                {
                    digest = Digest(document, plan, hash);
                }
                catch (CanonicalizationNotSupportedException e)
                {
                    return CannotVerify(XisfSignatureFailure.UnsupportedTransform, e.Message);
                }
                digests[key] = digest;
            }
            if (!CryptographicOperations.FixedTimeEquals(digest, reference.DigestValue))
                return Fail(XisfSignatureStatus.Invalid, XisfSignatureFailure.DigestMismatch,
                    "The digest of the header does not match the one signed: the header was changed after it was signed.");
        }

        // The signature value, over the canonical SignedInfo.
        byte[] signedInfo;
        try
        {
            signedInfo = Canonicalizer.ElementToArray(signature.SignedInfo!, signedInfoMethod, signedInfoComments, signature.CanonicalizationPrefixes);
        }
        catch (CanonicalizationNotSupportedException e)
        {
            return CannotVerify(XisfSignatureFailure.UnsupportedAlgorithm, e.Message);
        }
        return CheckValue(document, signature, options, keys, keyKind, signatureHash, signedInfo);
    }

    // ---- References ----

    private sealed record ReferencePlan(bool WholeDocument, SigElement? Excluded, CanonicalMethod Method, IReadOnlyList<string> Prefixes);

    /// <summary>How a reference is computed, or null with the reason it cannot be.</summary>
    private static ReferencePlan? Plan(SigDocument document, SignatureModel signature, SigReference reference, out XisfSignatureVerificationResult? failure)
    {
        failure = null;
        bool whole;
        if (reference.Uri == "")
        {
            if (!signature.IsEnveloped)
            {
                failure = CannotVerify(XisfSignatureFailure.UnsupportedReference,
                    "A detached signature refers to the whole header (URI=\"\"), which holds the signature itself; XISF refers to the root element by its id.");
                return null;
            }
            whole = true;
        }
        else if (reference.Uri is { Length: > 1 } uri && uri[0] == '#' && !uri.StartsWith("#xpointer(", StringComparison.Ordinal))
        {
            string id = uri[1..];
            var matches = document.AllElements().Where(e => HasId(e, id)).Take(2).ToList();
            if (matches.Count != 1)
            {
                failure = matches.Count == 0
                    ? CannotVerify(XisfSignatureFailure.UnsupportedReference, $"No element has the id '{id}' of the reference.")
                    : CannotVerify(XisfSignatureFailure.MalformedSignature, $"Several elements have the id '{id}' of the reference.");
                return null;
            }
            if (!ReferenceEquals(matches[0], document.Root))
            {
                failure = CannotVerify(XisfSignatureFailure.UnsupportedReference,
                    $"The reference '{uri}' points to an element inside the header, not to the root element: it would leave the rest unsigned.");
                return null;
            }
            whole = false;
        }
        else
        {
            failure = CannotVerify(XisfSignatureFailure.UnsupportedReference, $"The reference URI '{reference.Uri}' is not supported: only \"#id\" of the root element, or \"\".");
            return null;
        }

        // Allowed: enveloped-signature transforms, then at most one canonicalization, last. Anything else is refused, never run.
        SigElement? excluded = null;
        var method = CanonicalMethod.Inclusive10;
        IReadOnlyList<string> prefixes = [];
        for (int i = 0; i < reference.Transforms.Count; i++)
        {
            var t = reference.Transforms[i];
            if (t.Algorithm == Enveloped)
            {
                excluded = signature.Element;
                continue;
            }
            if (TryCanonicalization(t.Algorithm, out var m, out _))
            {
                if (i != reference.Transforms.Count - 1) return Refuse("A canonicalization transform is not the last transform.", out failure);
                // Comments are already out of the node-set of a same-document reference: with or without comments is the same.
                method = m;
                prefixes = t.InclusivePrefixes;
                continue;
            }
            return Refuse($"The transform '{t.Algorithm}' is not supported: only enveloped-signature and the canonicalizations are run.", out failure);
        }
        return new ReferencePlan(whole, excluded, method, prefixes);

        static ReferencePlan? Refuse(string message, out XisfSignatureVerificationResult failure)
        {
            failure = CannotVerify(XisfSignatureFailure.UnsupportedTransform, message);
            return null;
        }
    }

    /// <summary>Whether an element has an identifier, as XML signature processors look for it (id, Id or ID).</summary>
    private static bool HasId(SigElement e, string id)
    {
        foreach (var a in e.Attributes)
            if (a.NamespaceUri.Length == 0 && a.LocalName is "id" or "Id" or "ID" && a.Value == id) return true;
        return false;
    }

    private static byte[] Digest(SigDocument document, ReferencePlan plan, HashAlgorithmName hash)
    {
        using var hasher = IncrementalHash.CreateHash(hash);
        void Output(ReadOnlySpan<byte> chunk) => hasher.AppendData(chunk);
        if (plan.WholeDocument) Canonicalizer.Document(document, plan.Method, false, plan.Excluded, plan.Prefixes, Output);
        else Canonicalizer.Element(document.Root, plan.Method, false, plan.Excluded, plan.Prefixes, Output);
        return hasher.GetHashAndReset();
    }

    // ---- Signature value and keys ----

    /// <summary>The keys to try, the certificates of the file, and their disposal.</summary>
    private sealed class KeySet : IDisposable
    {
        public List<(AsymmetricAlgorithm Key, XisfSignatureKeySource Source, X509Certificate2? Certificate)> Candidates { get; } = [];
        public List<X509Certificate2> Certificates { get; } = [];

        public void Dispose()
        {
            // Every key is owned by the call, the copy of the key of the caller included.
            foreach (var (key, _, _) in Candidates) key.Dispose();
            foreach (var certificate in Certificates) certificate.Dispose();
        }
    }

    /// <summary>Gathers the keys of the kind the signature method needs, within the accepted sizes; or says why there is none.</summary>
    private static XisfSignatureVerificationResult? ResolveKeys(SignatureModel signature, XisfSignatureVerificationOptions options, KeyKind kind, KeySet keys)
    {
        if (options.PublicKey is not null)
        {
            if (KindOf(options.PublicKey) != kind)
                return CannotVerify(XisfSignatureFailure.NoKey, $"The key given is not of the kind the signature method '{signature.SignatureMethod}' needs.");
            // A key object of the framework is not safe for concurrent use on every platform, and the caller may verify several files with
            // one key from several threads: the call works on its own public copy, so that nothing of it is shared.
            AsymmetricAlgorithm? copy;
            KeySizeCheck check;
            try
            {
                (copy, check) = CopyPublic(options.PublicKey, options);
            }
            catch (Exception e) when (e is CryptographicException or PlatformNotSupportedException or NotSupportedException or ArgumentException)
            {
                return CannotVerify(XisfSignatureFailure.UnsupportedAlgorithm, "The public part of the key given cannot be read.");
            }
            switch (check)
            {
                case KeySizeCheck.TooLarge:
                    copy?.Dispose();
                    return CannotVerify(XisfSignatureFailure.UnsupportedAlgorithm, "The key given is larger than the library accepts.");
                case KeySizeCheck.TooSmall:
                    copy?.Dispose();
                    return CannotVerify(XisfSignatureFailure.WeakAlgorithm, $"The key given is smaller than MinKeySize ({options.MinKeySize} bits).");
                default:
                    keys.Candidates.Add((copy!, XisfSignatureKeySource.Caller, null));
                    return null;
            }
        }

        int tooLarge = 0, tooSmall = 0;
        foreach (byte[] data in signature.Certificates)
        {
            X509Certificate2 certificate;
            try
            {
                certificate = X509CertificateLoader.LoadCertificate(data);
            }
            catch (CryptographicException)
            {
                return CannotVerify(XisfSignatureFailure.MalformedSignature, "An X509Certificate of KeyInfo is not a valid certificate.");
            }
            keys.Certificates.Add(certificate);
            if (PublicKey(certificate, kind) is { } key && Usable(key)) keys.Candidates.Add((key, XisfSignatureKeySource.Certificate, certificate));
        }
        foreach (var value in signature.KeyValues)
        {
            if (value.Kind != kind) continue;
            AsymmetricAlgorithm key;
            try
            {
                key = Import(value);
            }
            catch (CryptographicException)
            {
                return CannotVerify(XisfSignatureFailure.MalformedSignature, "A KeyValue of KeyInfo is not a valid key.");
            }
            catch (PlatformNotSupportedException)
            {
                return CannotVerify(XisfSignatureFailure.UnsupportedAlgorithm, $"This platform does not implement {kind}.");
            }
            if (Usable(key)) keys.Candidates.Add((key, XisfSignatureKeySource.KeyValue, null));
        }
        if (keys.Candidates.Count > 0) return null;
        if (tooLarge > 0) return CannotVerify(XisfSignatureFailure.UnsupportedAlgorithm, "The keys of the file are larger than the library accepts.");
        if (tooSmall > 0) return CannotVerify(XisfSignatureFailure.WeakAlgorithm, $"The keys of the file are smaller than MinKeySize ({options.MinKeySize} bits).");
        return CannotVerify(XisfSignatureFailure.NoKey, signature.Certificates.Count + signature.KeyValues.Count == 0
            ? "The signature carries no key that the library reads (X509Certificate or KeyValue), and none was given."
            : $"No key of the file is of the kind the signature method '{signature.SignatureMethod}' needs.");

        bool Usable(AsymmetricAlgorithm key)
        {
            switch (KeySize(key, options))
            {
                case KeySizeCheck.Accepted:
                    return true;
                case KeySizeCheck.TooLarge:
                    tooLarge++;
                    break;
                default:
                    tooSmall++;
                    break;
            }
            key.Dispose();
            return false;
        }
    }

    private static XisfSignatureVerificationResult CheckValue(SigDocument document, SignatureModel signature, XisfSignatureVerificationOptions options,
        KeySet keys, KeyKind kind, HashAlgorithmName hash, byte[] signedInfo)
    {
        foreach (var (key, source, certificate) in keys.Candidates)
        {
            bool ok;
            try
            {
                ok = VerifyValue(key, kind, hash, signedInfo, signature.SignatureValue!);
            }
            catch (CryptographicException)
            {
                ok = false;
            }
            catch (PlatformNotSupportedException)
            {
                return CannotVerify(XisfSignatureFailure.UnsupportedAlgorithm, $"This platform does not implement {kind} with {hash.Name}.");
            }
            if (!ok) continue;
            if (SignedBlocks.FindUnprotected(document.Root, options.AllowSha1) is { } unprotected)
                return unprotected.Weak
                    ? CannotVerify(XisfSignatureFailure.WeakAlgorithm, unprotected.Message + " AllowSha1 is false.")
                    : Fail(XisfSignatureStatus.Invalid, XisfSignatureFailure.UnprotectedDataBlock, unprotected.Message);
            return Trust(options, key, source, certificate, keys.Certificates);
        }
        return Fail(XisfSignatureStatus.Invalid, XisfSignatureFailure.SignatureMismatch,
            "The signature value does not match SignedInfo with the key: it was changed, or made with another key.");
    }

    private static XisfSignatureVerificationResult Trust(XisfSignatureVerificationOptions options, AsymmetricAlgorithm key,
        XisfSignatureKeySource source, X509Certificate2? certificate, List<X509Certificate2> all)
    {
        byte[]? raw = certificate?.RawData;
        if (source == XisfSignatureKeySource.Caller)
            return new XisfSignatureVerificationResult(XisfSignatureStatus.Valid, XisfSignatureFailure.None,
                "The header and the signature match the key given.", source);
        if (options.TrustValidator is null)
            return new XisfSignatureVerificationResult(XisfSignatureStatus.Untrusted, XisfSignatureFailure.UntrustedKey,
                "The signature checks with a key the file carries, but no key or trust validator was given: who signed is not established.",
                source, raw);
        bool trusted = options.TrustValidator(new XisfSignatureSigner(key, certificate, all.AsReadOnly()));
        return trusted
            ? new XisfSignatureVerificationResult(XisfSignatureStatus.Valid, XisfSignatureFailure.None,
                "The header and the signature match, and the trust validator accepted the key.", source, raw)
            : new XisfSignatureVerificationResult(XisfSignatureStatus.Untrusted, XisfSignatureFailure.UntrustedKey,
                "The signature checks, but the trust validator refused the key.", source, raw);
    }

    private enum KeySizeCheck
    {
        Accepted,
        TooSmall,
        TooLarge,
    }

    /// <summary>
    /// Refuses keys whose verification would cost too much (a huge modulus or exponent), and RSA and DSA keys below
    /// <see cref="XisfSignatureVerificationOptions.MinKeySize"/>.
    /// </summary>
    private static KeySizeCheck KeySize(AsymmetricAlgorithm key, XisfSignatureVerificationOptions options)
    {
        try
        {
            if (key is RSA rsa)
            {
                if (rsa.KeySize > SignatureModel.MaxRsaModulusBytes * 8) return KeySizeCheck.TooLarge;
                var parameters = rsa.ExportParameters(false);
                if (parameters.Exponent!.AsSpan().TrimStart((byte)0).Length > SignatureModel.MaxRsaExponentBytes) return KeySizeCheck.TooLarge;
                return rsa.KeySize < options.MinKeySize ? KeySizeCheck.TooSmall : KeySizeCheck.Accepted;
            }
            if (key is DSA dsa)
            {
                if (dsa.KeySize > SignatureModel.MaxDsaPBytes * 8) return KeySizeCheck.TooLarge;
                return dsa.KeySize < options.MinKeySize ? KeySizeCheck.TooSmall : KeySizeCheck.Accepted;
            }
            return KeySizeCheck.Accepted;
        }
        catch (CryptographicException)
        {
            return KeySizeCheck.TooLarge;
        }
    }

    private static KeyKind? KindOf(AsymmetricAlgorithm key) => key switch
    {
        RSA => KeyKind.Rsa,
        ECDsa => KeyKind.Ecdsa,
        DSA => KeyKind.Dsa,
        _ => null,
    };

    private static AsymmetricAlgorithm? PublicKey(X509Certificate2 certificate, KeyKind kind)
    {
        try
        {
            return kind switch
            {
                KeyKind.Rsa => certificate.GetRSAPublicKey(),
                KeyKind.Ecdsa => certificate.GetECDsaPublicKey(),
                _ => certificate.GetDSAPublicKey(),
            };
        }
        catch (Exception e) when (e is CryptographicException or PlatformNotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// A new key object holding the public part of a key (RSA modulus and exponent, EC point and curve, DSA parameters), and whether its
    /// size is accepted. The key of the caller is read once, and only for its public parameters; the limits are checked on those, before
    /// any object is built from them.
    /// </summary>
    private static (AsymmetricAlgorithm? Key, KeySizeCheck Check) CopyPublic(AsymmetricAlgorithm key, XisfSignatureVerificationOptions options)
    {
        switch (key)
        {
            case RSA rsa:
                var parameters = rsa.ExportParameters(false);
                var modulus = parameters.Modulus!.AsSpan().TrimStart((byte)0);
                // The real bit length, as RSA.KeySize gives it for a key read from the file.
                int modulusBits = modulus.Length == 0 ? 0 : modulus.Length * 8 - (System.Numerics.BitOperations.LeadingZeroCount((uint)modulus[0]) - 24);
                var check = KeySizeCheck.Accepted;
                if (modulusBits > SignatureModel.MaxRsaModulusBytes * 8
                    || parameters.Exponent!.AsSpan().TrimStart((byte)0).Length > SignatureModel.MaxRsaExponentBytes) check = KeySizeCheck.TooLarge;
                else if (modulusBits < options.MinKeySize) check = KeySizeCheck.TooSmall;
                // Nothing is built from a key that is refused: the import may be costly.
                return (check == KeySizeCheck.Accepted ? RSA.Create(parameters) : null, check);
            case ECDsa ecdsa:
                return (ECDsa.Create(ecdsa.ExportParameters(false)), KeySizeCheck.Accepted);
            case DSA dsa:
                var copy = DSA.Create();
                try
                {
                    copy.ImportParameters(dsa.ExportParameters(false));
                    return (copy, KeySize(copy, options));
                }
                catch
                {
                    copy.Dispose();
                    throw;
                }
            default:
                throw new CryptographicException("The kind of key is not supported.");
        }
    }

    private static AsymmetricAlgorithm Import(SigKeyValue value)
    {
        switch (value.Kind)
        {
            case KeyKind.Rsa:
                return RSA.Create(value.Rsa);
            case KeyKind.Ecdsa:
                return ECDsa.Create(value.Ec);
            default:
                var dsa = DSA.Create();
                try
                {
                    dsa.ImportParameters(value.Dsa);
                    return dsa;
                }
                catch
                {
                    dsa.Dispose();
                    throw;
                }
        }
    }

    private static bool VerifyValue(AsymmetricAlgorithm key, KeyKind kind, HashAlgorithmName hash, byte[] data, byte[] signature) => kind switch
    {
        KeyKind.Rsa => ((RSA)key).VerifyData(data, signature, hash, RSASignaturePadding.Pkcs1),
        // XML signatures store ECDSA and DSA values as r and s side by side, each of the size of the group order.
        KeyKind.Ecdsa => ((ECDsa)key).VerifyData(data, signature, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation),
        _ => ((DSA)key).VerifyData(data, signature, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation),
    };
}
