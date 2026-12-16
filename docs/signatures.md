# Signatures

XISF 1.0 lets a writer sign the XML header of a file with a W3C XML Signature (section 9.5 of the specification). The header names
every data block outside it with a checksum, so a valid signature over the header, plus checksums that match, seals the whole file:
nothing in it can change without breaking one or the other.

Eleris.XisfNet detects signatures when it reads a file, verifies them on request, and can sign the files it writes. It implements the
canonicalizations, digests and signature algorithms itself, on top of `System.Security.Cryptography`: there is still no dependency.

## The form of a signed header

The specification puts the `Signature` element right **after** the root element, not inside it: the header then has two top-level
elements. Its single reference points to the root element by its `id` attribute:

```xml
<?xml version="1.0" encoding="UTF-8"?>
<xisf version="1.0" xmlns="http://www.pixinsight.com/xisf" id="XISFRootElement">
  ...
</xisf><Signature xmlns="http://www.w3.org/2000/09/xmldsig#">
  <SignedInfo>
    <CanonicalizationMethod Algorithm="http://www.w3.org/2006/12/xml-c14n11"/>
    <SignatureMethod Algorithm="http://www.w3.org/2001/04/xmldsig-more#rsa-sha256"/>
    <Reference URI="#XISFRootElement">
      <DigestMethod Algorithm="http://www.w3.org/2001/04/xmlenc#sha256"/>
      <DigestValue>...</DigestValue>
    </Reference>
  </SignedInfo>
  <SignatureValue>...</SignatureValue>
  <KeyInfo>...</KeyInfo>
</Signature>
```

The library reads this form, and also an enveloped signature (a `Signature` child of the root element, with the enveloped-signature
transform), which generic XML signature tools make. Anything else after the root element is refused, as before.

Canonicalization keeps whitespace: a signed header must not be reformatted. Comments inside the root element are not signed (a
same-document reference leaves them out).

## Detection

`XisfFile.Signature` is null for an unsigned file. For a signed one it describes the signature, without checking anything:

<!-- example: sig-detect -->
```csharp
using var file = XisfFile.Open("signed.xisf");
if (file.Signature is { } signature)
{
    Console.WriteLine(signature.Placement);              // Detached (the form of XISF) or Enveloped
    Console.WriteLine(signature.SignatureMethod);        // http://www.w3.org/2001/04/xmldsig-more#rsa-sha256
    Console.WriteLine(signature.References[0].Uri);      // #XISFRootElement
    foreach (var certificate in signature.GetCertificates())   // new objects, yours to dispose
        using (certificate) Console.WriteLine(certificate.Subject);
    if (signature.StructureError is { } error) Console.WriteLine(error);   // not the structure of an XML signature
}
```
<!-- /example -->

`Signature.GetElement()` returns a new copy of the `Signature` element. `HeaderDocument` holds the root element as read: an enveloped
signature is in it, a detached one is not (it is outside the root element).

The signature of a file that is read is never written back, detached or enveloped: a save builds a new header, which the old signature
does not sign. Sign it again with `XisfWriteOptions.Signing`.

## Verification

<!-- example: sig-verify -->
```csharp
var result = file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = publisherKey });
if (!result.IsValid)
    Console.WriteLine($"{result.Status} ({result.Failure}): {result.Message}");
```
<!-- /example -->

`VerifySignature` checks, in this order, and stops at the first problem:

1. the structure of the `Signature` element (strictly: a malformed element is never verified);
2. the algorithms, against the lists below;
3. each reference: it must point to the root element (`#id`, the id carried by one element only), or to the whole header for an
   enveloped signature (`URI=""`), and use only allowed transforms;
4. each digest, over the canonical form of the root element;
5. the signature value, over the canonical `SignedInfo`, with the key;
6. that every data block outside the header (attached, `url(...)`, `path(...)`) has a checksum, as XISF requires of signed files;
7. trust in the key.

| Status | Meaning |
| --- | --- |
| `Valid` | Everything was checked and matches, and the key was trusted. |
| `Untrusted` | The signature checks with a key the file carries, but nothing said the key is trusted. |
| `Invalid` | The header, the signature value or the data blocks do not match: the file was changed, or signed with another key. |
| `CannotVerify` | Something prevented the check: an unsupported algorithm or transform, no usable key, a malformed signature. |
| `NotSigned` | The header has no signature. |

`Failure` says why (`DigestMismatch`, `SignatureMismatch`, `UnsupportedAlgorithm`, `UnsupportedTransform`, `UnsupportedReference`,
`WeakAlgorithm`, `NoKey`, `MalformedSignature`, `UnprotectedDataBlock`, `ChecksumsNotVerified`, `UntrustedKey`). The library never
reports `Valid` for something it did not check: whatever it does not implement ends in `CannotVerify`.

### The data blocks

The signature covers the header, and the header covers each block through its checksum. The checksums are verified when the blocks are
read (`XisfReadOptions.VerifyChecksums`, on by default): a changed pixel then throws an `XisfChecksumException` when it is read, even
though `VerifySignature` said `Valid`. A file read with `VerifyChecksums: false` cannot be verified (`ChecksumsNotVerified`), since its
blocks would never be checked against the signed header.

### Threads

`VerifySignature` can be called from several threads at once on the same file, and with the same `PublicKey` object: the file is not changed by a
verification, and each call works on its own copy of the public part of the key, which it disposes itself. The key you give is read once, for
its public parameters, and is never disposed or changed; do not dispose it, or import other parameters into it, while a verification runs.
A verification never turns an altered file into `Valid` because of another one running at the same time.

### Trust is yours

A signature only says that the holder of a private key signed the header. Anyone can sign a header with a key of their own and put the
public key in the file; checking the signature with that key proves the file is intact, not who wrote it. So:

* give the key you expect in `PublicKey`: the keys of the file are then ignored, and a match is `Valid`;
* or give a `TrustValidator`, called after the signature checked, with the key that checked it, its certificate (if it came from one)
  and all the certificates of `KeyInfo`. Return true to trust it. Build an `X509Chain` with the policy of your program there (roots,
  revocation, validity dates, key usage), or compare the key with a pinned one;
* without either, a correct signature is `Untrusted`, never `Valid`.

The library builds no certificate chain, checks no validity date or revocation, and fetches nothing: `RetrievalMethod`, external
references and the like are never followed.

<!-- example: sig-trust -->
```csharp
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
```
<!-- /example -->

### Refusing unsigned or invalid files

`XisfReadOptions.RequireValidSignature` makes `Open` and `Read` fail with an `XisfSignatureException` (its `Result` says why) unless the
signature is `Valid`, before any data block is read. Give the key or the trust validator in `SignatureVerification`:

<!-- example: sig-require -->
```csharp
var read = new XisfReadOptions
{
    RequireValidSignature = true,
    SignatureVerification = new XisfSignatureVerificationOptions { PublicKey = publisherKey },
};
using var file = XisfFile.Open("signed.xisf", read);
```
<!-- /example -->

It needs `VerifyChecksums` (the default); setting it to false with `RequireValidSignature` throws an `ArgumentException`.

## Algorithms

| | Implemented |
| --- | --- |
| Canonicalization (of `SignedInfo`, and as a transform) | Canonical XML 1.0 and 1.1, Exclusive XML Canonicalization 1.0 (with its `InclusiveNamespaces` prefix list), each with or without comments |
| Transforms | enveloped-signature, then at most one canonicalization, last. Anything else (XPath, XSLT, XPath Filter 2.0, base64...) is refused and never run |
| Digest | SHA-1, SHA-256, SHA-384, SHA-512 |
| Signature | RSA PKCS#1 v1.5 with SHA-1, SHA-256, SHA-384, SHA-512; ECDSA with SHA-1, SHA-256, SHA-384, SHA-512; DSA with SHA-1 and SHA-256 (where the platform implements DSA) |
| Keys | `X509Data/X509Certificate`; `KeyValue` with `RSAKeyValue`, `DSAKeyValue`, or `dsig11:ECKeyValue` on a named curve P-256, P-384, P-521 |

Not implemented, so `CannotVerify`: HMAC, RSA-PSS, other curves, explicit curve parameters, references to anything but the root
element or the whole header, and Canonical XML 1.1 of an element whose ancestor has an `xml:base` to join (it only happens to the
`SignedInfo` of an enveloped signature).

RSA and DSA keys smaller than `MinKeySize` (2048 bits by default, 1024 at the least) give `WeakAlgorithm`, whether they come from the
file or from the caller. The DSA-SHA1 keys of the recommendation are 1024 bits: set `MinKeySize = 1024` with `AllowSha1` to verify them.

SHA-1 is refused by default (`WeakAlgorithm`), as a digest, a signature hash, or the checksum of a block of a signed file: collisions of
SHA-1 can be computed. The example of the specification uses `rsa-sha1`; set `AllowSha1` to accept such files, knowing the risk.

When a file carries several keys (several certificates, or certificates and a `KeyValue`), each key of the kind the signature method
needs is tried; the one that checks is the one reported and given to the trust validator. The key, the certificate and the certificates given to the validator are disposed
when `VerifySignature` returns; `result.GetSignerCertificate()` returns a new copy of the certificate that signed, yours to dispose.

## Signing on save

<!-- example: sig-sign -->
```csharp
using var key = RSA.Create(3072);
file.Save("signed.xisf", new XisfWriteOptions
{
    Signing = new XisfSigningOptions(key),          // or new XisfSigningOptions(certificateWithPrivateKey)
});
```
<!-- /example -->

The writer adds `id="XISFRootElement"` to the root element (`RootId` changes it) and writes a detached `Signature` after it, as the
specification does: a single reference to the root element, without transforms, its digest and the signature with SHA-256
(`HashAlgorithm`: SHA-256, SHA-384 or SHA-512), and `SignedInfo` canonicalized with Canonical XML 1.1, as in the example of the
specification. `UseCanonicalXml10` writes Canonical XML 1.0 instead, for verifiers that do not know 1.1; both give the same bytes
for an XISF header.

| Key | Accepted |
| --- | --- |
| RSA | 2048 bits or more, PKCS#1 v1.5 |
| ECDSA | P-256, P-384, P-521 |
| DSA, other curves, smaller RSA keys | refused (`ArgumentException`) |

`KeyInfo` holds the certificate when one is given, the public key (`KeyValue`) otherwise. The key or certificate stays yours: the
private key of a certificate is taken for each save and released after it.

A signed file needs a checksum on every block outside the header: when `ChecksumAlgorithm` is `None` (the default), the writer uses SHA-256 for
a signed file; SHA-1 is refused. A block whose checksum the writer cannot compute (an unknown element pointing to an external file
without a checksum, or with a SHA-1 one) makes the save fail with an `InvalidOperationException` rather than write a signature that does not protect it.

## Security

The header of a file is untrusted input, and the signature code runs on it:

* the header is parsed with the limits of the reader: no DTD, no external entity or resource, `MaxHeaderSize`, `MaxXmlDepth`;
* the canonicalizer is iterative (no recursion), linear in the size of the header plus the sorting of the attributes of each element,
  and streams its output into the hash;
* the keys are resolved and their sizes checked before the header is hashed, and references computed the same way are hashed once;
* at most 2 references, 4 transforms per reference, 8 certificates, 4 key values and 64 inclusive prefixes; RSA moduli above 16384 bits,
  public exponents above 64 bits and DSA primes above 3072 bits are refused, so that a hostile key cannot make a verification slow;
* no XPath or XSLT is ever evaluated, and nothing is fetched;
* an id carried by several elements makes the signature unverifiable, so that a signed element cannot be swapped for another
  (signature wrapping); and the reference must be the root element, so that no part of the header is left unsigned.
