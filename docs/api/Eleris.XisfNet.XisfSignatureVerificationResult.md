# XisfSignatureVerificationResult Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfSignatureVerificationResult`

The result of the verification of a signature.

```csharp
public sealed class XisfSignatureVerificationResult
```

## Properties

| Member | Description |
| --- | --- |
| [`Failure`](#eleris-xisfnet-xisfsignatureverificationresult-failure) | Why the signature is not valid; [`XisfSignatureFailure.None`](Eleris.XisfNet.XisfSignatureFailure.md#eleris-xisfnet-xisfsignaturefailure-none) when it is. |
| [`IsValid`](#eleris-xisfnet-xisfsignatureverificationresult-isvalid) | Whether the signature is [`XisfSignatureStatus.Valid`](Eleris.XisfNet.XisfSignatureStatus.md#eleris-xisfnet-xisfsignaturestatus-valid): checked, and with a trusted key. |
| [`KeySource`](#eleris-xisfnet-xisfsignatureverificationresult-keysource) | Where the key that checked the signature came from; [`XisfSignatureKeySource.None`](Eleris.XisfNet.XisfSignatureKeySource.md#eleris-xisfnet-xisfsignaturekeysource-none) when no key did. |
| [`Message`](#eleris-xisfnet-xisfsignatureverificationresult-message) | A description of the outcome, for a person. |
| [`Status`](#eleris-xisfnet-xisfsignatureverificationresult-status) | The outcome. |

## Methods

| Member | Description |
| --- | --- |
| [`GetSignerCertificate()`](#eleris-xisfnet-xisfsignatureverificationresult-getsignercertificate) | The certificate whose key checked the signature, when it came from a certificate, or null. |
| [`ToString()`](#eleris-xisfnet-xisfsignatureverificationresult-tostring) | A text for display: the status and the message. |

## Property details

<a id="eleris-xisfnet-xisfsignatureverificationresult-failure"></a>
### `Failure`

Why the signature is not valid; [`XisfSignatureFailure.None`](Eleris.XisfNet.XisfSignatureFailure.md#eleris-xisfnet-xisfsignaturefailure-none) when it is.

```csharp
public XisfSignatureFailure Failure { get; }
```

<a id="eleris-xisfnet-xisfsignatureverificationresult-isvalid"></a>
### `IsValid`

Whether the signature is [`XisfSignatureStatus.Valid`](Eleris.XisfNet.XisfSignatureStatus.md#eleris-xisfnet-xisfsignaturestatus-valid): checked, and with a trusted key.

```csharp
public bool IsValid { get; }
```

<a id="eleris-xisfnet-xisfsignatureverificationresult-keysource"></a>
### `KeySource`

Where the key that checked the signature came from; [`XisfSignatureKeySource.None`](Eleris.XisfNet.XisfSignatureKeySource.md#eleris-xisfnet-xisfsignaturekeysource-none) when no key did.

```csharp
public XisfSignatureKeySource KeySource { get; }
```

<a id="eleris-xisfnet-xisfsignatureverificationresult-message"></a>
### `Message`

A description of the outcome, for a person.

```csharp
public string Message { get; }
```

<a id="eleris-xisfnet-xisfsignatureverificationresult-status"></a>
### `Status`

The outcome.

```csharp
public XisfSignatureStatus Status { get; }
```

## Method details

<a id="eleris-xisfnet-xisfsignatureverificationresult-getsignercertificate"></a>
### `GetSignerCertificate()`

The certificate whose key checked the signature, when it came from a certificate, or null. A new object at each call, owned by the caller (dispose it).

```csharp
public X509Certificate2? GetSignerCertificate()
```

<a id="eleris-xisfnet-xisfsignatureverificationresult-tostring"></a>
### `ToString()`

A text for display: the status and the message.

```csharp
public override string ToString()
```
