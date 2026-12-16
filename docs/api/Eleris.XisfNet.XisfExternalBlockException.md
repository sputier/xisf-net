# XisfExternalBlockException Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `Exception` → [`XisfException`](Eleris.XisfNet.XisfException.md) → `XisfExternalBlockException`

Thrown when the data block of a distributed unit, in another file (`location="path(...)"`) or another resource (`location="url(...)"`), cannot be reached: a path that leads outside the directories allowed by [`XisfReadOptions.AllowedBlockDirectories`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-allowedblockdirectories), a URL without [`XisfReadOptions.UrlResolver`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-urlresolver), a file that does not exist or cannot be opened. The header of the unit was read; only the blocks that need the resource are unavailable.

```csharp
public sealed class XisfExternalBlockException : XisfException
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfExternalBlockException(string, string)`](#eleris-xisfnet-xisfexternalblockexception-ctor-system-string-system-string) | Creates the exception for a reference. |
| [`XisfExternalBlockException(string, string, Exception)`](#eleris-xisfnet-xisfexternalblockexception-ctor-system-string-system-string-system-exception) | Creates the exception for a reference, with the exception that caused it. |

## Properties

| Member | Description |
| --- | --- |
| [`Reference`](#eleris-xisfnet-xisfexternalblockexception-reference) | The path or URL of the `location` attribute, as written in the header. |

## Constructor details

<a id="eleris-xisfnet-xisfexternalblockexception-ctor-system-string-system-string"></a>
### `XisfExternalBlockException(string, string)`

Creates the exception for a reference.

```csharp
public XisfExternalBlockException(string message, string reference)
```

**Parameters**

- `message` — The message that describes the error.
- `reference` — The path or URL of the `location` attribute, as written.

<a id="eleris-xisfnet-xisfexternalblockexception-ctor-system-string-system-string-system-exception"></a>
### `XisfExternalBlockException(string, string, Exception)`

Creates the exception for a reference, with the exception that caused it.

```csharp
public XisfExternalBlockException(string message, string reference, Exception innerException)
```

**Parameters**

- `message` — The message that describes the error.
- `reference` — The path or URL of the `location` attribute, as written.
- `innerException` — The exception that caused this one.

## Property details

<a id="eleris-xisfnet-xisfexternalblockexception-reference"></a>
### `Reference`

The path or URL of the `location` attribute, as written in the header.

```csharp
public string Reference { get; }
```
