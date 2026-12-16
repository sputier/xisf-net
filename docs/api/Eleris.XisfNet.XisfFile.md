# XisfFile Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfFile`

An XISF unit: a monolithic file (`.xisf`), or the header file (`.xish`) of a distributed unit whose blocks are in other files or resources; its images, its standalone properties and its metadata.

[`XisfFile.Open`](#eleris-xisfnet-xisffile-open-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) reads the header and keeps the file open: the pixels are read when asked for, and the file must be disposed. [`XisfFile.Read`](#eleris-xisfnet-xisffile-read-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) reads everything into memory and keeps nothing open. `new XisfFile()` starts an empty file, to fill and [`XisfFile.Save`](#eleris-xisfnet-xisffile-save-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken).

```csharp
public sealed class XisfFile : IDisposable
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfFile()`](#eleris-xisfnet-xisffile-ctor) | Creates an empty file. |

## Properties

| Member | Description |
| --- | --- |
| [`HeaderComments`](#eleris-xisfnet-xisffile-headercomments) | The comments around the root element of the header read, such as the one that names the program that wrote the file. |
| [`HeaderDocument`](#eleris-xisfnet-xisffile-headerdocument) | The XML header as read, or null for a file created in memory. |
| [`HeaderSize`](#eleris-xisfnet-xisffile-headersize) | The size of the XML header of the file read, in bytes; 0 for a file created in memory. |
| [`Images`](#eleris-xisfnet-xisffile-images) | The images, in the order of the file. |
| [`Metadata`](#eleris-xisfnet-xisffile-metadata) | The properties of the `Metadata` element (`XISF:CreationTime`, `XISF:CreatorApplication`...). |
| [`Namespaces`](#eleris-xisfnet-xisffile-namespaces) | The namespaces declared on the root element of the header read, by prefix (the default namespace has the prefix ""). |
| [`Properties`](#eleris-xisfnet-xisffile-properties) | The standalone properties: the `Property` elements that are children of the root element. |
| [`Signature`](#eleris-xisfnet-xisffile-signature) | The XML signature of the header read, or null when it has none (or for a file created in memory). |
| [`UnknownElements`](#eleris-xisfnet-xisffile-unknownelements) | The children of the root element that this version of the library does not interpret. |
| [`Version`](#eleris-xisfnet-xisffile-version) | The version of XISF of the file: always `1.0`, the only one there is. |

## Methods

| Member | Description |
| --- | --- |
| [`Dispose()`](#eleris-xisfnet-xisffile-dispose) | Closes the file this instance reads its pixels from, if any, and the external files and resources of a distributed unit. |
| [`Open(Stream, XisfReadOptions, CancellationToken)`](#eleris-xisfnet-xisffile-open-system-io-stream-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) | Opens a file from a stream that can seek: reads its header and the values of its properties now, and reads the pixels from the stream when they are asked for. |
| [`Open(string, XisfReadOptions, CancellationToken)`](#eleris-xisfnet-xisffile-open-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) | Opens a file on disk: reads its header and the values of its properties now, and keeps the file open to read the pixels of its images when they are asked for. |
| [`OpenAsync(Stream, XisfReadOptions, CancellationToken)`](#eleris-xisfnet-xisffile-openasync-system-io-stream-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) | The asynchronous version of [`XisfFile.Open`](#eleris-xisfnet-xisffile-open-system-io-stream-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken). |
| [`OpenAsync(string, XisfReadOptions, CancellationToken)`](#eleris-xisfnet-xisffile-openasync-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) | The asynchronous version of [`XisfFile.Open`](#eleris-xisfnet-xisffile-open-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken). |
| [`Read(Stream, XisfReadOptions, CancellationToken)`](#eleris-xisfnet-xisffile-read-system-io-stream-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) | Reads a whole file from a stream into memory (see [`XisfFile.Read`](#eleris-xisfnet-xisffile-read-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken)). |
| [`Read(string, XisfReadOptions, CancellationToken)`](#eleris-xisfnet-xisffile-read-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) | Reads a whole file into memory: the header, the properties and the pixels of every image, with their checksums verified. |
| [`ReadAsync(Stream, XisfReadOptions, CancellationToken)`](#eleris-xisfnet-xisffile-readasync-system-io-stream-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) | The asynchronous version of [`XisfFile.Read`](#eleris-xisfnet-xisffile-read-system-io-stream-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken). |
| [`ReadAsync(string, XisfReadOptions, CancellationToken)`](#eleris-xisfnet-xisffile-readasync-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) | The asynchronous version of [`XisfFile.Read`](#eleris-xisfnet-xisffile-read-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken). |
| [`Save(Stream, XisfWriteOptions, CancellationToken)`](#eleris-xisfnet-xisffile-save-system-io-stream-eleris-xisfnet-xisfwriteoptions-system-threading-cancellationtoken) | Writes the file to a stream, from its current position. |
| [`Save(string, XisfWriteOptions, XisfSaveMode, CancellationToken)`](#eleris-xisfnet-xisffile-save-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken) | Writes the file to a path. |
| [`SaveAsync(Stream, XisfWriteOptions, CancellationToken)`](#eleris-xisfnet-xisffile-saveasync-system-io-stream-eleris-xisfnet-xisfwriteoptions-system-threading-cancellationtoken) | The asynchronous version of [`XisfFile.Save`](#eleris-xisfnet-xisffile-save-system-io-stream-eleris-xisfnet-xisfwriteoptions-system-threading-cancellationtoken). |
| [`SaveAsync(string, XisfWriteOptions, XisfSaveMode, CancellationToken)`](#eleris-xisfnet-xisffile-saveasync-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken) | The asynchronous version of [`XisfFile.Save`](#eleris-xisfnet-xisffile-save-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken). |
| [`SaveDistributed(string, XisfWriteOptions, XisfSaveMode, CancellationToken)`](#eleris-xisfnet-xisffile-savedistributed-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken) | Writes the file as a distributed unit: a header file at `headerPath` (`.xish` by convention), and a data blocks file next to it, of the same name with the extension `.xisb`, that holds every block too large to be inline. |
| [`SaveDistributedAsync(string, XisfWriteOptions, XisfSaveMode, CancellationToken)`](#eleris-xisfnet-xisffile-savedistributedasync-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken) | The asynchronous version of [`XisfFile.SaveDistributed`](#eleris-xisfnet-xisffile-savedistributed-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken). |
| [`VerifySignature(XisfSignatureVerificationOptions)`](#eleris-xisfnet-xisffile-verifysignature-eleris-xisfnet-xisfsignatureverificationoptions) | Verifies the XML signature of the header read: its structure, that its reference covers the root element with allowed transforms only, the digest, the signature value, that every data block outside the header has a checksum, then trust. |

## Constructor details

<a id="eleris-xisfnet-xisffile-ctor"></a>
### `XisfFile()`

Creates an empty file.

```csharp
public XisfFile()
```

## Property details

<a id="eleris-xisfnet-xisffile-headercomments"></a>
### `HeaderComments`

The comments around the root element of the header read, such as the one that names the program that wrote the file.

```csharp
public IReadOnlyList<string> HeaderComments { get; }
```

<a id="eleris-xisfnet-xisffile-headerdocument"></a>
### `HeaderDocument`

The XML header as read, or null for a file created in memory. It is the document the file was built from: changing it changes nothing, the header written by a save is built from the objects of the file.

```csharp
public XDocument? HeaderDocument { get; }
```

<a id="eleris-xisfnet-xisffile-headersize"></a>
### `HeaderSize`

The size of the XML header of the file read, in bytes; 0 for a file created in memory.

```csharp
public int HeaderSize { get; }
```

<a id="eleris-xisfnet-xisffile-images"></a>
### `Images`

The images, in the order of the file. Adding or setting a null image throws an [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception).

```csharp
public IList<XisfImage> Images { get; }
```

<a id="eleris-xisfnet-xisffile-metadata"></a>
### `Metadata`

The properties of the `Metadata` element (`XISF:CreationTime`, `XISF:CreatorApplication`...). A save writes them with the ones it sets: creation time, creator application, module and operating system, block alignment and inline size.

```csharp
public XisfPropertyCollection Metadata { get; }
```

<a id="eleris-xisfnet-xisffile-namespaces"></a>
### `Namespaces`

The namespaces declared on the root element of the header read, by prefix (the default namespace has the prefix "").

```csharp
public IReadOnlyDictionary<string, string> Namespaces { get; }
```

<a id="eleris-xisfnet-xisffile-properties"></a>
### `Properties`

The standalone properties: the `Property` elements that are children of the root element.

```csharp
public XisfPropertyCollection Properties { get; }
```

<a id="eleris-xisfnet-xisffile-signature"></a>
### `Signature`

The XML signature of the header read, or null when it has none (or for a file created in memory). Reading never checks it: see [`XisfFile.VerifySignature`](#eleris-xisfnet-xisffile-verifysignature-eleris-xisfnet-xisfsignatureverificationoptions). A save does not write it back, since it signs the header read; set [`XisfWriteOptions.Signing`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-signing) to sign the header written.

```csharp
public XisfSignature? Signature { get; }
```

<a id="eleris-xisfnet-xisffile-unknownelements"></a>
### `UnknownElements`

The children of the root element that this version of the library does not interpret. A `Reference` is not one of them: it is replaced by a copy of the element it points to (see the documentation of the files). They are written back as they were, with their data blocks. Adding or setting a null element throws an [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception).

```csharp
public IList<XElement> UnknownElements { get; }
```

<a id="eleris-xisfnet-xisffile-version"></a>
### `Version`

The version of XISF of the file: always `1.0`, the only one there is.

```csharp
public string Version { get; }
```

## Method details

<a id="eleris-xisfnet-xisffile-dispose"></a>
### `Dispose()`

Closes the file this instance reads its pixels from, if any, and the external files and resources of a distributed unit. Images read on demand can no longer be read after.

```csharp
public void Dispose()
```

<a id="eleris-xisfnet-xisffile-open-system-io-stream-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken"></a>
### `Open(Stream, XisfReadOptions, CancellationToken)`

Opens a file from a stream that can seek: reads its header and the values of its properties now, and reads the pixels from the stream when they are asked for. The file starts at the current position of the stream. The stream stays yours: keep it open while the file is used, and close it after.

```csharp
public static XisfFile Open(Stream stream, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
```

**Parameters**

- `stream` — A readable, seekable stream.
- `options` — The limits and checks of the reading, or null for the defaults.
- `cancellationToken` — Stops the reading of the header and of the values of the properties.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `stream` is null.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `stream` cannot read or cannot seek (use `Read`).
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A limit of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or the options contradict each other.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses say more: [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md) for a limit of `options` exceeded, [`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md) and [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md) for a damaged block, [`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md) for a block of a distributed unit that cannot be reached, [`XisfSignatureException`](Eleris.XisfNet.XisfSignatureException.md) for a signature refused by [`XisfReadOptions.RequireValidSignature`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-requirevalidsignature).
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The stream fails.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-open-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken"></a>
### `Open(string, XisfReadOptions, CancellationToken)`

Opens a file on disk: reads its header and the values of its properties now, and keeps the file open to read the pixels of its images when they are asked for. Dispose the file when done.

```csharp
public static XisfFile Open(string path, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
```

**Parameters**

- `path` — The path of the file.
- `options` — The limits and checks of the reading, or null for the defaults.
- `cancellationToken` — Stops the reading of the header and of the values of the properties.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `path` is null.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A limit of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or the options contradict each other.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses say more: [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md) for a limit of `options` exceeded, [`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md) and [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md) for a damaged block, [`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md) for a block of a distributed unit that cannot be reached, [`XisfSignatureException`](Eleris.XisfNet.XisfSignatureException.md) for a signature refused by [`XisfReadOptions.RequireValidSignature`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-requirevalidsignature).
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file cannot be found or read ([`FileNotFoundException`](https://learn.microsoft.com/dotnet/api/system.io.filenotfoundexception)...).
- [`UnauthorizedAccessException`](https://learn.microsoft.com/dotnet/api/system.unauthorizedaccessexception) — The file cannot be opened for reading.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-openasync-system-io-stream-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken"></a>
### `OpenAsync(Stream, XisfReadOptions, CancellationToken)`

The asynchronous version of [`XisfFile.Open`](#eleris-xisfnet-xisffile-open-system-io-stream-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken).

```csharp
public static Task<XisfFile> OpenAsync(Stream stream, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
```

**Parameters**

- `stream` — A readable, seekable stream.
- `options` — The limits and checks of the reading, or null for the defaults.
- `cancellationToken` — Stops the reading.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `stream` is null.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `stream` cannot read or cannot seek (use `Read`).
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A limit of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or the options contradict each other.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses say more: [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md) for a limit of `options` exceeded, [`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md) and [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md) for a damaged block, [`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md) for a block of a distributed unit that cannot be reached, [`XisfSignatureException`](Eleris.XisfNet.XisfSignatureException.md) for a signature refused by [`XisfReadOptions.RequireValidSignature`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-requirevalidsignature).
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The stream fails.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-openasync-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken"></a>
### `OpenAsync(string, XisfReadOptions, CancellationToken)`

The asynchronous version of [`XisfFile.Open`](#eleris-xisfnet-xisffile-open-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken).

```csharp
public static Task<XisfFile> OpenAsync(string path, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
```

**Parameters**

- `path` — The path of the file.
- `options` — The limits and checks of the reading, or null for the defaults.
- `cancellationToken` — Stops the reading.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `path` is null.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A limit of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or the options contradict each other.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses say more: [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md) for a limit of `options` exceeded, [`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md) and [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md) for a damaged block, [`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md) for a block of a distributed unit that cannot be reached, [`XisfSignatureException`](Eleris.XisfNet.XisfSignatureException.md) for a signature refused by [`XisfReadOptions.RequireValidSignature`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-requirevalidsignature).
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file cannot be found or read ([`FileNotFoundException`](https://learn.microsoft.com/dotnet/api/system.io.filenotfoundexception)...).
- [`UnauthorizedAccessException`](https://learn.microsoft.com/dotnet/api/system.unauthorizedaccessexception) — The file cannot be opened for reading.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-read-system-io-stream-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken"></a>
### `Read(Stream, XisfReadOptions, CancellationToken)`

Reads a whole file from a stream into memory (see [`XisfFile.Read`](#eleris-xisfnet-xisffile-read-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken)). A stream that can seek is read from its current position; one that cannot is copied first, up to [`XisfReadOptions.MaxInputBytes`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-maxinputbytes). The stream stays yours and is not closed.

```csharp
public static XisfFile Read(Stream stream, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
```

**Parameters**

- `stream` — A readable stream.
- `options` — The limits and checks of the reading, or null for the defaults.
- `cancellationToken` — Stops the reading.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `stream` is null.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `stream` cannot read.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A limit of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or the options contradict each other.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses say more: [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md) for a limit of `options` exceeded, [`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md) and [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md) for a damaged block, [`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md) for a block of a distributed unit that cannot be reached, [`XisfSignatureException`](Eleris.XisfNet.XisfSignatureException.md) for a signature refused by [`XisfReadOptions.RequireValidSignature`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-requirevalidsignature).
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The stream fails.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-read-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken"></a>
### `Read(string, XisfReadOptions, CancellationToken)`

Reads a whole file into memory: the header, the properties and the pixels of every image, with their checksums verified. Nothing stays open; disposing the result is not needed. Each data block must fit in an array (2 GB).

```csharp
public static XisfFile Read(string path, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
```

**Parameters**

- `path` — The path of the file.
- `options` — The limits and checks of the reading, or null for the defaults.
- `cancellationToken` — Stops the reading.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `path` is null.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A limit of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or the options contradict each other.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses say more: [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md) for a limit of `options` exceeded, [`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md) and [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md) for a damaged block, [`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md) for a block of a distributed unit that cannot be reached, [`XisfSignatureException`](Eleris.XisfNet.XisfSignatureException.md) for a signature refused by [`XisfReadOptions.RequireValidSignature`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-requirevalidsignature).
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file cannot be found or read ([`FileNotFoundException`](https://learn.microsoft.com/dotnet/api/system.io.filenotfoundexception)...).
- [`UnauthorizedAccessException`](https://learn.microsoft.com/dotnet/api/system.unauthorizedaccessexception) — The file cannot be opened for reading.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-readasync-system-io-stream-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken"></a>
### `ReadAsync(Stream, XisfReadOptions, CancellationToken)`

The asynchronous version of [`XisfFile.Read`](#eleris-xisfnet-xisffile-read-system-io-stream-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken).

```csharp
public static Task<XisfFile> ReadAsync(Stream stream, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
```

**Parameters**

- `stream` — A readable stream.
- `options` — The limits and checks of the reading, or null for the defaults.
- `cancellationToken` — Stops the reading.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `stream` is null.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `stream` cannot read.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A limit of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or the options contradict each other.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses say more: [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md) for a limit of `options` exceeded, [`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md) and [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md) for a damaged block, [`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md) for a block of a distributed unit that cannot be reached, [`XisfSignatureException`](Eleris.XisfNet.XisfSignatureException.md) for a signature refused by [`XisfReadOptions.RequireValidSignature`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-requirevalidsignature).
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The stream fails.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-readasync-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken"></a>
### `ReadAsync(string, XisfReadOptions, CancellationToken)`

The asynchronous version of [`XisfFile.Read`](#eleris-xisfnet-xisffile-read-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken).

```csharp
public static Task<XisfFile> ReadAsync(string path, XisfReadOptions? options = null, CancellationToken cancellationToken = default)
```

**Parameters**

- `path` — The path of the file.
- `options` — The limits and checks of the reading, or null for the defaults.
- `cancellationToken` — Stops the reading.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `path` is null.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A limit of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or the options contradict each other.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The data is not a valid XISF file (monolithic, or the header of a distributed unit). The subclasses say more: [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md) for a limit of `options` exceeded, [`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md) and [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md) for a damaged block, [`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md) for a block of a distributed unit that cannot be reached, [`XisfSignatureException`](Eleris.XisfNet.XisfSignatureException.md) for a signature refused by [`XisfReadOptions.RequireValidSignature`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-requirevalidsignature).
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file cannot be found or read ([`FileNotFoundException`](https://learn.microsoft.com/dotnet/api/system.io.filenotfoundexception)...).
- [`UnauthorizedAccessException`](https://learn.microsoft.com/dotnet/api/system.unauthorizedaccessexception) — The file cannot be opened for reading.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-save-system-io-stream-eleris-xisfnet-xisfwriteoptions-system-threading-cancellationtoken"></a>
### `Save(Stream, XisfWriteOptions, CancellationToken)`

Writes the file to a stream, from its current position. The stream does not need to seek, and stays open. A file opened with [`XisfFile.Open`](#eleris-xisfnet-xisffile-open-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) reads its pixels from its own file while it is written.

```csharp
public void Save(Stream stream, XisfWriteOptions? options = null, CancellationToken cancellationToken = default)
```

**Parameters**

- `stream` — A writable stream.
- `options` — The checksums, alignment and inline size of the blocks, or null for the defaults.
- `cancellationToken` — Stops the writing; the stream may then hold the beginning of the file.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `stream` is null.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `stream` cannot write.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A value of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or its [`XisfWriteOptions.Signing`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-signing) cannot sign.
- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — The file cannot be written as XISF 1.0 requires: an image `Id`, `Uuid`, `ImageType` or `Offset` read from a file outside the specification, two images with the same id, a table in the metadata, an RGB working space whose primaries define none, or a text that XML 1.0 cannot hold. Values read from a file are kept as read; correct them before saving.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The pixels of an image opened with `Open` cannot be read to be written (see [`XisfImage.ReadPixels`](Eleris.XisfNet.XisfImage.md#eleris-xisfnet-xisfimage-readpixels-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken)).
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The stream fails.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-save-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken"></a>
### `Save(string, XisfWriteOptions, XisfSaveMode, CancellationToken)`

Writes the file to a path. The file is first written to a temporary file next to the target, flushed to the disk, then moved over the target: a failure or a cancellation leaves the target as it was, and no temporary file. Saving over the file this instance was opened from is allowed: its pixels are first loaded into memory.

```csharp
public void Save(string path, XisfWriteOptions? options = null, XisfSaveMode mode = XisfSaveMode.Overwrite, CancellationToken cancellationToken = default)
```

**Parameters**

- `path` — The path of the file to write.
- `options` — The checksums, alignment and inline size of the blocks, or null for the defaults.
- `mode` — Whether an existing file is replaced (the default) or the save fails with [`XisfFileExistsException`](Eleris.XisfNet.XisfFileExistsException.md).
- `cancellationToken` — Stops the writing.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `path` is null.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `mode` is not a defined value.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A value of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or its [`XisfWriteOptions.Signing`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-signing) cannot sign.
- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — The file cannot be written as XISF 1.0 requires: an image `Id`, `Uuid`, `ImageType` or `Offset` read from a file outside the specification, two images with the same id, a table in the metadata, an RGB working space whose primaries define none, or a text that XML 1.0 cannot hold. Values read from a file are kept as read; correct them before saving.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The pixels of an image opened with `Open` cannot be read to be written (see [`XisfImage.ReadPixels`](Eleris.XisfNet.XisfImage.md#eleris-xisfnet-xisfimage-readpixels-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken)).
- [`XisfFileExistsException`](Eleris.XisfNet.XisfFileExistsException.md) — `mode` is [`XisfSaveMode.CreateNew`](Eleris.XisfNet.XisfSaveMode.md#eleris-xisfnet-xisfsavemode-createnew) and something exists at the path.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file cannot be written; the target is left as it was.
- [`UnauthorizedAccessException`](https://learn.microsoft.com/dotnet/api/system.unauthorizedaccessexception) — The file cannot be written; the target is left as it was.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-saveasync-system-io-stream-eleris-xisfnet-xisfwriteoptions-system-threading-cancellationtoken"></a>
### `SaveAsync(Stream, XisfWriteOptions, CancellationToken)`

The asynchronous version of [`XisfFile.Save`](#eleris-xisfnet-xisffile-save-system-io-stream-eleris-xisfnet-xisfwriteoptions-system-threading-cancellationtoken).

```csharp
public Task SaveAsync(Stream stream, XisfWriteOptions? options = null, CancellationToken cancellationToken = default)
```

**Parameters**

- `stream` — A writable stream.
- `options` — The checksums, alignment and inline size of the blocks, or null for the defaults.
- `cancellationToken` — Stops the writing.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `stream` is null.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `stream` cannot write.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A value of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or its [`XisfWriteOptions.Signing`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-signing) cannot sign.
- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — The file cannot be written as XISF 1.0 requires: an image `Id`, `Uuid`, `ImageType` or `Offset` read from a file outside the specification, two images with the same id, a table in the metadata, an RGB working space whose primaries define none, or a text that XML 1.0 cannot hold. Values read from a file are kept as read; correct them before saving.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The pixels of an image opened with `Open` cannot be read to be written (see [`XisfImage.ReadPixels`](Eleris.XisfNet.XisfImage.md#eleris-xisfnet-xisfimage-readpixels-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken)).
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The stream fails.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-saveasync-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken"></a>
### `SaveAsync(string, XisfWriteOptions, XisfSaveMode, CancellationToken)`

The asynchronous version of [`XisfFile.Save`](#eleris-xisfnet-xisffile-save-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken).

```csharp
public Task SaveAsync(string path, XisfWriteOptions? options = null, XisfSaveMode mode = XisfSaveMode.Overwrite, CancellationToken cancellationToken = default)
```

**Parameters**

- `path` — The path of the file to write.
- `options` — The checksums, alignment and inline size of the blocks, or null for the defaults.
- `mode` — Whether an existing file is replaced (the default) or the save fails with [`XisfFileExistsException`](Eleris.XisfNet.XisfFileExistsException.md).
- `cancellationToken` — Stops the writing.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `path` is null.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `mode` is not a defined value.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A value of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or its [`XisfWriteOptions.Signing`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-signing) cannot sign.
- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — The file cannot be written as XISF 1.0 requires: an image `Id`, `Uuid`, `ImageType` or `Offset` read from a file outside the specification, two images with the same id, a table in the metadata, an RGB working space whose primaries define none, or a text that XML 1.0 cannot hold. Values read from a file are kept as read; correct them before saving.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The pixels of an image opened with `Open` cannot be read to be written (see [`XisfImage.ReadPixels`](Eleris.XisfNet.XisfImage.md#eleris-xisfnet-xisfimage-readpixels-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken)).
- [`XisfFileExistsException`](Eleris.XisfNet.XisfFileExistsException.md) — `mode` is [`XisfSaveMode.CreateNew`](Eleris.XisfNet.XisfSaveMode.md#eleris-xisfnet-xisfsavemode-createnew) and something exists at the path.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file cannot be written; the target is left as it was.
- [`UnauthorizedAccessException`](https://learn.microsoft.com/dotnet/api/system.unauthorizedaccessexception) — The file cannot be written; the target is left as it was.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-savedistributed-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken"></a>
### `SaveDistributed(string, XisfWriteOptions, XisfSaveMode, CancellationToken)`

Writes the file as a distributed unit: a header file at `headerPath` (`.xish` by convention), and a data blocks file next to it, of the same name with the extension `.xisb`, that holds every block too large to be inline. The header points to each block as `path(@header_dir/name.xisb):id`, so the two files can be moved together.

Both files are first written to temporary files next to their targets, flushed to the disk, then moved in place, the data blocks file first. If moving the header fails, the previous data blocks file is put back. Each block has a random unique id: a header and a data blocks file that do not go together find no block, rather than wrong ones. Saving over the unit this instance was opened from is allowed: its pixels are first loaded into memory.

```csharp
public void SaveDistributed(string headerPath, XisfWriteOptions? options = null, XisfSaveMode mode = XisfSaveMode.Overwrite, CancellationToken cancellationToken = default)
```

**Parameters**

- `headerPath` — The path of the header file to write. The data blocks file is written next to it.
- `options` — The checksums, alignment and inline size of the blocks, or null for the defaults. The alignment applies to the blocks in the data blocks file.
- `mode` — Whether existing files are replaced (the default) or the save fails with [`XisfFileExistsException`](Eleris.XisfNet.XisfFileExistsException.md) when either file exists.
- `cancellationToken` — Stops the writing.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `headerPath` is null.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The header path ends with `.xisb`, the extension of the data blocks file, or the name of the data blocks file cannot be written in a `path(...)` location.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `mode` is not a defined value.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A value of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or its [`XisfWriteOptions.Signing`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-signing) cannot sign.
- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — The file cannot be written as XISF 1.0 requires: an image `Id`, `Uuid`, `ImageType` or `Offset` read from a file outside the specification, two images with the same id, a table in the metadata, an RGB working space whose primaries define none, or a text that XML 1.0 cannot hold. Values read from a file are kept as read; correct them before saving.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The pixels of an image opened with `Open` cannot be read to be written (see [`XisfImage.ReadPixels`](Eleris.XisfNet.XisfImage.md#eleris-xisfnet-xisfimage-readpixels-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken)).
- [`XisfFileExistsException`](Eleris.XisfNet.XisfFileExistsException.md) — `mode` is [`XisfSaveMode.CreateNew`](Eleris.XisfNet.XisfSaveMode.md#eleris-xisfnet-xisfsavemode-createnew) and either file exists.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file cannot be written; the target is left as it was.
- [`UnauthorizedAccessException`](https://learn.microsoft.com/dotnet/api/system.unauthorizedaccessexception) — The file cannot be written; the target is left as it was.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-savedistributedasync-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken"></a>
### `SaveDistributedAsync(string, XisfWriteOptions, XisfSaveMode, CancellationToken)`

The asynchronous version of [`XisfFile.SaveDistributed`](#eleris-xisfnet-xisffile-savedistributed-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken).

```csharp
public Task SaveDistributedAsync(string headerPath, XisfWriteOptions? options = null, XisfSaveMode mode = XisfSaveMode.Overwrite, CancellationToken cancellationToken = default)
```

**Parameters**

- `headerPath` — The path of the header file to write. The data blocks file is written next to it.
- `options` — The checksums, alignment and inline size of the blocks, or null for the defaults.
- `mode` — Whether existing files are replaced (the default) or the save fails with [`XisfFileExistsException`](Eleris.XisfNet.XisfFileExistsException.md).
- `cancellationToken` — Stops the writing.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `headerPath` is null.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The header path ends with `.xisb`, the extension of the data blocks file, or the name of the data blocks file cannot be written in a `path(...)` location.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `mode` is not a defined value.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A value of `options` is out of its range (an [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception)), or its [`XisfWriteOptions.Signing`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-signing) cannot sign.
- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — The file cannot be written as XISF 1.0 requires: an image `Id`, `Uuid`, `ImageType` or `Offset` read from a file outside the specification, two images with the same id, a table in the metadata, an RGB working space whose primaries define none, or a text that XML 1.0 cannot hold. Values read from a file are kept as read; correct them before saving.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The pixels of an image opened with `Open` cannot be read to be written (see [`XisfImage.ReadPixels`](Eleris.XisfNet.XisfImage.md#eleris-xisfnet-xisfimage-readpixels-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken)).
- [`XisfFileExistsException`](Eleris.XisfNet.XisfFileExistsException.md) — `mode` is [`XisfSaveMode.CreateNew`](Eleris.XisfNet.XisfSaveMode.md#eleris-xisfnet-xisfsavemode-createnew) and either file exists.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file cannot be written; the target is left as it was.
- [`UnauthorizedAccessException`](https://learn.microsoft.com/dotnet/api/system.unauthorizedaccessexception) — The file cannot be written; the target is left as it was.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisffile-verifysignature-eleris-xisfnet-xisfsignatureverificationoptions"></a>
### `VerifySignature(XisfSignatureVerificationOptions)`

Verifies the XML signature of the header read: its structure, that its reference covers the root element with allowed transforms only, the digest, the signature value, that every data block outside the header has a checksum, then trust. The checksums themselves are verified when the blocks are read ([`XisfReadOptions.VerifyChecksums`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-verifychecksums), on by default): a valid signature vouches for the pixels only through them.

Trust is the caller's: give the expected key in [`XisfSignatureVerificationOptions.PublicKey`](Eleris.XisfNet.XisfSignatureVerificationOptions.md#eleris-xisfnet-xisfsignatureverificationoptions-publickey), or decide about the key of the file in [`XisfSignatureVerificationOptions.TrustValidator`](Eleris.XisfNet.XisfSignatureVerificationOptions.md#eleris-xisfnet-xisfsignatureverificationoptions-trustvalidator). Without either, a correct signature is [`XisfSignatureStatus.Untrusted`](Eleris.XisfNet.XisfSignatureStatus.md#eleris-xisfnet-xisfsignaturestatus-untrusted), never [`XisfSignatureStatus.Valid`](Eleris.XisfNet.XisfSignatureStatus.md#eleris-xisfnet-xisfsignaturestatus-valid). The library builds no certificate chain.

```csharp
public XisfSignatureVerificationResult VerifySignature(XisfSignatureVerificationOptions? options = null)
```

**Parameters**

- `options` — The key, the trust validator and the algorithms accepted, or null for the defaults.

**Returns**

The outcome; [`XisfSignatureStatus.NotSigned`](Eleris.XisfNet.XisfSignatureStatus.md#eleris-xisfnet-xisfsignaturestatus-notsigned) when the header has no signature. A signature that does not verify is an outcome, not an exception.

**Exceptions**

- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — [`XisfSignatureVerificationOptions.MinKeySize`](Eleris.XisfNet.XisfSignatureVerificationOptions.md#eleris-xisfnet-xisfsignatureverificationoptions-minkeysize) is below 1024.
