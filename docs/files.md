# Files

An XISF 1.0 monolithic file (`.xisf`) holds a signature (`XISF0100`), the length of its XML header, a reserved field, the XML header itself, then the data blocks the header points to. [`XisfFile`](#the-structure-of-a-file) is that file: its images, its standalone properties and its metadata.

## Open or Read

There are two ways to load a file, with different costs.

| | `XisfFile.Open(path or stream)` | `XisfFile.Read(path or stream)` |
| --- | --- | --- |
| Reads at once | The header and the values of the properties | Everything |
| Pixels | Read from the file when asked | Already in memory |
| Memory | Small, whatever the size of the file | The size of the pixels |
| Size limit | None for images read by rows or by channel; 2 GB for one array | 2 GB per block (the size of a .NET array) |
| You must | Dispose the file | Nothing (disposing is harmless) |

`Open` takes a path or a stream that can seek; the stream stays yours and must stay open while the file is used. A stream that cannot seek (a download, a pipe) makes `Open` throw an `ArgumentException` that points to `Read`: the pixels are read when asked for, which needs random access. `Read` takes a path or any readable stream: one that cannot seek is copied into memory first, up to `MaxInputBytes` (an `XisfLimitExceededException` beyond), then read; the stream is read to its end, from its current position, and stays yours. A forward-only reader that would decode the blocks as they pass is not provided: `Read` keeps everything in memory anyway. Both have an asynchronous version, `OpenAsync` and `ReadAsync`, with a `CancellationToken`.

<!-- example: files-open-read -->
```csharp
// Open: the header now, the pixels when asked. Keep the file open as long as its images are used.
using (var file = XisfFile.Open("m42.xisf"))
{
    float[] luminance = file.Images[0].ReadChannel<float>(0);
}

// Read: everything in memory, nothing left open.
XisfFile copy = await XisfFile.ReadAsync(httpStream, cancellationToken: token);
```
<!-- /example -->

After `Dispose`, the images of a file opened with `Open` cannot read their pixels any more (`ObjectDisposedException`). Several images of an opened file can be read at the same time from several threads.

## The structure of a file

| Member | What it holds |
| --- | --- |
| `Images` | The `Image` elements, in order: a file can hold several (PixInsight writes the integration and its rejection maps in one file). See [Images](images.md). |
| `Properties` | The standalone `Property` elements, children of the root. See [Properties](properties.md). |
| `Metadata` | The properties of the `Metadata` element: `XISF:CreationTime`, `XISF:CreatorApplication`... |
| `UnknownElements` | The children of the root that this version does not interpret. They are written back as they were, with their data blocks. A `Reference` is not one of them: see [References](#references). |
| `HeaderSize`, `HeaderComments`, `Namespaces`, `HeaderDocument` | The XML header as read: its size in bytes, its comments, its namespace declarations, and the whole document. |
| `Signature` | The XML signature of the header, or null; `VerifySignature()` checks it. See [Signatures](signatures.md). |

<!-- example: files-structure -->
```csharp
using var file = XisfFile.Open("masterLight.xisf");
Console.WriteLine($"XISF {file.Version}, header of {file.HeaderSize} bytes, {file.Images.Count} images");
Console.WriteLine(file.HeaderComments[0]);                                       // Created with PixInsight software...
Console.WriteLine(file.Metadata.GetValue<string>("XISF:CreatorApplication"));    // PixInsight 1.9.3
```
<!-- /example -->

Elements and attributes that the library does not know never make it fail: they are kept, in `UnknownElements` of the file and of each image, and written back. An attached block of an unknown element is copied to its new place; one whose location cannot be read is dropped when the file is saved, with the whole unknown element that holds it: what would be left of the element could be read as something else. For the same reason, when an unknown optional element of an image (a `Thumbnail`, an `ICCProfile`...) is left out, the unknown elements of its kind that follow it are left out too.

What a save writes back follows the specification, so a few unknown elements make it throw an `InvalidOperationException` that names the rule, until they are removed from `UnknownElements`: an element that XISF does not define inside an image or inside another core element (section 9.5: extensions are children of the root only), an element whose block is in another file (`url(...)` or `path(...)`) in a monolithic file (section 10.2: save a distributed unit instead), and a `Property` element of type `Table` (section 11.1). The hexadecimal digits of an `inline:hex` or embedded hexadecimal block are written in lowercase (section 10.3).

## References

An element of the header can carry a `uid` attribute, and a `<Reference ref="uid"/>` element anywhere else stands for it: this shares a property, a FITS keyword, an ICC profile or any other element between images without writing it twice. The reader replaces each `Reference` by a copy of its target, so the file behaves as if the element were written at the place of the reference.

```xml
<Image id="light" ...>
  <Property id="Observation:Object:Name" type="String" uid="object">M42</Property>
</Image>
<Image id="rejection" ...>
  <Reference ref="object"/>   <!-- rejection.Properties has Observation:Object:Name too -->
</Image>
```

- The target is the element whose `uid` is the `ref` (names are compared as written, spaces around trimmed), wherever it is in the header: in an image, at the root, in the `Metadata`. A target and its references can be in any order. Section 11.13 gives a `Reference` no `uid`, so a reference to a reference cannot be written; one read is followed, for tolerance.
- A reference that points to nothing, a `ref` that is missing, a `uid` that two elements share and a reference that leads back to itself (directly or through other elements) make the file invalid: an `XisfException` that names the `uid` and, for a cycle, the path. A `uid` shared by elements that no reference points to is accepted.
- The work is bounded: the copies may add at most `MaxReferenceExpansion` characters to the header (names, values and text of every copy, plus a small weight per element), so that a small header cannot build a huge tree by chaining references (an `XisfLimitExceededException`), and the nesting stays within `MaxXmlDepth`.
- An attached block of a copied element is shared: its copies point to the same bytes, and are read each in turn. Blocks that overlap without being the same one are still refused.
- `HeaderDocument` is the document as read, with its `Reference` elements. The objects of the file (`Images`, `Properties`...) are built from the resolved header.
- **A save writes the references expanded.** Each copy is written in full where it was, the `Reference` elements are not written, and the `uid` of a copy is dropped, since one identifier names one element. The `uid` of an element that the library does not interpret (`UnknownElements`) is kept on the original. The `uid` attribute of a typed element (property, image, keyword) is not kept: only the file in which it is written needs it. Keeping the sharing on write would mean tracking which object came from which element, and giving the sharing up costs size, not meaning.

Section 11.13 uses `Reference` elements in images, to point to elements defined at the root with a `uid` (`[_a-zA-Z][_a-zA-Z0-9]*`, unique in the unit), and at the root, to repeat an image. This library accepts one wherever an element may be, and resolves it. It identifies targets by `uid` only, not by `id`, which is not unique (every `Property` of a given kind has the same `id` in each image).

## Data blocks

Every block of the file is described by an `XisfDataBlock` (the `DataBlock` of an image or a property): its `Location`, `Position` and `Size`, its `Encoding`, `ByteOrder`, `ChecksumAlgorithm` and `Checksum` (the digest), its `Compression` (an `XisfCompression`, null when the block is not compressed or its codec is not one of XISF 1.0), and the `compression` and `subblocks` attributes as written in `CompressionAttribute` and `SubblocksAttribute`. All the locations of XISF 1.0 are read:

| Location | Where the bytes are |
| --- | --- |
| `inline:base64`, `inline:hex` | The text of the element |
| `embedded` | A `Data` child element, with its `encoding` |
| `attachment:position:size` | After the header, at a position from the start of the file |
| `path(...)`, `url(...)` | Another file or resource of a distributed unit, read safely: see [Distributed units](distributed.md) |

Big-endian blocks (`byteOrder="big"`) are converted to the order of the machine. Checksums (`sha-1`, `sha-256`, `sha-512`, `sha3-256`, `sha3-512`, with or without the hyphen of SHA-1 and SHA-2) are verified when a block is read; a mismatch throws an `XisfChecksumException` that gives the expected and the actual digests. SHA-3 is computed by the system when it can, by the library otherwise (macOS, older systems). Blocks compressed with any codec of XISF 1.0 (`zlib`, `lz4`, `lz4hc`, `zstd` and their `+sh` byte shuffling variants) are decompressed, with their sub-blocks (see [Compression](compression.md)). A codec that XISF does not define throws an `XisfCompressionException` when the data is asked for. Such a block makes its image unavailable, not the file: the rest is read, and a save copies the block as it is stored, with its compression. The `compression` and `subblocks` attributes of an embedded block are on its `Data` element (section 10.6); on the parent element, they are read too. The specification does not say where the `checksum` and `byteOrder` of an embedded block go: they are read from the parent element, else from the `Data` element. The alternate names of sample formats (`Byte`, `UShort`, `UInt`, `Float`, `Double`) are read.

## Saving

`Save` writes the file to a path or a stream; `SaveAsync` does the same with asynchronous I/O. A stream does not need to seek.

<!-- example: files-save -->
```csharp
var options = new XisfWriteOptions
{
    ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256,  // a checksum for every block; None by default, as PixInsight
    BlockAlignment = 4096,                             // attached blocks start at multiples of 4096 bytes (the default)
    MaxInlineBlockSize = 3072,                         // smaller blocks are written in the header, in base64 (the default)
    CreatorApplication = "My Stacker 2.1",             // XISF:CreatorApplication
    Compression = XisfCompression.Zstd,                // compress the pixels (none by default); see Compression
};

file.Save("m42.xisf", options);
```
<!-- /example -->

The writer lays the file out as PixInsight does: the signature, the header length, a reserved field of zeros, the UTF-8 XML header, then each attached block at the next multiple of the alignment, the gaps filled with zeros. The positions of the blocks are written in the header, whose length depends on them: they are computed again until the header fits before the first block. Every block is written little-endian. The header starts with `<?xml version="1.0" encoding="UTF-8"?>`, as section 9.5 requires. A block small enough to be in the header is written `embedded` (a `Data` child element, which carries the `compression` and `subblocks` attributes) when its element has child elements or is an image or a thumbnail, whose pixels cannot be inline (section 11.5); any other small block is written `inline:base64`.

Each save sets these metadata properties, and keeps the others of `Metadata`:

| Property | Value |
| --- | --- |
| `XISF:CreationTime` | The time of the save, in UTC, as a `TimePoint` |
| `XISF:CreatorApplication` | `CreatorApplication` of the options (the name and version of your program, section 11.4.1), `Eleris.XisfNet` and its version by default |
| `XISF:CreatorModule` | `Eleris.XisfNet` and its version |
| `XISF:CreatorOS` | `Windows`, `Linux`, `macOS`... |
| `XISF:BlockAlignmentSize`, `XISF:MaxInlineBlockSize` | The options, as `UInt16` |
| `XISF:CompressionCodecs`, `XISF:CompressionLevel` | When blocks are compressed: the codecs used (such as `zstd+sh`) and, when they are all compressed with one codec at one level, that level on the scale of 1 to 100 (see [Compression](compression.md)) |
| `XISF:ChecksumAlgorithms` | When blocks have checksums: the algorithm (such as `sha-1`) |

The `Metadata` collection of the object is not changed by a save. A save refuses an `XISF:BriefDescription` longer than 256 characters (section 11.4.2) with an `InvalidOperationException`.

### Saving to a path

The file is first written to a temporary file next to the target, flushed to the disk, then moved over the target. A failure or a cancellation leaves the target as it was, and no temporary file. `XisfSaveMode.CreateNew` refuses to replace anything: when something exists at the path, even something created while the file is being written, the save throws an `XisfFileExistsException`, an `IOException` that gives the path in `FileName`.

<!-- example: files-create-new -->
```csharp
try
{
    file.Save("m42-reduced.xisf", mode: XisfSaveMode.CreateNew);
}
catch (XisfFileExistsException e)
{
    Console.WriteLine($"Not replaced: {e.FileName}");
}
```
<!-- /example -->

The temporary file is created with the default permissions of the directory: a replaced file does not keep its permissions or its owner. In `CreateNew` mode the path is claimed by an empty file before the temporary file is moved over it; a process killed in between leaves that empty file.

A file opened with `Open` reads its pixels from its own file while it is written elsewhere: an image of hundreds of megabytes is copied in chunks, not loaded. Saving over the file it was opened from is allowed: its pixels are then loaded into memory first, and the instance keeps working from memory. Saving over a file that another `XisfFile` instance holds open fails on Windows, which does not replace an open file, and leaves it as it was; saving to a stream on a file that is being read is not detected, and must be avoided.

Files opened with `Open` are read through a handle opened for synchronous I/O, which keeps the synchronous reads fast; `ReadPixelsAsync` and the other asynchronous methods then run their reads on the thread pool, as .NET does for every file on Linux and macOS. The calling thread does not wait either way.

## Reading options

`XisfReadOptions` is the optional argument of `Open` and `Read`. The limits protect a program from the files it reads: every size a file announces is checked before anything is allocated for it.

The defaults are safe without options. The sizes of blocks and images stay as large as .NET allows, so that the masters of PixInsight open (blocks of more than 256 MiB, files of more than a gigabyte): an uncompressed block is bound by the size of the file, so it multiplies nothing. What a few bytes can make a read allocate is capped: the compressed blocks of a file may not decompress to more than 1000 times their stored size, each and all together, above 16 MiB (`MaxDecompressionRatio`), and the header is bounded (`MaxHeaderSize` 4 MiB, `MaxXmlDepth` 32, `MaxReferenceExpansion` 4 Mi characters, `MaxTableCells` 256 Ki, `MaxBlockIndexElements` 4096, `MaxExternalResources` 16; a PixInsight header with a long history is about 1.2 MB). A limit exceeded throws an `XisfLimitExceededException` that names the limit in `LimitName` and in its message, with how to raise it:

<!-- example: files-raise-limits -->
```csharp
// A header deeper than 32 levels, or an image of nearly one value compressed more than 1000 times:
var options = XisfReadOptions.Default with { MaxXmlDepth = 64, MaxDecompressionRatio = 0 };
```
<!-- /example -->

### Files you do not control

For a file that comes from elsewhere (an upload, a download, a shared folder), start from `XisfReadOptions.Untrusted`, which also bounds the sizes. [Files you do not control](untrusted-files.md) shows the whole task: the errors to catch, streams, distributed units and signatures.

<!-- example: files-untrusted -->
```csharp
using var file = XisfFile.Open(path, XisfReadOptions.Untrusted);

// Raise only what your application needs; the rest stays.
var wider = XisfReadOptions.Untrusted with { MaxPixelCount = 500_000_000, MaxBlockSize = 1L << 30, MaxTotalDecodedBytes = 2L << 30 };
```
<!-- /example -->

| Option | `Untrusted` | Default |
| --- | --- | --- |
| `MaxHeaderSize` | 4 MiB | 4 MiB |
| `MaxXmlDepth` | 32 | 32 |
| `MaxReferenceExpansion` | 4 Mi characters | 4 Mi characters |
| `MaxTableCells` | 256 Ki | 256 Ki |
| `MaxBlockSize` | 256 MiB | 2 147 483 591 |
| `MaxPixelCount` | 128 Mi samples | 2 147 483 591 |
| `MaxInputBytes` | 256 MiB | 2 147 483 591 |
| `MaxTotalDecodedBytes` | 512 MiB | 4 GiB |
| `MaxBlockIndexElements` | 4096 | 4096 |
| `MaxExternalResources` | 16 | 16 |
| `MaxDecompressionRatio` | 1000 | 1000 |

The checksums are verified, as by default. With `Untrusted`, an image fits when it has at most 128 Mi samples (pixels times channels) and its pixels take at most 256 MiB when they are compressed or loaded by `Read` (an uncompressed image read by `Open` is bound by the size of the file and `MaxPixelCount`): a monochrome image of 61 megapixels with 16 bits per sample (8 000 by 7 600 pixels), or a 4 096 by 4 096 colour image of 32-bit floats. A larger image is refused with an `XisfLimitExceededException`: raise `MaxPixelCount` and `MaxBlockSize` together, as above. What a file can still make a read allocate is bounded by the figures of [Reliability and limits](reliability.md#memory-and-time).

`MaxDecompressionRatio` bounds how many times larger than their stored bytes the compressed blocks of a file may decompress. It is what ties the memory that reading a file takes to the size of the file: without it, a block of 20 KB can announce 2 GB, and a file of 400 KB of tiny blocks can announce 16 MiB per block, 4 GiB in all. What it refuses, exactly:

- A block is refused, with an `XisfLimitExceededException` whose `LimitName` is `MaxDecompressionRatio`, when its decompressed size is more than 16 MiB and more than 1000 times its stored size (all its sub-blocks together, shuffling or not).
- The compressed blocks of a file are refused together the same way: the blocks that the reads of one file decompress, counted once each however often they are read, may not decompress to more than 16 MiB and more than 1000 times their stored bytes, all together. A block is counted before anything is allocated for it, by the first read that needs it: `Read` counts all the blocks of the images held in the file first and refuses the file before it decompresses any of them (the values of properties, read with the header, are counted as they are read, and the blocks in other files of a distributed unit as they are reached); after `Open`, the read that would exceed the ratio is refused and the others go on. Reading an image again counts nothing more. The stored bytes counted never exceed the size of the file (of each file of a distributed unit, whatever the link it is reached by, and of the header for inline and embedded blocks): blocks that share bytes, through `Reference` elements, overlapping regions or several links to one file, add their decompressed sizes but not stored bytes that the unit does not have. A `url(...)` resource counts on its own, since its bytes are fetched for it.
- Up to 16 MiB of decompressed data in all, nothing is refused by the ratio, whatever it is. That memory is small, and small calibration frames (constant or nearly so) are the likeliest to compress by more than 1000 times.
- A valid file is refused only when its data is that compressible: one image of more than 16 MiB, or several images of more than 16 MiB together, that are nearly constant. An image of one value of 32 MiB (4096 by 4096 pixels of 16 bits) is 255 times its size with LZ4 and LZ4HC (the most they can do) and is read, about 1028 times with zlib (the most is 1032) and about 32 000 times with Zstandard, and both are refused. A real image, with noise, compresses 1.5 to 4 times. Set `MaxDecompressionRatio` to 0 to accept such images and keep the other limits, or to a higher ratio.
- The ratio is not checked for blocks that are not compressed: their size is checked against the file.

### All the options

| Option | Default | Meaning |
| --- | --- | --- |
| `MaxHeaderSize` | 4 MiB | The largest XML header. The header of a PixInsight file with a long processing history is about 1 MiB. |
| `MaxBlockSize` | 2 147 483 591 | The largest block held in memory at once: inline, embedded and compressed blocks, uncompressed sizes, property values, and every block loaded by `Read`. |
| `MaxPixelCount` | 2 147 483 591 | The most samples (pixels times channels) of an image, checked when the header is read. |
| `MaxInputBytes` | 2 147 483 591 | `Read` of a stream that cannot seek: the most bytes copied from it. |
| `MaxTotalDecodedBytes` | 4 GiB | The most bytes the blocks of one file hold in memory together: the property values, and every block that `Read` loads (with the compressed bytes of compressed blocks). Reading the pixels of a file opened with `Open` is bound by `MaxBlockSize` per call instead. |
| `MaxXmlDepth` | 32 | The deepest nesting of elements in the XML header, refused as soon as it is reached, while the header is parsed. XISF headers use 4 or 5 levels. |
| `VerifyChecksums` | `true` | Whether the checksums of the blocks are verified. |
| `UrlResolver` | null | Fetches the `url(...)` blocks of a distributed unit; the library never fetches a URL by itself. See [URLs](distributed.md#urls). |
| `AllowedBlockDirectories` | null | The directories, besides the one of the header, from which `path(...)` blocks may be read. See [Paths allowed](distributed.md#paths-allowed). |
| `MaxBlockIndexElements` | 4096 | The most elements (and nodes) read from the block index of a data blocks file. |
| `MaxExternalResources` | 16 | The most external files and resources of a distributed unit open at once. |
| `MaxReferenceExpansion` | 4 Mi | The most characters that resolving the `Reference` elements may add to the header, every copy counted. See [References](#references). |
| `MaxTableCells` | 256 Ki | The most cells of all the tables of the file, copies made by references included. See [Tables](tables.md). |
| `MaxDecompressionRatio` | 1000 | The most times their stored size that the compressed blocks of a file, each and all together, may decompress to, above 16 MiB; 0 means no cap, to read a nearly constant image compressed further. See [above](#files-you-do-not-control). |
| `RequireValidSignature` | `false` | Whether the read fails with an `XisfSignatureException` unless the header is signed and its signature is valid, checked before any data block is read. It needs `VerifyChecksums`. See [Signatures](signatures.md). |
| `SignatureVerification` | null | The key, trust validator and algorithms of the check of `RequireValidSignature`; null for the defaults of `XisfSignatureVerificationOptions`. |

The options are checked when they are passed to `Open` or `Read`: a value out of its range, or options that contradict each other (`RequireValidSignature` without `VerifyChecksums`, a `MinKeySize` below 1024), throw an `ArgumentException` (or `ArgumentOutOfRangeException`) named `options`, before the file is touched.

<!-- example: files-careful -->
```csharp
var careful = new XisfReadOptions { MaxHeaderSize = 4 << 20, MaxBlockSize = 512 << 20, MaxPixelCount = 100_000_000 };
using var file = XisfFile.Open(path, careful);
```
<!-- /example -->

## Errors

| Situation | Exception |
| --- | --- |
| A file that is not valid XISF: bad signature, truncated file, invalid XML, a block outside the file or overlapping another, inconsistent attributes | `XisfException` |
| A block whose checksum does not match | `XisfChecksumException` (an `XisfException`) |
| Compressed data that does not decompress, or a codec that XISF 1.0 does not define | `XisfCompressionException` (an `XisfException`) |
| A size beyond a limit of the reading options | `XisfLimitExceededException` (an `XisfException`), with the name of the limit in `LimitName` |
| A block of a distributed unit that cannot be reached: a path refused, a missing file, a URL without resolver | `XisfExternalBlockException` (an `XisfException`), with the path or URL in `Reference` |
| A read with `RequireValidSignature` of a file whose signature is not valid | `XisfSignatureException` (an `XisfException`), with the verification in `Result` |
| A mistake of the calling code: an argument refused (a channel out of range, options out of range) | `ArgumentException` and its subclasses |
| A call the object cannot serve: a wrong type of pixel, an image too large for one array read whole, a value that a save cannot write | `InvalidOperationException` |
| Something at the path of a `CreateNew` save | `XisfFileExistsException` (an `IOException`) |

A damaged or hostile file fails with an `XisfException` (or a subclass) and nothing else, never with an index, overflow or out-of-memory error. The XML header is parsed with DTDs prohibited and no external resolution, so entity expansion and external entities are refused, and elements nested deeper than `MaxXmlDepth` are refused as soon as the parser reaches them, before anything walks the tree. Positions and sizes, 64-bit unsigned in the specification, are checked against the length of the file before any read. A compressed block that announces more bytes than its codec can produce from its data (about 1032 times for zlib) is refused before its output is allocated.

All the blocks that a reading holds in memory count against `MaxTotalDecodedBytes`, so a small file cannot make `Read` allocate more than that, whatever it announces. For files you do not control, use `XisfReadOptions.Untrusted`. [Reliability and limits](reliability.md) gives the guarantees in full, and how the reader is fuzzed.
