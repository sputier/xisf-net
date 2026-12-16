# XisfException Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `Exception` → `XisfException`

Thrown when data does not conform to the XISF 1.0 specification: a bad signature, a truncated file, an invalid XML header, a data block outside the file, inconsistent attributes. It is the base of the other exceptions of the library that describe a file.

```csharp
public class XisfException : Exception
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfException(string)`](#eleris-xisfnet-xisfexception-ctor-system-string) | Creates the exception with a message. |
| [`XisfException(string, Exception)`](#eleris-xisfnet-xisfexception-ctor-system-string-system-exception) | Creates the exception with a message and the exception that caused it. |

## Constructor details

<a id="eleris-xisfnet-xisfexception-ctor-system-string"></a>
### `XisfException(string)`

Creates the exception with a message.

```csharp
public XisfException(string message)
```

**Parameters**

- `message` — The message that describes the error. A message longer than 1024 characters is shortened in the middle, and its control, separator and format characters are escaped.

<a id="eleris-xisfnet-xisfexception-ctor-system-string-system-exception"></a>
### `XisfException(string, Exception)`

Creates the exception with a message and the exception that caused it.

```csharp
public XisfException(string message, Exception innerException)
```

**Parameters**

- `message` — The message that describes the error, shortened and escaped as by [`XisfException`](#eleris-xisfnet-xisfexception-ctor-system-string).
- `innerException` — The exception that caused this one.
