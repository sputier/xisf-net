# Signed headers made by another implementation

These files are signed XISF headers (with no data block outside the header) made with `System.Security.Cryptography.Xml`
(`SignedXml`, .NET 10), the reference the canonicalizer and the verifier of the library were checked against. They were generated once
by a throwaway console program, outside the repository, and the keys were not kept: the tests verify them with the public key that
each file carries (`KeyValue` or `X509Certificate`) and a trust validator that accepts it.

The root element has `id="XISFRootElement"` and holds comments, a CDATA section, tabs, escaped characters, non-ASCII characters and a
character outside the BMP, and declares the default XISF namespace and `xsi`.

| File | Form | Signature | `SignedInfo` canonicalization | Reference transforms | Key |
| --- | --- | --- | --- | --- | --- |
| `detached-rsa-sha1.xisf` | detached, after the root (as in the specification) | `rsa-sha1`, `sha1` | C14N 1.0 | none | RSAKeyValue |
| `detached-rsa-sha256.xisf` | detached | `rsa-sha256`, `sha256` | C14N 1.0 | none | RSAKeyValue |
| `detached-rsa-sha384.xisf` | detached | `rsa-sha384`, `sha384` | C14N 1.0 | none | RSAKeyValue |
| `detached-rsa-sha512.xisf` | detached | `rsa-sha512`, `sha512` | C14N 1.0 | none | RSAKeyValue |
| `detached-rsa-sha256-exc-c14n.xisf` | detached | `rsa-sha256`, `sha256` | Exclusive C14N | Exclusive C14N | RSAKeyValue |
| `detached-dsa-sha1.xisf` | detached | `dsa-sha1`, `sha1` (DSA 1024) | C14N 1.0 | none | DSAKeyValue |
| `detached-ecdsa-sha256.xisf` | detached | `ecdsa-sha256`, `sha256` (P-256) | C14N 1.0 | none | dsig11:ECKeyValue |
| `detached-ecdsa-sha384.xisf` | detached | `ecdsa-sha384`, `sha384` (P-384) | C14N 1.0 | none | dsig11:ECKeyValue |
| `enveloped-rsa-sha256.xisf` | enveloped, inside the root, `URI=""` | `rsa-sha256`, `sha256` | C14N 1.0 | enveloped-signature | RSAKeyValue |

`SignedXml` adds the namespaces in scope of its context element to `SignedInfo` before canonicalizing it; for the detached form, the
context was an empty element of another document, so that `SignedInfo` is canonicalized as a top-level element, as the recommendation
says. ECDSA used a `SignatureDescription` registered for the occasion (raw `r || s` values), since `SignedXml` has none.

Two more files were written by the library itself and verified by `SignedXml`:

| File | Signature | Key |
| --- | --- | --- |
| `library-certificate-rsa-sha256.xisf` | `rsa-sha256`, `sha256`, C14N 1.0, with an attached image and SHA-256 checksums | self-signed certificate `CN=XISF test signer` |
| `library-ecdsa-sha256.xisf` | `ecdsa-sha256`, `sha256`, C14N 1.0, with an attached image and SHA-256 checksums | dsig11:ECKeyValue (P-256) |
