# XisfReadOptions Record

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfReadOptions`

Options of [`XisfFile.Open`](Eleris.XisfNet.XisfFile.md#eleris-xisfnet-xisffile-open-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken), [`XisfFile.Read`](Eleris.XisfNet.XisfFile.md#eleris-xisfnet-xisffile-read-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) and their overloads. The limits protect a program from the files it reads: every size announced by a file is checked against them before anything is allocated for it. The defaults are safe without options: the sizes of blocks and images are large, so that the masters of PixInsight open (an uncompressed block is bound by the size of the file anyway), while what a few bytes can make the reader allocate is capped: the decompression ratio of a compressed block, and the header (its size, depth, references, tables, block index and external files). [`XisfReadOptions.Untrusted`](#eleris-xisfnet-xisfreadoptions-untrusted) also bounds the sizes, for files you do not control. Set the options with an object initializer, or derive them from [`XisfReadOptions.Default`](#eleris-xisfnet-xisfreadoptions-default) or [`XisfReadOptions.Untrusted`](#eleris-xisfnet-xisfreadoptions-untrusted) with a `with` expression. They are checked when they are passed to a method: a value out of its range throws an [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) named `options`.

```csharp
public sealed record XisfReadOptions : IEquatable<XisfReadOptions>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfReadOptions()`](#eleris-xisfnet-xisfreadoptions-ctor) | Options with the default values, the same as [`XisfReadOptions.Default`](#eleris-xisfnet-xisfreadoptions-default). |

## Properties

| Member | Description |
| --- | --- |
| [`AllowedBlockDirectories`](#eleris-xisfnet-xisfreadoptions-allowedblockdirectories) | The directories, besides the one of the header, from which the `path(...)` locations of a distributed unit may be read. |
| [`Default`](#eleris-xisfnet-xisfreadoptions-default) | The default options. |
| [`MaxBlockIndexElements`](#eleris-xisfnet-xisfreadoptions-maxblockindexelements) | The most elements read from the block index of an XISF data blocks file (`.xisb`), free elements included; it also bounds the number of nodes of the index. |
| [`MaxBlockSize`](#eleris-xisfnet-xisfreadoptions-maxblocksize) | The largest data block that is held in memory at once, in bytes: an inline or embedded block, a compressed block, the uncompressed size of a compressed block, a property value, and every block loaded by `Read`. |
| [`MaxDecompressionRatio`](#eleris-xisfnet-xisfreadoptions-maxdecompressionratio) | The largest ratio between the decompressed size of compressed blocks and their compressed size, so that a few bytes cannot make the reader allocate a lot: a block whose decompressed size exceeds this many times its stored size (all its sub-blocks together) is refused with an [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md) before anything is allocated for it, and so are the compressed blocks of a file together: the blocks that the reads of one file decompress, each counted once by the first read that needs it, may not exceed this many times their stored bytes (which count for at most the size of the file). |
| [`MaxExternalResources`](#eleris-xisfnet-xisfreadoptions-maxexternalresources) | The most external files and resources of a distributed unit open at once: a header that points to more distinct files cannot exhaust the file handles of the process. |
| [`MaxHeaderSize`](#eleris-xisfnet-xisfreadoptions-maxheadersize) | The largest XML header, in bytes. |
| [`MaxInputBytes`](#eleris-xisfnet-xisfreadoptions-maxinputbytes) | The most bytes taken from a stream that cannot seek, which `Read(Stream)` copies into memory. |
| [`MaxPixelCount`](#eleris-xisfnet-xisfreadoptions-maxpixelcount) | The largest number of samples (pixels times channels) of an image. |
| [`MaxReferenceExpansion`](#eleris-xisfnet-xisfreadoptions-maxreferenceexpansion) | The most characters that resolving the `Reference` elements of the header may add to it, counting every copy of a referenced element (its names, attribute values and text, and a small fixed weight per element). |
| [`MaxTableCells`](#eleris-xisfnet-xisfreadoptions-maxtablecells) | The most cells of the tables of a file (`Table` elements, section 11.3), all tables together. |
| [`MaxTotalDecodedBytes`](#eleris-xisfnet-xisfreadoptions-maxtotaldecodedbytes) | The most bytes that the blocks of one file may hold in memory together: the values of the properties, and every block that `Read` loads (with the compressed bytes of a compressed block). |
| [`MaxXmlDepth`](#eleris-xisfnet-xisfreadoptions-maxxmldepth) | The deepest nesting of elements accepted in the XML header, refused as soon as the parser reaches it. |
| [`RequireValidSignature`](#eleris-xisfnet-xisfreadoptions-requirevalidsignature) | Whether the read fails with an [`XisfSignatureException`](Eleris.XisfNet.XisfSignatureException.md) unless the header is signed and its signature is [`XisfSignatureStatus.Valid`](Eleris.XisfNet.XisfSignatureStatus.md#eleris-xisfnet-xisfsignaturestatus-valid), checked with [`XisfReadOptions.SignatureVerification`](#eleris-xisfnet-xisfreadoptions-signatureverification), before any data block is read. |
| [`SignatureVerification`](#eleris-xisfnet-xisfreadoptions-signatureverification) | The key, trust validator and algorithms of the check of [`XisfReadOptions.RequireValidSignature`](#eleris-xisfnet-xisfreadoptions-requirevalidsignature); null for the defaults. |
| [`Untrusted`](#eleris-xisfnet-xisfreadoptions-untrusted) | Limits for files that you do not control. |
| [`UrlResolver`](#eleris-xisfnet-xisfreadoptions-urlresolver) | Fetches the resources of the `url(...)` locations of a distributed unit. |
| [`VerifyChecksums`](#eleris-xisfnet-xisfreadoptions-verifychecksums) | Whether the `checksum` attribute of a data block is checked when the block is read. |

## Constructor details

<a id="eleris-xisfnet-xisfreadoptions-ctor"></a>
### `XisfReadOptions()`

Options with the default values, the same as [`XisfReadOptions.Default`](#eleris-xisfnet-xisfreadoptions-default).

```csharp
public XisfReadOptions()
```

## Property details

<a id="eleris-xisfnet-xisfreadoptions-allowedblockdirectories"></a>
### `AllowedBlockDirectories`

The directories, besides the one of the header, from which the `path(...)` locations of a distributed unit may be read. By default (null or empty), a block path must stay inside the directory of the header file (or its subdirectories): a path that goes up (`..`), an absolute path elsewhere, a network (UNC) path or a link that leads out of it is refused with an [`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md). Device paths (`\\.\`, `\\?\`) and reserved Windows names (`CON`, `NUL`...) are always refused. Each directory must be a fully qualified path.

```csharp
public IReadOnlyList<string>? AllowedBlockDirectories { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-default"></a>
### `Default`

The default options. The sizes are as large as .NET allows (2 GB per block, 4 GiB for the blocks of a file), the header is bounded (4 MiB, 32 levels, 4 Mi characters added by references, 256 Ki table cells, 4096 block index elements, 16 external files) and a compressed blocks of a file may not decompress to more than 1000 times their stored size, each and all together, above 16 MiB. A limit exceeded throws an [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md) that names it; raise it with `XisfReadOptions.Default with { MaxXmlDepth = 64 }`.

```csharp
public static XisfReadOptions Default { get; }
```

<a id="eleris-xisfnet-xisfreadoptions-maxblockindexelements"></a>
### `MaxBlockIndexElements`

The most elements read from the block index of an XISF data blocks file (`.xisb`), free elements included; it also bounds the number of nodes of the index. The default is 4096.

```csharp
public int MaxBlockIndexElements { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-maxblocksize"></a>
### `MaxBlockSize`

The largest data block that is held in memory at once, in bytes: an inline or embedded block, a compressed block, the uncompressed size of a compressed block, a property value, and every block loaded by `Read`. The default is [`Array.MaxLength`](https://learn.microsoft.com/dotnet/api/system.array), the size of the largest .NET array. The pixels of an uncompressed image attached to a file opened with `Open` are read in chunks and are not bound by it.

```csharp
public long MaxBlockSize { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-maxdecompressionratio"></a>
### `MaxDecompressionRatio`

The largest ratio between the decompressed size of compressed blocks and their compressed size, so that a few bytes cannot make the reader allocate a lot: a block whose decompressed size exceeds this many times its stored size (all its sub-blocks together) is refused with an [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md) before anything is allocated for it, and so are the compressed blocks of a file together: the blocks that the reads of one file decompress, each counted once by the first read that needs it, may not exceed this many times their stored bytes (which count for at most the size of the file). Up to 16 MiB of decompressed data, a block or the blocks of a file together are never refused by this limit, whatever their ratio. Valid data refused by it is data more compressible than the ratio: an image of a single value compresses with Zstandard by more than 10 000 times, and with zlib or LZ4 by about 1000 and 255 times at most. The default is 1000; zero disables the cap, to read a nearly constant image compressed further.

```csharp
public long MaxDecompressionRatio { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-maxexternalresources"></a>
### `MaxExternalResources`

The most external files and resources of a distributed unit open at once: a header that points to more distinct files cannot exhaust the file handles of the process. `Read` closes the files that hold a single block once it is loaded, so it is bound by the data blocks files only, and so are the property values read by `Open`; the images of a file opened with `Open` keep their files open until it is disposed. The default is 16.

```csharp
public int MaxExternalResources { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-maxheadersize"></a>
### `MaxHeaderSize`

The largest XML header, in bytes. The default is 4 MiB; the header of a PixInsight file with a long processing history is about 1 MiB.

```csharp
public int MaxHeaderSize { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-maxinputbytes"></a>
### `MaxInputBytes`

The most bytes taken from a stream that cannot seek, which `Read(Stream)` copies into memory. The default is [`Array.MaxLength`](https://learn.microsoft.com/dotnet/api/system.array).

```csharp
public long MaxInputBytes { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-maxpixelcount"></a>
### `MaxPixelCount`

The largest number of samples (pixels times channels) of an image. An image that declares more is refused when the file is read. The default is [`Array.MaxLength`](https://learn.microsoft.com/dotnet/api/system.array), the length of the largest array that `ReadPixels` can return.

```csharp
public long MaxPixelCount { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-maxreferenceexpansion"></a>
### `MaxReferenceExpansion`

The most characters that resolving the `Reference` elements of the header may add to it, counting every copy of a referenced element (its names, attribute values and text, and a small fixed weight per element). A header of a few kilobytes cannot make the reader build a tree of gigabytes by pointing many references at one large element. The default is 4 Mi characters.

```csharp
public long MaxReferenceExpansion { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-maxtablecells"></a>
### `MaxTableCells`

The most cells of the tables of a file (`Table` elements, section 11.3), all tables together. Each cell becomes an object in memory: the limit keeps a header made of many small cells, or of References that copy a table many times, from taking more memory than its size suggests. The values in data blocks are also bound by [`XisfReadOptions.MaxTotalDecodedBytes`](#eleris-xisfnet-xisfreadoptions-maxtotaldecodedbytes). The default is 256 Ki cells.

```csharp
public long MaxTableCells { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-maxtotaldecodedbytes"></a>
### `MaxTotalDecodedBytes`

The most bytes that the blocks of one file may hold in memory together: the values of the properties, and every block that `Read` loads (with the compressed bytes of a compressed block). The default is 4 GiB. Reading the pixels of a file opened with `Open` is bound by [`XisfReadOptions.MaxBlockSize`](#eleris-xisfnet-xisfreadoptions-maxblocksize) per call, not by this total; the file also keeps the last unit it decoded to read rows, at most [`XisfReadOptions.MaxBlockSize`](#eleris-xisfnet-xisfreadoptions-maxblocksize) bytes, until it is disposed.

```csharp
public long MaxTotalDecodedBytes { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-maxxmldepth"></a>
### `MaxXmlDepth`

The deepest nesting of elements accepted in the XML header, refused as soon as the parser reaches it. XISF headers use 4 or 5 levels; the default is 32.

```csharp
public int MaxXmlDepth { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-requirevalidsignature"></a>
### `RequireValidSignature`

Whether the read fails with an [`XisfSignatureException`](Eleris.XisfNet.XisfSignatureException.md) unless the header is signed and its signature is [`XisfSignatureStatus.Valid`](Eleris.XisfNet.XisfSignatureStatus.md#eleris-xisfnet-xisfsignaturestatus-valid), checked with [`XisfReadOptions.SignatureVerification`](#eleris-xisfnet-xisfreadoptions-signatureverification), before any data block is read. Since valid needs a trusted key, set [`XisfSignatureVerificationOptions.PublicKey`](Eleris.XisfNet.XisfSignatureVerificationOptions.md#eleris-xisfnet-xisfsignatureverificationoptions-publickey) or [`XisfSignatureVerificationOptions.TrustValidator`](Eleris.XisfNet.XisfSignatureVerificationOptions.md#eleris-xisfnet-xisfsignatureverificationoptions-trustvalidator) there. It needs [`XisfReadOptions.VerifyChecksums`](#eleris-xisfnet-xisfreadoptions-verifychecksums). False by default.

```csharp
public bool RequireValidSignature { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-signatureverification"></a>
### `SignatureVerification`

The key, trust validator and algorithms of the check of [`XisfReadOptions.RequireValidSignature`](#eleris-xisfnet-xisfreadoptions-requirevalidsignature); null for the defaults.

```csharp
public XisfSignatureVerificationOptions? SignatureVerification { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-untrusted"></a>
### `Untrusted`

Limits for files that you do not control. The sizes are far below the default too, and every limit bounds the memory and the time of a read by a figure that does not depend on what the file announces: at most 256 MiB for a block, 512 MiB for the blocks of a file together, and, through [`XisfReadOptions.MaxDecompressionRatio`](#eleris-xisfnet-xisfreadoptions-maxdecompressionratio), a block that decompresses to more than 16 MiB must not exceed 1000 times its compressed size. The values are 4 MiB for [`XisfReadOptions.MaxHeaderSize`](#eleris-xisfnet-xisfreadoptions-maxheadersize), 32 for [`XisfReadOptions.MaxXmlDepth`](#eleris-xisfnet-xisfreadoptions-maxxmldepth), 256 MiB for [`XisfReadOptions.MaxBlockSize`](#eleris-xisfnet-xisfreadoptions-maxblocksize) and [`XisfReadOptions.MaxInputBytes`](#eleris-xisfnet-xisfreadoptions-maxinputbytes), 128 Mi samples for [`XisfReadOptions.MaxPixelCount`](#eleris-xisfnet-xisfreadoptions-maxpixelcount) (a monochrome image of 61 megapixels with 16 bits per sample fits), 512 MiB for [`XisfReadOptions.MaxTotalDecodedBytes`](#eleris-xisfnet-xisfreadoptions-maxtotaldecodedbytes), 4096 for [`XisfReadOptions.MaxBlockIndexElements`](#eleris-xisfnet-xisfreadoptions-maxblockindexelements), 16 for [`XisfReadOptions.MaxExternalResources`](#eleris-xisfnet-xisfreadoptions-maxexternalresources), 4 Mi characters for [`XisfReadOptions.MaxReferenceExpansion`](#eleris-xisfnet-xisfreadoptions-maxreferenceexpansion) and 256 Ki cells for [`XisfReadOptions.MaxTableCells`](#eleris-xisfnet-xisfreadoptions-maxtablecells). Checksums are verified. An image of more than 128 Mi samples, a block of more than 256 MiB or an extremely compressible image of more than 16 MiB (a constant image, for instance) is refused with an [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md): start from this set and raise the limits that your application needs, `XisfReadOptions.Untrusted with { MaxPixelCount = 500_000_000 }`. The signature, the URL resolver and the allowed directories are not set: reading a distributed unit still refuses what leaves its directory.

```csharp
public static XisfReadOptions Untrusted { get; }
```

<a id="eleris-xisfnet-xisfreadoptions-urlresolver"></a>
### `UrlResolver`

Fetches the resources of the `url(...)` locations of a distributed unit. The library never accesses a network or a URL by itself: without a resolver (the default), a block in a URL throws an [`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md) when it is read. The resolver receives an absolute URI, never a `file:` one, and returns a readable stream of the resource, which the library disposes with the file. A stream that cannot seek is copied into memory, up to [`XisfReadOptions.MaxInputBytes`](#eleris-xisfnet-xisfreadoptions-maxinputbytes). The synchronous methods of the library wait for the resolver. The URI comes from the file: check it before fetching it (scheme, host).

```csharp
public Func<Uri, CancellationToken, ValueTask<Stream>>? UrlResolver { get; init; }
```

<a id="eleris-xisfnet-xisfreadoptions-verifychecksums"></a>
### `VerifyChecksums`

Whether the `checksum` attribute of a data block is checked when the block is read. A mismatch throws an [`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md). The default is `true`.

```csharp
public bool VerifyChecksums { get; init; }
```
