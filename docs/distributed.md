# Distributed units

A distributed XISF unit keeps its header and its data apart: an XISF header file (`.xish`) holds the XML header, and its data blocks are in other files or resources, pointed to by their `location` attribute. The usual layout is one header file and one XISF data blocks file (`.xisb`) next to it, which holds the blocks behind a block index. Distributed units suit data sets where several headers share blocks, or where the data lives on a server.

`XisfFile` reads and writes them with the same API as monolithic files: `Open` and `Read` take a `.xish` file as they take a `.xisf` file, and `SaveDistributed` writes a unit.

## Reading

<!-- example: dist-open -->
```csharp
using (var file = XisfFile.Open("m42.xish"))
{
    XisfImage image = file.Images[0];
    float[] red = image.ReadChannel<float>(0);    // read from m42.xisb, opened now
    Console.WriteLine($"{red.Length} red samples, block {image.DataBlock}");
}
```
<!-- /example -->

A header file holds the XML header and nothing else (section 9.3 of the specification): it starts with `<?xml version="1.0" encoding="UTF-8"?>`, without the binary preamble of a monolithic file. Data that starts with the signature `XISF0100` is a monolithic file, whatever its name, and a monolithic file cannot have `path(...)` or `url(...)` blocks (section 10.2). A header file cannot have attached blocks (`attachment:...`, section 10.1): one that does is refused. Its blocks are found through the `location` attribute of each element:

| Location | Where the bytes are |
| --- | --- |
| `path(@header_dir/m42.xisb):0x1f` | The block of id 0x1f (31) in the block index of the data blocks file `m42.xisb`, in the directory of the header |
| `path(@header_dir/raw/m42.bin)` | The whole file `raw/m42.bin`, in the directory of the header |
| `path(raw/m42.bin)` | The same. Not a form of the specification, which writes relative paths with `@header_dir/`: read for tolerance, never written |
| `path(/data/m42.xisb):0x1f` | An absolute path: read only from an allowed directory (see [below](#paths-allowed)) |
| `url(https://example.com/m42.xisb):0x1f` | A block of a data blocks file at a URL, fetched by your resolver (see [URLs](#urls)) |
| `url(https://example.com/m42.bin)` | A whole resource at a URL |

The index id after the parentheses is the unique id of the block in the block index. Section 10.3 makes it an unsigned integer in the plain text forms of section 8.3, "represented as a hexadecimal number": the library writes `0x` and 16 hexadecimal digits, and reads the hexadecimal, decimal, octal (`0o`) and binary (`0b`) forms. An id without prefix is decimal: `10` is ten, and `1f` is refused. The path or URL ends at the last closing parenthesis: parentheses inside it need no escaping. `XisfDataBlock` gives the `Location` (`Path` or `Url`), the `Reference` between the parentheses and the `BlockIndexId`; its `Position` is 0 and its `Size` -1, since the block is placed in its own file. The `byteOrder`, `checksum` and `compression` attributes work as for any block: a compressed block is decompressed, a checksum is verified.

External files and resources are opened when a block first needs them, read-only, once each, and closed when the `XisfFile` is disposed. At most `MaxExternalResources` (16 by default) are open at once: a header that points to more distinct files fails with an `XisfLimitExceededException` on the block that would open one too many, instead of exhausting the file handles of the process. `Read` closes each file that holds a single block as soon as the block is loaded, and `Open` does the same for the values of the properties, so they are bound by the data blocks files only; the images of a file opened with `Open` keep their files open until it is disposed (raise the limit for a unit of more single-image files). The values of the properties are read by `Open`, so a property whose value is in another file needs that file at once. `Read` loads every block, then closes every file: nothing stays open.

A block that cannot be reached makes its image unavailable, not the header: reading its pixels throws an `XisfExternalBlockException`, an `XisfException` that gives the `Reference`, with the cause (a `FileNotFoundException`, the exception of your resolver...) as its `InnerException`. A data blocks file that is reached but damaged (a bad signature, a block index that loops, an id that is not in the index) throws a plain `XisfException` that says what is wrong, as a damaged monolithic file does; catch `XisfException` to handle both. The messages quote at most 200 characters of a reference, control characters escaped; the whole reference is in `Reference`.

### Paths allowed

The header is untrusted: a `path(...)` must not make the library read a file the author of the header chose elsewhere on your disk. By default, a block path must stay inside the directory of the header file, or its subdirectories. These are refused, with an `XisfExternalBlockException` when the block is read:

- a path that goes up out of the directory: `../secret.bin`, `@header_dir/../secret.bin`;
- an absolute path elsewhere, and a network (UNC) path: `/etc/passwd`, `C:\secret.bin`, `\\server\share\secret.bin`;
- a link (symbolic link, junction) inside the directory that leads out of it: the path is checked again with its links followed;
- always, even inside the directory: device paths (`\\.\`, `\\?\`), reserved Windows names (`CON`, `NUL`, `COM1`...), alternate data streams (`file.xisb:stream`), drive-relative paths (`C:file`, `\file`), paths longer than 4096 characters, and any path the system cannot handle.

To read blocks from other directories, name them:

<!-- example: dist-allowed -->
```csharp
var options = new XisfReadOptions { AllowedBlockDirectories = [@"D:\Astro\Blocks"] };
using var file = XisfFile.Open(@"C:\Projects\m42.xish", options);
```
<!-- /example -->

A header opened from a stream has no directory: its relative paths are refused, and only absolute paths in `AllowedBlockDirectories` are read. On Linux and macOS, a backslash in a block path is taken as a separator, as in a header written on Windows.

The check is made when the block is first read, just before its file is opened, and the file opened is the final target of the links checked. A program that reads headers from a directory that someone else can write to at the same time should not rely on it alone: a link created between the check and the opening is not seen, and a special file placed in the directory (a named pipe on Linux or macOS) can block the read that opens it. Hard links are ordinary files to the library: a hard link in the directory is read.

### URLs

The library never accesses a network, nor any URL, by itself. To read blocks in URLs, give a resolver: it receives the absolute URI of the resource and returns a readable stream of it.

<!-- example: dist-url -->
```csharp
using var http = new HttpClient();
var options = new XisfReadOptions
{
    UrlResolver = async (uri, cancellationToken) =>
    {
        if (uri.Scheme != Uri.UriSchemeHttps || uri.Host != "data.example.com")
            throw new InvalidOperationException($"Not fetched: {uri}");
        return await http.GetStreamAsync(uri, cancellationToken);
    },
};
using var file = await XisfFile.OpenAsync("m42.xish", options);
```
<!-- /example -->

The URI comes from the untrusted header: check its scheme and its host before fetching it. `file:` URIs (and UNC paths written as URLs) are refused before the resolver is called, as are relative URLs: local files go through `path(...)` and its checks. Without a resolver, a block in a URL throws an `XisfExternalBlockException` that says so.

Each URL is resolved once; its stream is disposed with the file. A stream that can seek is read in place; one that cannot (a download) is copied into memory first, up to `MaxInputBytes`. The synchronous methods (`Open`, `ReadPixels`...) wait for the resolver: in an application with a synchronization context (a user interface), use the asynchronous ones, or a resolver that does not need that context.

### Data blocks files

A data blocks file (section 9.4) starts with the signature `XISB0100` and 8 reserved bytes, then its block index: a linked list of nodes, the first at byte 16, right after the reserved field. All the integers are little-endian.

| Part | Content |
| --- | --- |
| Node header, 16 bytes | The number of elements of the node (uint32), 4 reserved bytes, the position of the next node from the start of the file (uint64, 0 for the last) |
| Element, 40 bytes | The unique id of the block (uint64), its position from the start of the file (uint64, 0 for a free element), its length (uint64, 0 for a free element), its uncompressed length (uint64, 0 when not compressed and for a free element), 8 reserved bytes |

An element whose position is 0 is free: a placeholder for a future block, that describes none. It is skipped, whatever its id. The index is read once, the first time a block of the file is needed, and checked as a hostile input:

- a node list that loops, or a node outside the file, is refused;
- the number of elements and nodes is bound by `MaxBlockIndexElements` (4096 by default), before they are read;
- a node that announces more elements than the file can hold is refused as truncated;
- the position and length of a block are checked against the size of the file, without overflow, when the block is looked up; an id found twice is refused as ambiguous;
- the uncompressed length of the index must agree with the `compression` attribute of the block, when both are given (0 in the index is accepted: the attribute decides).

The blocks read count against `MaxBlockSize` and `MaxTotalDecodedBytes` as the blocks of a monolithic file do.

## Writing

<!-- example: dist-save -->
```csharp
file.SaveDistributed("m42.xish", new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
// Writes m42.xish and m42.xisb, side by side.
```
<!-- /example -->

`SaveDistributed` (and `SaveDistributedAsync`) writes the header file at the path given, and one data blocks file next to it, of the same name with the extension `.xisb`. Every block too large to be inline (`MaxInlineBlockSize`) goes into the data blocks file, at a multiple of `BlockAlignment`, behind a block index of one node; the header points to it as `path(@header_dir/m42.xisb):0x` followed by its id in 16 hexadecimal digits. Smaller blocks stay inline in the header, as in a monolithic file. The two files can be moved together to another directory. Checksums and compression work as for a monolithic file (`XisfWriteOptions.Compression`, overridden per image by `XisfImage.Compression`, and the `XISF:CompressionCodecs` metadata): the `compression` attribute stays in the header, and the uncompressed length is also written in the block index. A block that compresses well enough to fit `MaxInlineBlockSize` stays inline in the header.

The name of the data blocks file is written in the header: a name with a control character, a backslash, a colon, or a space at its start or end is refused with an `ArgumentException`, since not every system would read it back the same. One data blocks file, rather than a file per block, keeps a unit to two files and the number of open files to one; a reader of the specification finds every block through the index.

The save is as safe as a monolithic one, file by file: both files are written to temporary files next to their targets, flushed to the disk, then moved in place, the data blocks file first (replacing the previous one in a single step, kept as a backup until the header is in place). If the header cannot be moved, the previous data blocks file is put back. A cancellation or an error leaves the previous unit and no temporary file. `XisfSaveMode.CreateNew` fails with an `XisfFileExistsException` if either file exists. Each block gets a random 64-bit id, from the xoshiro256\*\* generator that section 9.4 recommends, seeded for each save: a header that does not go with its data blocks file (a copy of one without the other) finds no block, instead of the wrong ones.

A unit opened with `Open` can be saved over itself: its pixels are loaded into memory first. The paths are compared as written: a save to a path that reaches one of the files of the unit through a link is not detected, and the images not loaded yet would then read the new file (and fail, their ids not being found). A distributed unit can be saved as a monolithic file with `Save`, and a monolithic file as a distributed unit with `SaveDistributed`.

An optional element of an image (an ICC profile, a thumbnail) whose data is in another file is not read with the header: it is kept among the unknown elements of the image, and its property stays null. The `path(...)` and `url(...)` locations inside the [unknown elements](files.md#the-structure-of-a-file) of a file are copied as they are written: they are not read, and a relative path in them keeps pointing relative to the new header. A monolithic file cannot hold them (section 10.2): saving such a file with `Save` throws an `InvalidOperationException`; use `SaveDistributed`, or remove the element.

## About the specification

The layout above follows sections 9.3, 9.4 and 10.3 of the XISF 1.0 specification (revision 2); see [Standard coverage](standard-coverage.md). The reader is tolerant where a file could differ: the reserved fields are ignored, and a relative path without `@header_dir` is taken relative to the header (never to the current directory of the process). Report a distributed unit written by another program that does not read as an issue.
