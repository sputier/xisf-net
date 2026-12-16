# XisfLimitExceededException Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `Exception` → [`XisfException`](Eleris.XisfNet.XisfException.md) → `XisfLimitExceededException`

Thrown when a file asks for more than a limit of [`XisfReadOptions`](Eleris.XisfNet.XisfReadOptions.md) allows: a header, a data block or an image larger than the limit. The file may be valid: the message names the limit and says how to raise it, and [`XisfLimitExceededException.LimitName`](#eleris-xisfnet-xisflimitexceededexception-limitname) gives its name.

```csharp
public sealed class XisfLimitExceededException : XisfException
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfLimitExceededException(string, string)`](#eleris-xisfnet-xisflimitexceededexception-ctor-system-string-system-string) | Creates the exception for a limit. |

## Properties

| Member | Description |
| --- | --- |
| [`LimitName`](#eleris-xisfnet-xisflimitexceededexception-limitname) | The name of the option of [`XisfReadOptions`](Eleris.XisfNet.XisfReadOptions.md) that was exceeded, such as `MaxHeaderSize`. |

## Constructor details

<a id="eleris-xisfnet-xisflimitexceededexception-ctor-system-string-system-string"></a>
### `XisfLimitExceededException(string, string)`

Creates the exception for a limit. The message is followed by how to raise the limit, with a `with` expression on [`XisfReadOptions.Default`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-default).

```csharp
public XisfLimitExceededException(string message, string limitName)
```

**Parameters**

- `message` — The message that describes the error.
- `limitName` — The name of the option of [`XisfReadOptions`](Eleris.XisfNet.XisfReadOptions.md) that was exceeded.

## Property details

<a id="eleris-xisfnet-xisflimitexceededexception-limitname"></a>
### `LimitName`

The name of the option of [`XisfReadOptions`](Eleris.XisfNet.XisfReadOptions.md) that was exceeded, such as `MaxHeaderSize`.

```csharp
public string LimitName { get; }
```
