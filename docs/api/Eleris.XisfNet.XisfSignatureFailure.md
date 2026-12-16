# XisfSignatureFailure Enum

**Namespace:** `Eleris.XisfNet`

Why a signature is not [`XisfSignatureStatus.Valid`](Eleris.XisfNet.XisfSignatureStatus.md#eleris-xisfnet-xisfsignaturestatus-valid).

```csharp
public enum XisfSignatureFailure : int
```

## Members

| Name | Value | Description |
| --- | ---: | --- |
| <a id="eleris-xisfnet-xisfsignaturefailure-none"></a>`None` | 0 | No failure: the signature is valid. |
| <a id="eleris-xisfnet-xisfsignaturefailure-notsigned"></a>`NotSigned` | 1 | The header has no signature. |
| <a id="eleris-xisfnet-xisfsignaturefailure-malformedsignature"></a>`MalformedSignature` | 2 | The `Signature` element does not have the structure of an XML signature, or the header has several. |
| <a id="eleris-xisfnet-xisfsignaturefailure-unsupportedalgorithm"></a>`UnsupportedAlgorithm` | 3 | A canonicalization, digest or signature method that the library does not implement. |
| <a id="eleris-xisfnet-xisfsignaturefailure-unsupportedtransform"></a>`UnsupportedTransform` | 4 | A transform outside the allowed list (enveloped signature and the canonicalizations), such as XPath or XSLT: never run. |
| <a id="eleris-xisfnet-xisfsignaturefailure-unsupportedreference"></a>`UnsupportedReference` | 5 | A reference to something other than the root element or the whole header, or no reference covers the root element. |
| <a id="eleris-xisfnet-xisfsignaturefailure-weakalgorithm"></a>`WeakAlgorithm` | 6 | SHA-1 is used and [`XisfSignatureVerificationOptions.AllowSha1`](Eleris.XisfNet.XisfSignatureVerificationOptions.md#eleris-xisfnet-xisfsignatureverificationoptions-allowsha1) is false. |
| <a id="eleris-xisfnet-xisfsignaturefailure-nokey"></a>`NoKey` | 7 | No key to check the signature with: none given, none in the file that the library reads, or none of the right kind. |
| <a id="eleris-xisfnet-xisfsignaturefailure-digestmismatch"></a>`DigestMismatch` | 8 | The digest of the signed header does not match its reference: the header was changed after it was signed. |
| <a id="eleris-xisfnet-xisfsignaturefailure-signaturemismatch"></a>`SignatureMismatch` | 9 | The signature value does not match `SignedInfo` with any key tried: it was changed, or signed with another key. |
| <a id="eleris-xisfnet-xisfsignaturefailure-unprotecteddatablock"></a>`UnprotectedDataBlock` | 10 | A data block outside the header (attached or external) has no checksum, or one the library cannot verify: the signature does not protect its bytes. |
| <a id="eleris-xisfnet-xisfsignaturefailure-checksumsnotverified"></a>`ChecksumsNotVerified` | 11 | The file was read with [`XisfReadOptions.VerifyChecksums`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-verifychecksums) false: the bytes of its blocks are not checked against the header. |
| <a id="eleris-xisfnet-xisfsignaturefailure-untrustedkey"></a>`UntrustedKey` | 12 | The signature checks, but the key was not trusted: no key or trust validator was given, or the validator refused it. |
