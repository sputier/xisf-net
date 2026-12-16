# XisfSignature Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfSignature`

The XML signature of a header, as read: its algorithms and the keys it carries. Reading a file never checks a signature; call [`XisfFile.VerifySignature`](Eleris.XisfNet.XisfFile.md#eleris-xisfnet-xisffile-verifysignature-eleris-xisfnet-xisfsignatureverificationoptions) or set [`XisfReadOptions.RequireValidSignature`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-requirevalidsignature).

```csharp
public sealed class XisfSignature
```

## Properties

| Member | Description |
| --- | --- |
| [`CanonicalizationMethod`](#eleris-xisfnet-xisfsignature-canonicalizationmethod) | The algorithm identifier of the canonicalization of `SignedInfo`, such as `http://www.w3.org/2006/12/xml-c14n11`. |
| [`CertificateCount`](#eleris-xisfnet-xisfsignature-certificatecount) | The number of X.509 certificates in `KeyInfo`. |
| [`HasKeyValue`](#eleris-xisfnet-xisfsignature-haskeyvalue) | Whether `KeyInfo` holds a public key in a `KeyValue` (RSA, DSA or EC) that the library reads. |
| [`Placement`](#eleris-xisfnet-xisfsignature-placement) | Where the signature is: after the root element (the form of XISF) or inside it. |
| [`References`](#eleris-xisfnet-xisfsignature-references) | The references of `SignedInfo`. |
| [`SignatureMethod`](#eleris-xisfnet-xisfsignature-signaturemethod) | The algorithm identifier of the signature, such as `http://www.w3.org/2001/04/xmldsig-more#rsa-sha256`. |
| [`StructureError`](#eleris-xisfnet-xisfsignature-structureerror) | Why the `Signature` element does not have the structure of an XML signature, or null when it has. |

## Methods

| Member | Description |
| --- | --- |
| [`GetCertificates()`](#eleris-xisfnet-xisfsignature-getcertificates) | The X.509 certificates of `KeyInfo`, in the order of the file, each new and owned by the caller (dispose them). |
| [`GetElement()`](#eleris-xisfnet-xisfsignature-getelement) | A new copy of the `Signature` element at each call. |

## Property details

<a id="eleris-xisfnet-xisfsignature-canonicalizationmethod"></a>
### `CanonicalizationMethod`

The algorithm identifier of the canonicalization of `SignedInfo`, such as `http://www.w3.org/2006/12/xml-c14n11`.

```csharp
public string? CanonicalizationMethod { get; }
```

<a id="eleris-xisfnet-xisfsignature-certificatecount"></a>
### `CertificateCount`

The number of X.509 certificates in `KeyInfo`.

```csharp
public int CertificateCount { get; }
```

<a id="eleris-xisfnet-xisfsignature-haskeyvalue"></a>
### `HasKeyValue`

Whether `KeyInfo` holds a public key in a `KeyValue` (RSA, DSA or EC) that the library reads.

```csharp
public bool HasKeyValue { get; }
```

<a id="eleris-xisfnet-xisfsignature-placement"></a>
### `Placement`

Where the signature is: after the root element (the form of XISF) or inside it.

```csharp
public XisfSignaturePlacement Placement { get; }
```

<a id="eleris-xisfnet-xisfsignature-references"></a>
### `References`

The references of `SignedInfo`.

```csharp
public IReadOnlyList<XisfSignatureReference> References { get; }
```

<a id="eleris-xisfnet-xisfsignature-signaturemethod"></a>
### `SignatureMethod`

The algorithm identifier of the signature, such as `http://www.w3.org/2001/04/xmldsig-more#rsa-sha256`.

```csharp
public string? SignatureMethod { get; }
```

<a id="eleris-xisfnet-xisfsignature-structureerror"></a>
### `StructureError`

Why the `Signature` element does not have the structure of an XML signature, or null when it has. A malformed signature can never be verified.

```csharp
public string? StructureError { get; }
```

## Method details

<a id="eleris-xisfnet-xisfsignature-getcertificates"></a>
### `GetCertificates()`

The X.509 certificates of `KeyInfo`, in the order of the file, each new and owned by the caller (dispose them). Nothing is said about them: whether they are trusted, valid or revoked is for the caller to decide. A certificate that cannot be decoded is left out.

```csharp
public X509Certificate2Collection GetCertificates()
```

<a id="eleris-xisfnet-xisfsignature-getelement"></a>
### `GetElement()`

A new copy of the `Signature` element at each call. Changing it changes nothing.

```csharp
public XElement GetElement()
```
