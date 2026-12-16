# XisfSignatureException Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `Exception` → [`XisfException`](Eleris.XisfNet.XisfException.md) → `XisfSignatureException`

Thrown by a read with [`XisfReadOptions.RequireValidSignature`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-requirevalidsignature) when the signature of the file is not valid.

```csharp
public sealed class XisfSignatureException : XisfException
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfSignatureException(XisfSignatureVerificationResult)`](#eleris-xisfnet-xisfsignatureexception-ctor-eleris-xisfnet-xisfsignatureverificationresult) | Creates the exception for a result. |

## Properties

| Member | Description |
| --- | --- |
| [`Result`](#eleris-xisfnet-xisfsignatureexception-result) | The result of the verification. |

## Constructor details

<a id="eleris-xisfnet-xisfsignatureexception-ctor-eleris-xisfnet-xisfsignatureverificationresult"></a>
### `XisfSignatureException(XisfSignatureVerificationResult)`

Creates the exception for a result.

```csharp
public XisfSignatureException(XisfSignatureVerificationResult result)
```

**Parameters**

- `result` — The result of the verification.

## Property details

<a id="eleris-xisfnet-xisfsignatureexception-result"></a>
### `Result`

The result of the verification.

```csharp
public XisfSignatureVerificationResult Result { get; }
```
