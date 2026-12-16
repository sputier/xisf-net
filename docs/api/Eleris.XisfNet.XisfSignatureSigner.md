# XisfSignatureSigner Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfSignatureSigner`

What a trust validator is asked about: the key that checked the signature, and the certificates the file carries.

```csharp
public sealed class XisfSignatureSigner
```

## Properties

| Member | Description |
| --- | --- |
| [`Certificate`](#eleris-xisfnet-xisfsignaturesigner-certificate) | The certificate whose key checked the signature, or null when the key came from a `KeyValue`. |
| [`Certificates`](#eleris-xisfnet-xisfsignaturesigner-certificates) | All the certificates of `KeyInfo`, such as intermediate certificates to build a chain with (add them to [`X509ChainPolicy.ExtraStore`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.x509certificates.x509chainpolicy)). |
| [`PublicKey`](#eleris-xisfnet-xisfsignaturesigner-publickey) | The public key that checked the signature. |

## Property details

<a id="eleris-xisfnet-xisfsignaturesigner-certificate"></a>
### `Certificate`

The certificate whose key checked the signature, or null when the key came from a `KeyValue`. Disposed when the verification returns: use it during the call only (copy its [`X509Certificate.GetRawCertData`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.x509certificates.x509certificate) to keep it).

```csharp
public X509Certificate2? Certificate { get; }
```

<a id="eleris-xisfnet-xisfsignaturesigner-certificates"></a>
### `Certificates`

All the certificates of `KeyInfo`, such as intermediate certificates to build a chain with (add them to [`X509ChainPolicy.ExtraStore`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.x509certificates.x509chainpolicy)). The list is read-only; the certificates are disposed when the verification returns: use them during the call only.

```csharp
public IReadOnlyList<X509Certificate2> Certificates { get; }
```

<a id="eleris-xisfnet-xisfsignaturesigner-publickey"></a>
### `PublicKey`

The public key that checked the signature. Disposed when the verification returns: use it during the call only.

```csharp
public AsymmetricAlgorithm PublicKey { get; }
```
