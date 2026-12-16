# XisfSigningOptions Record

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfSigningOptions`

Signs the header of a file on save ([`XisfWriteOptions.Signing`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-signing)), with a detached XML signature after the root element, as XISF 1.0 specifies. The key or certificate is given to a constructor; the other settings are set with an object initializer or a `with` expression. They are checked when the options are passed to a save: a setting that cannot sign throws an [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) named `options`.

```csharp
public sealed record XisfSigningOptions : IEquatable<XisfSigningOptions>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfSigningOptions(AsymmetricAlgorithm)`](#eleris-xisfnet-xisfsigningoptions-ctor-system-security-cryptography-asymmetricalgorithm) | Signs with a private key alone; its public key is written in a `KeyValue`. |
| [`XisfSigningOptions(X509Certificate2)`](#eleris-xisfnet-xisfsigningoptions-ctor-system-security-cryptography-x509certificates-x509certificate2) | Signs with the private key of a certificate; the certificate is written in an `X509Data`. |

## Properties

| Member | Description |
| --- | --- |
| [`Certificate`](#eleris-xisfnet-xisfsigningoptions-certificate) | The certificate written in `KeyInfo`, or null. |
| [`HashAlgorithm`](#eleris-xisfnet-xisfsigningoptions-hashalgorithm) | The hash of the digest and of the signature: SHA-256 (the default), SHA-384 or SHA-512. |
| [`PrivateKey`](#eleris-xisfnet-xisfsigningoptions-privatekey) | The private key that signs, or null when it is the one of [`XisfSigningOptions.Certificate`](#eleris-xisfnet-xisfsigningoptions-certificate). |
| [`RootId`](#eleris-xisfnet-xisfsigningoptions-rootid) | The `id` written on the root element, which the reference points to. |
| [`UseCanonicalXml10`](#eleris-xisfnet-xisfsigningoptions-usecanonicalxml10) | The canonicalization of `SignedInfo`: Canonical XML 1.1 (`http://www.w3.org/2006/12/xml-c14n11`, the default, as in the example of the specification) or Canonical XML 1.0 (`http://www.w3.org/TR/2001/REC-xml-c14n-20010315`), for verifiers that do not know 1.1. |

## Constructor details

<a id="eleris-xisfnet-xisfsigningoptions-ctor-system-security-cryptography-asymmetricalgorithm"></a>
### `XisfSigningOptions(AsymmetricAlgorithm)`

Signs with a private key alone; its public key is written in a `KeyValue`. The key stays yours.

```csharp
public XisfSigningOptions(AsymmetricAlgorithm privateKey)
```

**Parameters**

- `privateKey` — An [`RSA`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.rsa) key (at least 2048 bits) or an [`ECDsa`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.ecdsa) key on P-256, P-384 or P-521.

<a id="eleris-xisfnet-xisfsigningoptions-ctor-system-security-cryptography-x509certificates-x509certificate2"></a>
### `XisfSigningOptions(X509Certificate2)`

Signs with the private key of a certificate; the certificate is written in an `X509Data`. The certificate stays yours: keep it alive until the save is done. Its private key is taken for each save and released after it.

```csharp
public XisfSigningOptions(X509Certificate2 certificate)
```

**Parameters**

- `certificate` — A certificate with an RSA or ECDSA private key.

## Property details

<a id="eleris-xisfnet-xisfsigningoptions-certificate"></a>
### `Certificate`

The certificate written in `KeyInfo`, or null.

```csharp
public X509Certificate2? Certificate { get; }
```

<a id="eleris-xisfnet-xisfsigningoptions-hashalgorithm"></a>
### `HashAlgorithm`

The hash of the digest and of the signature: SHA-256 (the default), SHA-384 or SHA-512.

```csharp
public HashAlgorithmName HashAlgorithm { get; init; }
```

<a id="eleris-xisfnet-xisfsigningoptions-privatekey"></a>
### `PrivateKey`

The private key that signs, or null when it is the one of [`XisfSigningOptions.Certificate`](#eleris-xisfnet-xisfsigningoptions-certificate).

```csharp
public AsymmetricAlgorithm? PrivateKey { get; }
```

<a id="eleris-xisfnet-xisfsigningoptions-rootid"></a>
### `RootId`

The `id` written on the root element, which the reference points to. The default is the one of the specification.

```csharp
public string RootId { get; init; }
```

<a id="eleris-xisfnet-xisfsigningoptions-usecanonicalxml10"></a>
### `UseCanonicalXml10`

The canonicalization of `SignedInfo`: Canonical XML 1.1 (`http://www.w3.org/2006/12/xml-c14n11`, the default, as in the example of the specification) or Canonical XML 1.0 (`http://www.w3.org/TR/2001/REC-xml-c14n-20010315`), for verifiers that do not know 1.1. Both give the same bytes for an XISF header.

```csharp
public bool UseCanonicalXml10 { get; init; }
```
