# XisfFileExistsException Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `Exception` → `SystemException` → `IOException` → `XisfFileExistsException`

Thrown by a save in [`XisfSaveMode.CreateNew`](Eleris.XisfNet.XisfSaveMode.md#eleris-xisfnet-xisfsavemode-createnew) mode when something already exists at the target path. Nothing was replaced and no temporary file is left behind. It is an [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception); catch it by its type.

```csharp
public sealed class XisfFileExistsException : IOException
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfFileExistsException(string)`](#eleris-xisfnet-xisffileexistsexception-ctor-system-string) | Creates the exception for a path. |
| [`XisfFileExistsException(string, Exception)`](#eleris-xisfnet-xisffileexistsexception-ctor-system-string-system-exception) | Creates the exception for a path, with the exception that reported the problem. |

## Properties

| Member | Description |
| --- | --- |
| [`FileName`](#eleris-xisfnet-xisffileexistsexception-filename) | The full path of the file that exists. |

## Constructor details

<a id="eleris-xisfnet-xisffileexistsexception-ctor-system-string"></a>
### `XisfFileExistsException(string)`

Creates the exception for a path.

```csharp
public XisfFileExistsException(string fileName)
```

**Parameters**

- `fileName` — The full path of the file that exists.

<a id="eleris-xisfnet-xisffileexistsexception-ctor-system-string-system-exception"></a>
### `XisfFileExistsException(string, Exception)`

Creates the exception for a path, with the exception that reported the problem.

```csharp
public XisfFileExistsException(string fileName, Exception? innerException)
```

**Parameters**

- `fileName` — The full path of the file that exists.
- `innerException` — The exception that reported the problem, or null.

## Property details

<a id="eleris-xisfnet-xisffileexistsexception-filename"></a>
### `FileName`

The full path of the file that exists.

```csharp
public string FileName { get; }
```
