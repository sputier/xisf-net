# Changelog

## Unreleased

- Every rule of the XISF 1.0 specification, revision 2, is followed on save (#58). Properties (section 8.4): a save refuses a string property or table cell that holds the character U+0000 (`InvalidOperationException`, section 8.4.4.3); it was written in a data block. A property identifier or table field identifier read from a file that breaks the rule of section 8.4.1, and two properties with one identifier in the same collection (both kept on read), are refused at save too. Metadata (section 11.4): the default `XISF:CreatorApplication` is `Eleris.XisfNet` and its version (the name and the version, section 11.4.1), and a blank `XisfWriteOptions.CreatorApplication` is refused; `XISF:ChecksumAlgorithms` is written when blocks have checksums; `XISF:CompressionLevel` is written only when every compressed block uses one codec at one level; an `XISF:BriefDescription` longer than 256 characters is refused at save. Images (section 11.5): `Uuid` must be a version 4 UUID (setting another throws an `ArgumentException`, a save refuses one read from a file) and is written in lowercase; the bounds of an integer image that are its default range (0 to 2^k - 1) are not written; a save refuses an `Image:GroupId` or `Image:SubgroupId` outside the rule of section 11.5.3.5, or a subgroup without a group. Thumbnails (section 11.12): `XisfThumbnail.Create` refuses a width or height above 1024 pixels, and a save refuses a larger thumbnail read from a file. FITS keywords (section 11.6): values are written without padding, a blank keyword name is commentary like `COMMENT`, and a save refuses a name or a value outside the rules of FITS 4.0 (name of at most 8 characters among `A-Z0-9-_`, no leading zero in the index of an indexed keyword of the standard, value a quoted string, `T`/`F`, an integer, a real or a complex number). Distributed units (section 9.4): the ids of the block index come from xoshiro256\*\*, the generator the specification recommends, seeded for each save. Elements kept from a file read (section 9.5, 10.2, 10.3, 11.1): a save refuses an element that XISF does not define inside an image or another core element (extensions at the root are still written back), an unknown element with a `url(...)` or `path(...)` block in a monolithic file (`SaveDistributed` writes it), and a `Property` element of type `Table`; the hexadecimal blocks of unknown elements are written in lowercase. Format specifiers (section 8.4.3): `XisfProperty.Format`, its constructors and `XisfTableField` refuse a format that is not a specifier of section 8.4.3 (tokens `width`, `fill`, `align`, `sign`, `precision`, `float`, `bool`, `base`, `unit`) or a format on a `TimePoint` (section 8.4.3.1), with an `ArgumentException`; a save refuses such a format read from a file. A save refuses a thumbnail kept from a file that holds a `ColorFilterArray` or a `Thumbnail` (section 11.12). `docs/standard-coverage.md` now holds the checklist of every requirement and recommendation of the specification, with its status (met, fixed, leniency kept and why, out of scope and why) and the questions left to the maintainer.
- `XisfFile.VerifySignature` no longer uses the key of `XisfSignatureVerificationOptions.PublicKey` while it verifies (#60): it reads its public parameters once and checks with its own copy, so that several threads can verify with one key object (the framework does not promise that RSA, ECDsa and DSA objects are safe for concurrent use on every platform), and the key is never disposed or changed. A file verified from several threads at once returned `Invalid` for every call once in a local run; the failure was not reproduced on demand. Results are unchanged; verification costs about 10 % more for the copy. The test of concurrent verification now starts its threads together on a barrier, repeats 40 rounds, and a second one mixes valid and altered files: none of the altered ones may ever be valid.
- User guide completed (#19): every C# example of `docs/` is compiled and run by the tests (`tests/Eleris.XisfNet.Tests/Guide`), and `tools/check_docs.py` refuses a C# block without its test; new pages for large images, files you do not control and the comparison with other XISF libraries; writing for other programs in `docs/compatibility.md`; an API reference generated from the XML documentation by `tools/DocGen` (`--check` in CI), which also fails on a public member without documentation.
- A save refuses a string property or table cell that holds half of a surrogate pair (`InvalidOperationException`, section 8.4.4.3): UTF-8 cannot encode it, and it was silently replaced with U+FFFD.
- `MaxDecompressionRatio` applies to the compressed blocks of a file together, not only to each block above 16 MiB (#53). A file of many tiny compressed blocks, each within the ratio at 16 MiB, could make `Read` take up to `MaxTotalDecodedBytes` (4 GiB by default) and `Open` followed by reads of each image as much again: a 420 KB file made `Read` allocate 4 GiB and the reads of its images 8 GiB. The blocks that the reads of one file decompress, counted once each before anything is allocated for them (also by concurrent reads), may now not exceed `max(16 MiB, ratio x their stored bytes)` together, the stored bytes counting for at most the size of the file (or of each file of a unit, whatever the link it is reached by); `Read` checks every image block of the file before it decompresses any. The blocks of unknown elements, kept as stored, are not counted. Such a file is refused with the `MaxDecompressionRatio` error after a few MiB; valid files (uncompressed, or compressed 1.5 to 4 times) read as before, and only a file of nearly constant images of more than 16 MiB together is refused, with `MaxDecompressionRatio = 0` to read it. The fuzzer gains `XISFNET_FUZZ_DEFAULTS=1`, to read every input with the default limits; `docs/reliability.md` gives the worst cases measured with both sets.

- Checked against 43 files saved by PixInsight: `Resolution`, `DisplayFunction`, `Thumbnail`, `ICCProfile`, properties and keywords are read without any change to the library, saved and read again with the same values; `docs/compatibility.md` lists what was seen. `ColorFilterArray` and `RGBWorkingSpace` are in none of them and remain unverified.

- `ReadRows`, `CopyRows` and their asynchronous versions no longer decode the whole compressed block on every call (#47). A block divided into sub-blocks and not byte-shuffled is decoded one sub-block at a time, so only those that cover the rows are read; any other compressed block is decoded whole, and the file keeps that one decoded unit (at most `MaxBlockSize` bytes, freed with the file) once it is asked for twice in a row. Reading a 140 MB zlib image in bands went from 5.7 s to 0.5 s and from 4.4 GB allocated to 0.4 GB. Read limits and checksum verification are unchanged. The `--peak` benchmarks gain `open-bands` and `open-bands-async`.

- Repository set up: library project (`Eleris.XisfNet`, net10.0, no dependency), tests, documentation site, CI and release workflows.
- Byte shuffling (the `+sh` codecs): shuffle and unshuffle for any item size, trailing bytes that do not make an item copied as they are (#8).
- LZ4 block decoder, hardened against malformed input, and fast LZ4 encoder (#9).
- LZ4HC encoder with levels 1 to 12 (#10).
- Read the structure of a monolithic file: signature, header length, UTF-8 XML header parsed safely (no DTD, no external entity), header
  comments and namespaces, unknown elements and attributes kept, limits on the header size (#1).
- Data blocks: inline (base64, hex), embedded and attached locations, byte order, checksums SHA-1, SHA-256, SHA-512, SHA3-256 and
  SHA3-512 verified on read and written on demand, zlib compression with sub-blocks; blocks outside the file or overlapping are refused (#3).
- Properties of every XISF 1.0 type: scalars, complex numbers, strings, time points, vectors and matrices, with comment and format, on the
  file, its metadata and its images; unknown types kept (#4).
- Images: any number of dimensions and channels, every sample format, planar and normal storage, color space, bounds, image type,
  offset, orientation, id, uuid, FITS keywords kept as text; typed, span-based pixel access, by channel, with asynchronous I/O (#5).
- Writer of monolithic files: aligned attachments, inline small blocks, metadata of the creator, atomic save to a path with a
  `CreateNew` mode (#7).
- Distributed units: header files (`.xish`) read and written; `path(...)` and `url(...)` locations, with `@header_dir` and an
  optional index id; XISF data blocks files (`.xisb`, signature `XISB0100`) with their block index of linked nodes and free elements;
  `SaveDistributed` writes a header and one data blocks file, atomically per file. Block paths cannot leave the directory of the
  header (`..`, absolute, UNC and device paths, reserved Windows names, links leading out) unless `AllowedBlockDirectories` allows
  it; URLs are fetched only through `UrlResolver`, never `file:`; the block index is bounded (`MaxBlockIndexElements`), loops and
  out-of-range positions are refused, and the external files open at once are bounded (`MaxExternalResources`). External files
  are opened lazily, read-only, and closed with the file. A block that cannot be reached throws `XisfExternalBlockException` (#15).
- `XisfCompressionException` is public and derives from `XisfException`.
- Reading limits for untrusted files: header size, XML nesting depth, block size, pixel count, total bytes held in memory, and a
  decompression ratio bound checked before allocation.
- Zstandard decoder: all frame and block types, Huffman and FSE entropy coding, repeat modes, XXH64 content checksum, several and skippable frames; frames that need a dictionary are refused; hardened against malformed input (#11).
- Compressed data blocks, read and written: `zlib`, `lz4`, `lz4hc`, `zstd` and their byte-shuffled `+sh` variants, compression sub-blocks (read in any layout, written for blocks over 1 GiB), sub-blocks stored uncompressed when they do not shrink, blocks stored uncompressed when compression does not make them smaller. New public API: `XisfCompression`, `XisfCompressionCodec`, `XisfWriteOptions.Compression` (per file) and `XisfImage.Compression` (per image), with a codec-independent level from 1 to 100. The compression is described by the `XISF:CompressionCodecs` and `XISF:CompressionLevel` metadata properties (#13).
- Zstandard encoder with levels 1 to 9: hash chain match finding, FSE-coded sequences with predefined or fitted tables, Huffman-coded literals, raw and RLE block fallback, optional content checksum; its frames are decoded by libzstd (#12).
- Optional elements of an image, typed on `XisfImage` and written back: `ColorFilterArray`, `Resolution`, `DisplayFunction`,
  `RGBWorkingSpace`, `ICCProfile` and `Thumbnail`, validated on read and on creation (#14).
- `Reference` elements resolved on read (`<Reference ref="uid"/>` is replaced by a copy of the element with that `uid`, anywhere in the header): missing targets, ambiguous uids and cycles are refused with the uid in the message, the expansion is bounded by the new `XisfReadOptions.MaxReferenceExpansion` and `MaxXmlDepth`, attached blocks may be shared by the copies; a save writes the references expanded. A non-seekable stream makes `Open` throw an `ArgumentException` that points to `Read`. Images of more samples than an array holds are read by rows: `XisfImage.RowCount`, `CopyRows`, `ReadRows`, `CopyRowsAsync`, `ReadRowsAsync`, with the checksum verified once; `CopyPixelsAsync` and `CopyChannelAsync` complete the asynchronous methods, and every asynchronous entry point is tested for cancellation (#16).
- Compatibility tests with the reference Python implementation of XISF (`xisf` 1.0.1, with numpy, python-lz4 and zstandard): files written by Eleris.XisfNet are read by Python and files written by Python are read by Eleris.XisfNet, value for value, for every sample format Python supports, both pixel storages, every codec with and without byte shuffling, sub-blocks, checksums, properties and FITS keywords; raw LZ4 blocks are cross-checked with python-lz4 in both directions. New `interop` job in the CI; `XISFNET_SKIP_INTEROP=1` skips these tests and `XISFNET_PYTHON` names the interpreter (#18).
- XML signatures of the header (#17): a signed header (a detached `Signature` after the root element, as the specification says, or an
  enveloped one) is read instead of refused; `XisfFile.Signature` describes it; `VerifySignature` checks it with Canonical XML 1.0 and
  1.1 and Exclusive XML Canonicalization implemented in the library, SHA-1/256/384/512 digests, RSA, ECDSA and DSA, and reports valid,
  untrusted, invalid or cannot verify with a reason; trust in the key is decided by the caller (a key, or a trust validator);
  `XisfReadOptions.RequireValidSignature`; `XisfWriteOptions.Signing` signs a file on save with RSA or ECDSA, with checksums on every block.
- Faster codecs, measured (#27): a BenchmarkDotNet project (`benchmarks/`) with native references (liblz4, libzstd, zlib); byte
  shuffling vectorised for 2, 4 and 8-byte items; wild copies in the LZ4 and Zstandard decoders and four interleaved Huffman streams;
  the Zstandard encoder uses the strategies of libzstd per level (fast, double fast, lazy hash chains with cache-sized tables), with
  the ratios of libzstd; the LZ4 fast encoder no longer skips the matches of shuffled image data (ratio 0.996 to 1.38 on a Float32
  master light). A Zstandard frame no longer writes past its declared size; a frame that holds more than it declares reports that.
  Results and method in `docs/performance.md`.
  An enveloped `Signature` child of the root is no longer kept in `UnknownElements` nor written back: it signs the header read only.
- Conformance with the XISF 1.0 specification, revision 2, checked section by section (new page `docs/standard-coverage.md`).
  Distributed units: a header file (`.xish`) is the XML header alone; the index id of `path(...)`/`url(...)` is written `0x` and 16
  hexadecimal digits and read as an unsigned integer in any form of section 8.3 (without prefix: decimal); a free block index element
  is one whose position is 0; attached blocks are refused in a header file, and external blocks in a monolithic file. The header
  starts with `encoding="UTF-8"`. The pixels of an image or a thumbnail are never written inline (embedded instead); the `compression`
  and `subblocks` of an embedded block are written on its `Data` element, and its `checksum` and `byteOrder` are read from either
  element. A compressed block without sub-blocks whose stored size equals its uncompressed size is read as stored. Integers are read in
  binary, octal and hexadecimal; `NaN`, `+Inf` and `-Inf` are written; `Complex` is read as `Complex64`; a string in a `value`
  attribute is read. A property created with a reserved identifier (`XISF:*`, `Instrument:*`, `Observation:*`...) gets the type of the
  specification, and an explicit other type throws `ArgumentException`. A save throws `InvalidOperationException` for an image `id`,
  `uuid`, `imageType` or `offset` outside the specification and for duplicate image ids; complex images get no default bounds; FITS
  keyword names are written unpadded in upper case, `COMMENT` and `HISTORY` with an empty value; the luminance coefficients of an
  `RGBWorkingSpace` are derived from the primaries and D50 (`XisfRgbWorkingSpace.FromPrimaries`; `Srgb` holds the D50 values of the
  specification); the embedded profile flag of an ICC profile is set; a thumbnail has no `bounds` and at most one alpha channel, and
  is gray or RGB.
- Tables, structures and 128-bit types (#35). Table properties (sections 8.4.4.7, 11.2, 11.3) are read and written: `XisfTable`,
  `XisfTableStructure` and `XisfTableField`, a new `XisfPropertyType.Table`, on images and standalone properties; structures inline
  or reached by a `Reference`; cells of every type, those in data blocks included; malformed tables refused with the table, row and
  cell named; a new `XisfReadOptions.MaxTableCells` limit (4 Mi cells). A table with a field of an unknown type is still kept and
  written back. The optional 128-bit types are supported: `Int128`, `UInt128`, `Float128` (alternate name `Quad`) and
  `Complex128`, their vectors and matrices; `XisfFloat128` holds a binary128 number bit for bit, with correctly rounded text and
  conversions to and from `double` and `decimal`, and `XisfComplex128`. The `AstrometricSolution` identifiers of section
  11.5.3.7 get their types.
- Faster reading and writing, measured (#28): uncompressed pixels are read straight into the destination array, with their byte order
  fixed chunk by chunk; conversions between the planar and normal orders and channel reads walk the data with running indices (about
  twice as fast); `ReadAsync` and `ReadPixelsAsync` no longer hold a second copy of the image; `Read` keeps the decompressed block as the
  pixels instead of copying it; checksums are computed while the block is read, not in a second pass; the XML header is parsed in one
  pass (the depth limit is checked while the tree is built); copying a file whose blocks have the checksum asked for verifies it once and
  reuses it. New benchmark project `benchmarks/Eleris.XisfNet.Benchmarks.IO` (time, allocations, peak working set) with a comparison
  script for the Python xisf package; figures in `docs/performance.md`.
- The whole reader is fuzzed (#29): a structure-aware fuzzer (`tests/Eleris.XisfNet.Fuzzing`) mutates seeds written by the library, by hand and by the Python implementation at the level of the XML header, of the binary layout (preamble, blocks, compressed streams, block index of data blocks files) and of bytes, reads each input through every API under tight limits, and checks that only the documented exceptions escape, that memory and time stay bounded, that no file outside the unit is opened and none is written, and that what was read saves and reads back the same. A short campaign with fixed seeds runs with the tests. Found and fixed: `ReadPixels`, `ReadChannel` and `ReadRows` allocated their result before checking that the block (compressed, or in another file) could deliver it, so a tiny file could make them allocate gigabytes; exception messages quoted the file without bound (now at most 1024 characters, control, separator and format characters escaped, also for the `NotSupportedException` of an unknown codec, the refusals of a save and the messages of signature verification); a zlib stream rejected by the system library escaped as `ZLibException` (now an `XisfCompressionException`); a `Data` element read in an image whose block was not embedded hid the block of the image when it was saved embedded; an unknown element whose block could not be read was written back without that part, and a second optional element of a kind could take the place of the first after a save (only the first of a kind is interpreted now, and an unknown element is left out whole, with the unknown ones of its kind that follow). New page [Reliability and limits](docs/reliability.md).
- Maintainability review (#30). Public API: `XisfCompressionException` moves from `Eleris.XisfNet.Compression` to `Eleris.XisfNet`,
  with the other exceptions; `XisfFile.Open(string, ...)` and `XisfFile.Open(Stream, ...)` take a `CancellationToken`, as `OpenAsync`,
  `Read` and `ReadAsync` do; the parameter `samplesLayout` of `XisfImage.Create`, `XisfImage.SetPixels` and `XisfThumbnail.Create`
  is renamed `layout`, as in `ReadPixels` and `CopyPixels`. Fixed: with `MaxPixelCount` raised near its highest value, the sample count
  of an image geometry could overflow and pass the limit (an image of huge dimensions and 0 bytes was accepted); it is now checked
  before each multiplication, as for thumbnails. The `Image` and `Thumbnail` attributes shared by both elements are parsed by one
  piece of code, and the values quoted in their messages are shortened. The libzstd interoperability tests are reported as skipped,
  not passed, when Node.js is missing.
- `XisfReadOptions.Untrusted`, a ready-made set of limits for files you do not control, and `MaxDecompressionRatio`, an optional cap (off by default, 1000 in `Untrusted`) on how many times its stored size a compressed block of more than 16 MiB may decompress to. The defaults are unchanged. An invalid byte in the XML declaration of a header is now an `XisfException` (#40).
- One exception per kind of failure (#41). A damaged or hostile file fails with an `XisfException` or a subclass, and nothing else;
  an argument refused throws an `ArgumentException` (or a subclass); a call that the object cannot serve as it is throws an
  `InvalidOperationException`. Changed: a codec that XISF 1.0 does not define, or that this version does not implement, throws an
  `XisfCompressionException` instead of a `NotSupportedException`; `ReadPixels`, `ReadPixelsAsync`, `ReadChannel` and
  `ReadChannelAsync` of an image whose samples do not fit in an array throw an `InvalidOperationException` instead of a
  `NotSupportedException`; a save of a text that XML 1.0 cannot hold throws an `InvalidOperationException` instead of an
  `ArgumentException`; the signing settings refused by a save name the parameter `options` (they named `signing`); a `MinKeySize`
  below 1024 is refused by `Open` and `Read` with the reading options, and by `VerifySignature` of an unsigned file, not only when a
  signature is verified. `XisfSignatureException` and `XisfCompressionException` are declared with the other exceptions. Every public
  method of `XisfFile` and the pixel methods of `XisfImage` list their exceptions in their XML documentation; the docs
  (`reliability.md`, `files.md`, `CONTRIBUTING.md`) state the same rule, and the reading options table of `files.md` lists
  `RequireValidSignature` and `SignatureVerification`.
- Public names and validation settled before 0.1.0 (#43). Breaking changes: `XisfReadOptions` and `XisfWriteOptions` have no positional
  parameters any more, and `XisfSignatureVerificationOptions` and `XisfSigningOptions` are records: all four are set with init
  properties (`new XisfReadOptions { MaxHeaderSize = ... }`) and derived with `with`. `XisfWriteOptions.Checksum` is renamed
  `ChecksumAlgorithm` (`Checksum` is the digest, as in `XisfDataBlock`). `XisfDataBlock.Compression` is an `XisfCompression?` (codec and
  shuffling; null for an uncompressed block or a codec unknown to XISF 1.0), the type of `XisfImage.Compression`; the attributes as
  written move to `CompressionAttribute` and `SubblocksAttribute` (was `Subblocks`). `XisfPropertyCollection.Get<T>` and
  `XisfTable.Get<T>` are renamed `GetValue<T>`, as `XisfProperty.GetValue<T>` and the pair of `TryGetValue<T>`.
  `XisfCompressionCodec.Lz4HC` and `XisfCompression.Lz4HC` are renamed `Lz4Hc`. `XisfSignatureSigner.Certificates` is an
  `IReadOnlyList<X509Certificate2>` instead of a mutable `X509Certificate2Collection`. Setting `XisfImage.Id`, `Uuid`, `ImageType` or
  `Offset` outside the rules of section 11.5.2 throws an `ArgumentException` (values read from a file are still kept as written and
  refused by a save). `XisfFile.Images` and `UnknownElements`, `XisfImage.FitsKeywords` and `UnknownElements` refuse a null item with
  an `ArgumentNullException`. Unchanged and documented: the read and write signature options keep the names of their types
  (`SignatureVerification`, `Signing`), and `XisfFitsKeyword` keeps empty texts for an absent value or comment, where the optional texts
  of properties and table fields are null.
- Reading is safe by default (#49). New defaults of `XisfReadOptions`: `MaxDecompressionRatio` is 1000 (with its 16 MiB floor), and
  the header limits take the values of `Untrusted`: `MaxHeaderSize` 4 MiB, `MaxXmlDepth` 32, `MaxReferenceExpansion` 4 Mi characters,
  `MaxTableCells` 256 Ki, `MaxBlockIndexElements` 4096, `MaxExternalResources` 16. The size limits (`MaxBlockSize`, `MaxPixelCount`,
  `MaxInputBytes`, `MaxTotalDecodedBytes`) stay large, so that PixInsight masters with blocks over 256 MiB and files over a gigabyte
  open without options; `XisfReadOptions.Untrusted` stays the tighter set. The message of an `XisfLimitExceededException` now ends
  with how to raise the limit (`XisfReadOptions.Default with { ... }`; `MaxDecompressionRatio = 0` for a nearly constant image).
