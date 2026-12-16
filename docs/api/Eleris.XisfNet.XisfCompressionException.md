# XisfCompressionException Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `Exception` → [`XisfException`](Eleris.XisfNet.XisfException.md) → `XisfCompressionException`

Thrown when the data of a compressed block cannot be decompressed: the data is malformed (the file is damaged), or the `compression` attribute names a codec that XISF 1.0 does not define or that this version does not implement. Such a block makes its own data unavailable, not the file: the rest is read, and a save copies the block as it was stored. It is an [`XisfException`](Eleris.XisfNet.XisfException.md), so code that catches the errors of a file catches it too.

```csharp
public sealed class XisfCompressionException : XisfException
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfCompressionException(string)`](#eleris-xisfnet-xisfcompressionexception-ctor-system-string) | Creates the exception with a message. |
| [`XisfCompressionException(string, Exception)`](#eleris-xisfnet-xisfcompressionexception-ctor-system-string-system-exception) | Creates the exception with a message and the exception that caused it. |

## Constructor details

<a id="eleris-xisfnet-xisfcompressionexception-ctor-system-string"></a>
### `XisfCompressionException(string)`

Creates the exception with a message.

```csharp
public XisfCompressionException(string message)
```

**Parameters**

- `message` — The message that describes the error.

<a id="eleris-xisfnet-xisfcompressionexception-ctor-system-string-system-exception"></a>
### `XisfCompressionException(string, Exception)`

Creates the exception with a message and the exception that caused it.

```csharp
public XisfCompressionException(string message, Exception innerException)
```

**Parameters**

- `message` — The message that describes the error.
- `innerException` — The exception that caused this one.
