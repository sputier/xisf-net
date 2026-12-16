# Reliability and limits

This page says what the library guarantees when it reads a file it does not control, which limits protect the program that reads it, and how the reader is tested against damaged and hostile files.

## Errors

A damaged or hostile file fails with an `XisfException` or one of its subclasses, and with nothing else:

| Situation | Exception |
| --- | --- |
| A file that is not valid XISF: bad signature, truncated file, invalid XML, a block outside the file or overlapping another, inconsistent attributes | `XisfException` |
| A block whose checksum does not match | `XisfChecksumException` |
| Compressed data that does not decompress, or a codec that XISF 1.0 does not define (only that block is unavailable: the rest of the file is read) | `XisfCompressionException` |
| A size beyond a limit of the reading options | `XisfLimitExceededException`, with the name of the limit in `LimitName` |
| A block of a distributed unit that cannot be reached: a path refused, a missing file, a URL without resolver | `XisfExternalBlockException`, with the path or URL in `Reference` |
| A read with `RequireValidSignature` of a file whose signature is not valid | `XisfSignatureException`, with the verification in `Result` |

The other exceptions are mistakes of the calling code or problems of the system, one kind each:

| Kind | Exception |
| --- | --- |
| An argument that the method refuses: a null, a channel or rows outside the image, a destination too small, a stream that cannot seek given to `Open`, options out of range or that contradict each other (named `options`) | `ArgumentException`, or its subclasses `ArgumentNullException` and `ArgumentOutOfRangeException` |
| A value refused when it is set: an image `Id`, `Uuid`, `ImageType`, `Offset` or `ColorSpace` outside the specification, a compression level out of range, a null added to a list of the model | `ArgumentException`, `ArgumentNullException` or `ArgumentOutOfRangeException` |
| A call that the object cannot serve as it is: pixels read as the wrong type, an image whose samples do not fit in one array read whole (read it by rows), a save of values read from a file that a conforming encoder cannot write | `InvalidOperationException` |
| Pixels read after `Dispose` | `ObjectDisposedException` |
| A cancelled token | `OperationCanceledException` |
| A file or stream that cannot be opened, read or written; a `CreateNew` save onto an existing path | `IOException` (`XisfFileExistsException` for `CreateNew`), `UnauthorizedAccessException` |

Each public method lists its exceptions in its XML documentation. An asynchronous method reports them through its task: await it inside the `try`, since a few argument checks may also throw before the task is returned. An `IndexOutOfRangeException`, an `OverflowException`, a `NullReferenceException`, an `OutOfMemoryException` or a hang caused by a file is a bug: please report it as [SECURITY.md](https://github.com/sputier/xisf-net/blob/main/SECURITY.md) explains.

The messages quote the file: an attribute value, a name, a digest. A message is at most 1024 characters, shortened in the middle (never inside a surrogate pair), and its control characters, line and paragraph separators, format characters (such as the bidirectional overrides) and lone surrogates are written as `\uXXXX`, so that a file cannot flood a log or forge lines in it. The `InvalidOperationException` of a save that refuses a value read from a file and the `Message` of a signature verification are bounded the same way. The whole value of a refused path or URL stays in `XisfExternalBlockException.Reference`.

A file that was read can hold values that the specification does not allow in a file written (an image `id` or `uuid` of the wrong form, two images with one `id`): the reader keeps them as they are, which setting them would refuse, and a save refuses them with an `InvalidOperationException` that names the section of the specification, as [Images](images.md) explains.

## Limits for untrusted files

Reading is safe by default. The defaults of `XisfReadOptions` keep the sizes of blocks and images large, so that the masters of PixInsight open (blocks of more than 256 MiB, files of more than a gigabyte), and cap the two ways a few bytes can make a read allocate a lot: the decompression ratio of the compressed blocks, each and all together, and the header (its size, depth, references, tables, block index and external files). For files you do not control, `XisfReadOptions.Untrusted` also bounds the sizes. Raise the limits your application needs with `with`, as in [Reading options](files.md#files-you-do-not-control). Every size that a file announces is checked against the limits before anything is allocated for it, and a limit exceeded throws an `XisfLimitExceededException` that names it and says how to raise it.

```csharp
using var file = XisfFile.Open(path, XisfReadOptions.Untrusted);
```

| Limit | `Untrusted` | Default | Protects against | Value used by the fuzzer |
| --- | --- | --- | --- | --- |
| `MaxHeaderSize` | 4 MiB | 4 MiB | A huge XML header | 1 MiB |
| `MaxXmlDepth` | 32 | 32 | Deep nesting, refused before a tree is built | 64 |
| `MaxReferenceExpansion` | 4 Mi characters | 4 Mi characters | `Reference` elements that copy a large element many times | 1 Mi |
| `MaxTableCells` | 256 Ki | 256 Ki | A header of many cells, or References that copy a table | default |
| `MaxBlockSize` | 256 MiB | 2 147 483 591 bytes | A block, compressed or not, held in memory at once; a decompression bomb | 4 MiB |
| `MaxPixelCount` | 128 Mi samples | 2 147 483 591 samples | An image that declares more samples than wanted | 1 Mi |
| `MaxTotalDecodedBytes` | 512 MiB | 4 GiB | Many blocks, each within the limits, loaded together | 16 MiB |
| `MaxInputBytes` | 256 MiB | 2 147 483 591 bytes | A stream that cannot seek, copied into memory by `Read` | 8 MiB |
| `MaxBlockIndexElements` | 4096 | 4096 | A block index of a data blocks file with millions of nodes or elements | 1024 |
| `MaxExternalResources` | 16 | 16 | A header that points to thousands of files: the handles of the process | 8 |
| `MaxDecompressionRatio` | 1000 | 1000 | A small block, or many, that announce a large output: ties the memory of the blocks to the size of the file | default |

`MaxDecompressionRatio` refuses a compressed block of more than 16 MiB once decompressed whose decompressed size is more than 1000 times its stored size (its sub-blocks together), and it applies the same rule to the compressed blocks of a file together (#53): the blocks that the reads of one file decompress, each counted once, before anything is allocated for it, by the first read that needs it, may not decompress to more than `max(16 MiB, 1000 times their stored bytes)`. The count is shared by `Open`, `Read`, every read of pixels and the values of properties, and by the concurrent reads of one file; the stored bytes count for at most the size of the file that holds them (the file, each file of a distributed unit whatever the link that reaches it, the header for inline and embedded blocks), so blocks that share bytes cannot make room for others. `Read` counts the image blocks of the file before it decompresses any of them. Valid data is refused only when it is that compressible: a constant image of more than 16 MiB, or nearly constant images of more than 16 MiB together, with zlib (up to 1032 times) or Zstandard (tens of thousands of times). LZ4 and LZ4HC never exceed 255 times, real images with noise compress 1.5 to 4 times, and 16 MiB of decompressed data in all are never refused by it. Set it to 0 (`XisfReadOptions.Default with { MaxDecompressionRatio = 0 }`) to read such an image. [Reading options](files.md#files-you-do-not-control) gives the detail.

The memory that a file can make a read take with the defaults:

- An uncompressed block takes its size in the file: it multiplies nothing, whatever `MaxBlockSize` allows.
- The compressed blocks of a file take at most `max(16 MiB, 1000 times the size of the file)` once decompressed, all the reads of the file together (a block read again counts once), and a block never more than 2 GB (`MaxBlockSize`): a 21 KB file decompresses to 21 MiB at most, and a block of 2 GB needs 2 MB of stored data. A block exists in up to three copies while it is read (the stored bytes, the decompressed ones, and, for a shuffled block, the unshuffled ones), so allow about three times these figures for the peak.
- Many tiny compressed blocks no longer add up (#53). Measured on a file of 256 Zstandard blocks of 1420 bytes, each announcing 16 MiB (419 KB, 4 GiB announced): before, `Read` allocated 4084 MiB and failed on `MaxTotalDecodedBytes` after 1.0 s, and `Open` then `ReadPixels` of every image allocated 8196 MiB in 1.5 s; now `Read` is refused before it decompresses anything (0.7 MiB allocated) and the reads of the images stop after the first (33 MiB allocated, the image and its block). A file of 64 such blocks (108 KB) was read whole by `Read`, 1025 MiB held at once.
- The header takes 10 to 40 times its size as an XML tree. Measured with headers of 4 MiB (`MaxHeaderSize`): 26 MiB for long string properties, 69 MiB for scalar properties, 103 MiB for tiny inline images (110 MiB with `Read`), and 164 MiB for empty elements, the worst, in 0.3 s; a PixInsight header with a long history is about 1.2 MB. Resolving references takes about 20 MiB for the 4 Mi characters of `MaxReferenceExpansion` (a 30 KB header made 330 MiB with the former 64 Mi).

The memory that a file can make a read take with `Untrusted`:

- A compressed block takes at most `max(16 MiB, 1000 times its stored size)` once decompressed, and never more than 256 MiB, and the compressed blocks of a file together at most `max(16 MiB, 1000 times the size of the file)`: a file of a few kilobytes cannot make its reads decompress more than 16 MiB in all. Allow about three copies for the peak, as above.
- The blocks that `Read` loads together take at most 512 MiB, counted by their decompressed size, whatever the number of blocks.
- A read of the pixels of a file opened with `Open` returns one block at a time, so it takes the above, once.
- With the former defaults (no ratio cap), a 21 KB file made the reads of one input allocate 4.7 GB in all and take 14 s. The worst cases measured by the fuzzer with both sets are under [Results](#results).

## Memory and time

- `Open` reads the header, resolves its references and loads the values of the properties. It allocates about 10 to 40 times the size of the header for the XML tree (measured: 15 times for a header of scalar properties, 28 times for one of thousands of tiny images, 42 times for empty elements), plus the property values, which count against `MaxTotalDecodedBytes`. With the default `MaxHeaderSize` of 4 MiB, that can reach about 170 MiB. The pixels are read when asked for.
- Resolving `Reference` elements allocates about 5 bytes per character of `MaxReferenceExpansion`: about 20 MiB with the default of 4 Mi (about 330 MiB with the former default of 64 Mi, for a header of 30 KB that points a thousand times to an element of a thousand children), before it is refused.
- Each read of pixels (`ReadPixels`, `ReadChannel`, `ReadRows`...) allocates its result, and a compressed block is decompressed whole first, within `MaxBlockSize`. A compressed block that announces more bytes than its codec can produce from its data is refused before its output is allocated: a few bytes cannot ask for gigabytes. Within `MaxBlockSize`, a small block can still decompress to that much, within `MaxDecompressionRatio` (1000 times its stored size above 16 MiB, by default, and the same for the blocks of the file together).
- `Read` loads every block, all counted against `MaxTotalDecodedBytes`.
- The block index of a data blocks file is read once per file; a node list that loops is refused.

The fuzzer checks these bounds input by input: see [Fuzzing](#fuzzing).

## Distributed units

A distributed unit is a header file (`.xish`) whose blocks are in other files (`path(...)`) or resources (`url(...)`). The header is untrusted:

- A `path(...)` location is read only when, written out in full and with its links followed, it is inside the directory of the header or one of `AllowedBlockDirectories`. A path that goes up (`..`), an absolute path elsewhere, a network path, a device path (`\\.\`, `\\?\`), a reserved name of Windows (`CON`, `NUL`...), an alternate data stream or a link (symbolic link, junction) that leads out is refused with an `XisfExternalBlockException`, before the file is opened. A header read from a stream has no directory: its paths are refused unless `AllowedBlockDirectories` allows them.
- A `url(...)` location is fetched only through `UrlResolver`, which never receives a `file:` URI; without a resolver, the block is unavailable. The URI comes from the file: check its scheme and host before fetching it.
- External files are opened lazily, read-only, at most `MaxExternalResources` at a time, and closed with the file. Reading never creates, changes or deletes a file; only the saves write, through a temporary file next to the target.

See [Distributed units](distributed.md) for the details.

## Fuzzing

The reader is fuzzed by a structure-aware fuzzer, in `tests/Eleris.XisfNet.Fuzzing`:

- **Seeds**: valid units that cover the format, written by the library (every sample format and storage, every codec with and without byte shuffling, every checksum, properties of every type inline and attached, every optional element, distributed units with one or several index nodes), written by hand where the writer does not produce a construct (embedded blocks, sub-blocks, big-endian data, references, unknown elements), written by the reference Python implementation (`python_seeds.py`), and the minimised inputs of past findings (`Corpus/regressions`).
- **Mutations**: at the level of the XML header (attribute values chosen for each attribute: huge, negative, NaN and overflowing numbers, geometries, sample formats, locations with paths and URLs that try to leave the unit, compression and sub-block lists, checksums, `uid`/`ref` graphs with cycles, duplicates and expansion bombs, deep nesting, DTDs and entities, other encodings, byte order marks, invalid UTF-8), at the level of the binary layout (header length, reserved field, the bytes of the attached blocks and compressed streams, the nodes and elements of the block index of data blocks files, the files of a unit), and at the level of bytes (flips, insertions, deletions, truncations, splices).
- **Every reading API**: each input is opened (`Open`, `OpenAsync`, from a path and from a stream) and read whole (`Read`, `ReadAsync`, from a stream that cannot seek too), and every image goes through `ReadPixels` in both storages, `ReadChannel`, `ReadRows`, their asynchronous versions, its properties, FITS keywords, optional elements, thumbnail and ICC profile; the XML signature of the header is described and verified (signed seeds, with RSA and ECDSA); what was read is saved, monolithic and distributed, and read again.
- **Oracle**: only the exceptions above may escape, with bounded messages; each input finishes within 30 s; each synchronous read allocates at most twice its result plus three blocks of `MaxBlockSize` and a few MiB, and a whole input at most 768 MiB; the files outside the unit (beside the sandbox, and behind a link in it) are locked, so that an attempt to open one fails with a sharing violation that shows up; no file of the working directory is created, changed or deleted; `ReadPixels`, `ReadChannel`, `ReadRows` and both storages agree; a file that was read and saved reads back with the same pixels, properties, geometry, format, color space, FITS keywords and optional elements; a URL resolver is never given a local URI.

A short campaign with fixed seeds runs with the tests (`FuzzingTests`, under a minute; `XISFNET_FUZZ_INPUTS` makes it longer). A long one runs on all the cores:

```shell
dotnet build tests/Eleris.XisfNet.Fuzzing -c Release
tests/Eleris.XisfNet.Fuzzing/bin/Release/net10.0/Eleris.XisfNet.Fuzzing campaign --out fuzz --minutes 240
tests/Eleris.XisfNet.Fuzzing/bin/Release/net10.0/Eleris.XisfNet.Fuzzing minimize fuzz/findings/<finding>
tests/Eleris.XisfNet.Fuzzing/bin/Release/net10.0/Eleris.XisfNet.Fuzzing repro fuzz/findings/<finding>/minimized
```

Each worker process has a seed of its own, and the input `i` of a seed depends on nothing else: a finding, a hang or a crash is reproduced from its two numbers. A worker that hangs or dies is restarted after the input that stopped it, which is recorded.

The variable `XISFNET_FUZZ_UNTRUSTED=1` reads every input with `XisfReadOptions.Untrusted` instead of the fuzzer's tight limits, `XISFNET_FUZZ_DEFAULTS=1` with `XisfReadOptions.Default` (one input in ten otherwise), and `run` prints the largest allocation and time seen.

### Results

Campaigns of about 7 hours in all on 7 cores, about 12 million inputs, ran while the fuzzer was written, and every finding was fixed with a regression test and its minimised input in `Corpus/regressions`:

| Finding | Severity | Fix |
| --- | --- | --- |
| A tiny file that announces a huge image, with a small compressed or external block, made `ReadPixels`, `ReadChannel` and `ReadRows` allocate their result (up to `MaxPixelCount` samples, gigabytes) before finding out that the block cannot deliver it | High: memory exhaustion | The block is checked first: its codec, its resolution, its size, the ratio its codec allows |
| Exception messages quoted the file without bound (attribute values of 100 000 characters, line breaks) | Medium: log flooding and forging | Messages bounded to 1024 characters, control, separator and format characters escaped |
| A zlib stream rejected by the library of the system with an error code escaped as `ZLibException` | Medium: an undocumented exception | Reported as an `XisfCompressionException` |
| A `Data` element in an image whose block was not embedded hid the block written when the image was saved embedded: the saved file could not be read | Low: a save that does not read back | Stray `Data` elements are removed when an embedded block is written |
| An invalid byte in the XML declaration of a header made the XML reader of .NET throw an `ArgumentOutOfRangeException` from its encoding switch; found in the run with the untrusted set | Low: an undocumented exception | Reported as an `XisfException` |
| An unknown element whose block could not be read was written back without that part, and a second optional element of a kind could take the place of the first after a save: the saved file read back differently, or not at all | Low: a save that does not read back | Only the first optional element of a kind is interpreted; an unknown element is left out whole, with the unknown elements of its kind that follow |

The last long campaign ran 3 hours on 7 cores: 5 956 776 inputs, about 550 per second, without a finding; a last one of an hour, on the codecs rewritten for speed, ran 2 037 987 inputs without a finding in the library. With the limits of the fuzzer, each read stayed within its bound. With the former default limits (no ratio cap), a file of 21 KB could make the reads of one input allocate 4.7 GB in all and take 14 s, because a compressed block could decompress to 2 GB: that is why the ratio cap is now on by default and why `XisfReadOptions.Untrusted` exists. With it (6 workers, 8 minutes each, about 270 000 inputs, all read with the set), no input allocated more than 154 MiB in all its reads or took more than 0.9 s, and nothing was found but the bug below.

After the ratio was applied to the blocks of a file together (#53), two campaigns measured what a file can take with the ready-made sets, every input read with the set, through every API (two storages, channels, rows, asynchronous versions, save and second reading):

| Set | Campaign | Inputs | Findings | Most allocated by one input, all its reads | Longest input |
| --- | --- | --- | --- | --- | --- |
| `Default` (`XISFNET_FUZZ_DEFAULTS=1`) | 1 hour, 6 workers | 2 190 139 | 0 | 335 MiB, for a unit of 3.2 MB; 147 MiB for a file of 4.4 KB | 8.8 s (a unit of 21 KB, priority below normal on a busy machine) |
| `Untrusted` (`XISFNET_FUZZ_UNTRUSTED=1`) | 20 minutes, 6 workers | 939 086 | 0 | 376 MiB, for a unit of 3.3 MB; 147 MiB for a file of 4.4 KB | 3.8 s (the unit of 3.3 MB) |

The 147 MiB of a file of a few kilobytes are the floor of 16 MiB decompressed, read again by each of the APIs above (each read of the pixels allocates its result): no read holds more than one such block at once. With the defaults before #53, a file of 108 KB of tiny blocks held 1 GiB at once in `Read`, and one of 419 KB made its reads allocate 8 GiB.

What the oracle cannot see: an access to a file outside the unit that only asks whether it exists (no opening), or that a bug would catch and swallow; a file created outside the working directory of the fuzzer; the memory of an asynchronous read, measured only with the whole input.

## Known limits

- An array holds at most about 2 GB: an image larger than that is read by rows, from a file opened with `Open`; `Read` cannot load it.
- The XML header is held in memory as a tree; `MaxHeaderSize` bounds it.
- A file that respects the limits can still take as much memory as they allow: with the defaults, a compressed block of 2 MB can decompress to 2 GB, and the compressed blocks of a file to 1000 times its size. Use `Untrusted` for files you do not control.
- A `url(...)` resource counts its stored bytes on its own: the same bytes behind two URLs count twice, since they are fetched twice. Two distinct files of a unit with the same length and times, to the tick, count as one, which only makes the count stricter.
- The library does not check what the `UrlResolver` returns beyond reading it as a stream; the URLs it is given come from the file.
- The writer is tested by the round trip of the fuzzer, not fuzzed itself: it writes what the program gives it.
- The signatures are fuzzed through the XML header (their elements, algorithms, references and values); the cryptography is the one of .NET.
