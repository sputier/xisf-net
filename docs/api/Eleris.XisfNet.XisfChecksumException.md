# XisfChecksumException Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `Exception` → [`XisfException`](Eleris.XisfNet.XisfException.md) → `XisfChecksumException`

Thrown when the checksum of a data block does not match its content: the file is damaged.

```csharp
public sealed class XisfChecksumException : XisfException
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfChecksumException(string, XisfChecksumAlgorithm, string, string)`](#eleris-xisfnet-xisfchecksumexception-ctor-system-string-eleris-xisfnet-xisfchecksumalgorithm-system-string-system-string) | Creates the exception for a block whose digest does not match. |

## Properties

| Member | Description |
| --- | --- |
| [`Actual`](#eleris-xisfnet-xisfchecksumexception-actual) | The digest of the data, in lowercase hexadecimal. |
| [`Algorithm`](#eleris-xisfnet-xisfchecksumexception-algorithm) | The algorithm named by the `checksum` attribute. |
| [`Expected`](#eleris-xisfnet-xisfchecksumexception-expected) | The digest written in the file, in lowercase hexadecimal. |

## Constructor details

<a id="eleris-xisfnet-xisfchecksumexception-ctor-system-string-eleris-xisfnet-xisfchecksumalgorithm-system-string-system-string"></a>
### `XisfChecksumException(string, XisfChecksumAlgorithm, string, string)`

Creates the exception for a block whose digest does not match.

```csharp
public XisfChecksumException(string message, XisfChecksumAlgorithm algorithm, string expected, string actual)
```

**Parameters**

- `message` — The message that describes the error.
- `algorithm` — The algorithm named by the `checksum` attribute.
- `expected` — The digest written in the file, in lowercase hexadecimal.
- `actual` — The digest of the data, in lowercase hexadecimal.

## Property details

<a id="eleris-xisfnet-xisfchecksumexception-actual"></a>
### `Actual`

The digest of the data, in lowercase hexadecimal.

```csharp
public string Actual { get; }
```

<a id="eleris-xisfnet-xisfchecksumexception-algorithm"></a>
### `Algorithm`

The algorithm named by the `checksum` attribute.

```csharp
public XisfChecksumAlgorithm Algorithm { get; }
```

<a id="eleris-xisfnet-xisfchecksumexception-expected"></a>
### `Expected`

The digest written in the file, in lowercase hexadecimal.

```csharp
public string Expected { get; }
```
