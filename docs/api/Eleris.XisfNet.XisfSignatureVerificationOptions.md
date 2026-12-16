# XisfSignatureVerificationOptions Record

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfSignatureVerificationOptions`

Options of [`XisfFile.VerifySignature`](Eleris.XisfNet.XisfFile.md#eleris-xisfnet-xisffile-verifysignature-eleris-xisfnet-xisfsignatureverificationoptions) and of [`XisfReadOptions.SignatureVerification`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-signatureverification). Set them with an object initializer, or derive them from [`XisfSignatureVerificationOptions.Default`](#eleris-xisfnet-xisfsignatureverificationoptions-default) with a `with` expression. They are checked when they are passed to a method: a value out of its range throws an [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) named `options`.

```csharp
public sealed record XisfSignatureVerificationOptions : IEquatable<XisfSignatureVerificationOptions>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfSignatureVerificationOptions()`](#eleris-xisfnet-xisfsignatureverificationoptions-ctor) | Options with the default values, the same as [`XisfSignatureVerificationOptions.Default`](#eleris-xisfnet-xisfsignatureverificationoptions-default). |

## Properties

| Member | Description |
| --- | --- |
| [`AllowSha1`](#eleris-xisfnet-xisfsignatureverificationoptions-allowsha1) | Whether SHA-1 is accepted as the digest or signature hash, and as the checksum of data blocks. |
| [`Default`](#eleris-xisfnet-xisfsignatureverificationoptions-default) | The default options: no key, no trust validator, SHA-1 refused. |
| [`MinKeySize`](#eleris-xisfnet-xisfsignatureverificationoptions-minkeysize) | The smallest RSA or DSA key accepted, in bits, whether it comes from the file or from [`XisfSignatureVerificationOptions.PublicKey`](#eleris-xisfnet-xisfsignatureverificationoptions-publickey): a smaller key gives [`XisfSignatureFailure.WeakAlgorithm`](Eleris.XisfNet.XisfSignatureFailure.md#eleris-xisfnet-xisfsignaturefailure-weakalgorithm). |
| [`PublicKey`](#eleris-xisfnet-xisfsignatureverificationoptions-publickey) | The public key that must have signed the header ([`RSA`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.rsa), [`ECDsa`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.ecdsa) or [`DSA`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.dsa)). |
| [`TrustValidator`](#eleris-xisfnet-xisfsignatureverificationoptions-trustvalidator) | Decides whether the key that checked the signature, taken from the file, is trusted: for example by building an [`X509Chain`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.x509certificates.x509chain) for [`XisfSignatureSigner.Certificate`](Eleris.XisfNet.XisfSignatureSigner.md#eleris-xisfnet-xisfsignaturesigner-certificate) with the policy of the program, or by comparing the key with a pinned one. |

## Constructor details

<a id="eleris-xisfnet-xisfsignatureverificationoptions-ctor"></a>
### `XisfSignatureVerificationOptions()`

Options with the default values, the same as [`XisfSignatureVerificationOptions.Default`](#eleris-xisfnet-xisfsignatureverificationoptions-default).

```csharp
public XisfSignatureVerificationOptions()
```

## Property details

<a id="eleris-xisfnet-xisfsignatureverificationoptions-allowsha1"></a>
### `AllowSha1`

Whether SHA-1 is accepted as the digest or signature hash, and as the checksum of data blocks. False by default: SHA-1 collisions can be computed. The example of the XISF specification uses `rsa-sha1`; set it to read such files, knowing the risk.

```csharp
public bool AllowSha1 { get; init; }
```

<a id="eleris-xisfnet-xisfsignatureverificationoptions-default"></a>
### `Default`

The default options: no key, no trust validator, SHA-1 refused.

```csharp
public static XisfSignatureVerificationOptions Default { get; }
```

<a id="eleris-xisfnet-xisfsignatureverificationoptions-minkeysize"></a>
### `MinKeySize`

The smallest RSA or DSA key accepted, in bits, whether it comes from the file or from [`XisfSignatureVerificationOptions.PublicKey`](#eleris-xisfnet-xisfsignatureverificationoptions-publickey): a smaller key gives [`XisfSignatureFailure.WeakAlgorithm`](Eleris.XisfNet.XisfSignatureFailure.md#eleris-xisfnet-xisfsignaturefailure-weakalgorithm). The default is 2048; it cannot be below 1024. DSA keys with SHA-1 are 1024 bits: lower it with [`XisfSignatureVerificationOptions.AllowSha1`](#eleris-xisfnet-xisfsignatureverificationoptions-allowsha1) to verify them.

```csharp
public int MinKeySize { get; init; }
```

<a id="eleris-xisfnet-xisfsignatureverificationoptions-publickey"></a>
### `PublicKey`

The public key that must have signed the header ([`RSA`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.rsa), [`ECDsa`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.ecdsa) or [`DSA`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.dsa)). When set, the keys of the file are ignored, and a signature that checks with this key is [`XisfSignatureStatus.Valid`](Eleris.XisfNet.XisfSignatureStatus.md#eleris-xisfnet-xisfsignaturestatus-valid).

```csharp
public AsymmetricAlgorithm? PublicKey { get; init; }
```

<a id="eleris-xisfnet-xisfsignatureverificationoptions-trustvalidator"></a>
### `TrustValidator`

Decides whether the key that checked the signature, taken from the file, is trusted: for example by building an [`X509Chain`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.x509certificates.x509chain) for [`XisfSignatureSigner.Certificate`](Eleris.XisfNet.XisfSignatureSigner.md#eleris-xisfnet-xisfsignaturesigner-certificate) with the policy of the program, or by comparing the key with a pinned one. Called only after the signature checked. Without it, a signature checked with a key of the file is at best [`XisfSignatureStatus.Untrusted`](Eleris.XisfNet.XisfSignatureStatus.md#eleris-xisfnet-xisfsignaturestatus-untrusted): the library never decides trust by itself and builds no chain.

```csharp
public Func<XisfSignatureSigner, bool>? TrustValidator { get; init; }
```
