# Standard coverage

This page lists, section by section, how Eleris.XisfNet follows the [XISF 1.0 specification](https://pixinsight.com/doc/docs/XISF-1.0-spec/XISF-1.0-spec.html), revision 2 (version 1.02, October 2026), and what it does not do. "Supported" means that the feature is implemented and tested. The notes under each section are the limits you should know about.

The rule of the library is the one of section 7: what it writes satisfies every requirement of the specification that applies to it, and what it reads is accepted as widely as it safely can be. Where a file written by another program breaks a rule in a way that can still be understood, it is read; a save then writes it as the specification wants, or refuses with a message that names the rule when the library cannot decide for you.

## Overview

| Section of the specification | Status |
| --- | --- |
| 7 Conformance: unavailable objects, unknown elements and attributes | Supported |
| 7.1 Baseline encoder | Supported, and beyond |
| 7.2 Baseline decoder | Supported, and beyond |
| 8.1 Fundamental scalar types | Supported, the optional 128-bit types included |
| 8.2 Endianness | Supported |
| 8.3 Plain text serialization of scalars | Supported |
| 8.4 Properties, 8.4.4.1 to 8.4.4.6 scalar, complex, string, time point, vector and matrix types | Supported, the optional 128-bit types included |
| 8.4.3 Property format specifiers | Kept as text, not applied |
| 8.4.4.7 Table property type | Supported (see [Tables](tables.md)) |
| 8.5 Images: geometry, storage models, color spaces, representable range | Supported |
| 8.5.4.2 and Annex B Color space transformations | Not implemented: the library does not convert colors |
| 8.5.6, 8.5.7 Display function and its adaptive algorithm | The `DisplayFunction` element is read and written; the function is not applied or computed |
| 9.1, 9.2 Monolithic files | Supported |
| 9.1.2, 9.3, 9.4 Distributed units: header files, data blocks files | Supported |
| 9.5 Header, XML signature | Supported (see [Signatures](signatures.md)) |
| 9.6 File name suffixes | Supported |
| 10.1 to 10.4 Data blocks: attached, external, locations, byte order | Supported |
| 10.5 Checksums | Supported: SHA-1, SHA-256, SHA-512, SHA3-256, SHA3-512 |
| 10.6 Compression, sub-blocks, byte shuffling, every codec | Supported |
| 11.1 Property | Supported |
| 11.2 Structure, 11.3 Table | Supported |
| 11.4 Metadata | Supported |
| 11.5 Image, 11.5.1 and 11.5.2 attributes | Supported |
| 11.5.3.1 to 11.5.3.6 Astronomical image properties | Supported: the reserved identifiers get their types |
| 11.5.3.7 AstrometricSolution namespace | The reserved identifiers get their types; solutions are not evaluated |
| 11.6 FITSKeyword | Supported |
| 11.7 ICCProfile | Supported; the profile is not interpreted; verified on files saved by PixInsight |
| 11.8 RGBWorkingSpace | Supported; not verified against files saved by PixInsight |
| 11.9 DisplayFunction | Supported; verified on files saved by PixInsight |
| 11.10 ColorFilterArray | Supported; not verified against files saved by PixInsight |
| 11.11 Resolution | Supported; verified on files saved by PixInsight |
| 11.12 Thumbnail | Supported; verified on files saved by PixInsight |
| 11.13 Reference | Supported on read; a save writes the references expanded |
| XML Schema of revision 1 | Not used: headers are checked by the rules of the specification, not validated against the schema |

## Conformance (section 7)

- An object that the library cannot decode is unavailable, and the rest of the unit stays readable: a block compressed with an unknown codec, a block of a distributed unit that cannot be reached, a checksum that does not match. The error comes when its data is asked for (an `XisfException` that says why).
- Elements, attributes and properties that the library does not recognize are ignored, as section 7 requires, and kept: a save writes them back as they were (see [Files](files.md#the-structure-of-a-file)). Revision 1 says that core elements shall not contain elements that the specification does not define: such an element read inside an image or another core element is kept, and a save refuses it; extensions at the root are written back.

## Scalars, text and properties (sections 8.1 to 8.4, 11.1)

- Integers are read in every form of sections 8.3.1 and 8.3.2: decimal with a sign, binary (`0b`), octal (`0o`) and hexadecimal (`0x`). They are written in decimal. A value that does not fit its type is refused.
- Floating point values are written with the shortest text that reads back the same value, and the non-finite values as `NaN`, `+Inf` and `-Inf` (section 8.3.3); `nan`, `-nan`, `inf` and `-inf` are read too.
- Booleans are written `true` and `false`; `1`, `0` and any case of the words are read (section 8.3.4 does not say whether the words are case-sensitive).
- Leading and trailing white space of a value is ignored (section 8.3.5).
- Every type of section 8.4.4 is supported with its alternate names (`Byte`, `Short`, `UShort`, `Int`, `UInt`, `Float`, `Double`, `Complex`, `ByteArray`, `IVector`, `UIVector`, `Vector`, `ByteMatrix`, `IMatrix`, `UIMatrix`, `Matrix`, `Quad`), the optional 128-bit ones included (`Int128`, `UInt128`, `Float128`, `Complex128` and their vectors and matrices). `Float128` is held as its 16 bytes (`XisfFloat128`), since .NET has no binary128 number: values are written back bit for bit, text is read with correct rounding (ties to even; beyond 800 significant digits, the further digits count only by whether they are zeros) and written with the fewest digits that read back the same when rounded to nearest (at most 36).
- Strings are written as the text of the element, never in a `value` attribute (section 11.1.6); a string that XML 1.0 cannot hold (a control character) is written in a data block in UTF-8. A `value` attribute, written by some programs, is read. A string with the character U+0000, which section 8.4.4.3 excludes from XISF strings, or with half of a surrogate pair, which UTF-8 cannot encode, makes a save throw an `InvalidOperationException`; such a string read from a file is kept, and must be corrected before the file is saved.
- Time points are written in ISO 8601 extended format, with their fraction of second and their offset (`Z` for UTC). A time point without a zone is read as UTC (section 8.4.4.4).
- Empty vectors and matrices are written as inline blocks with an empty content (revision 1).
- The identifiers reserved by sections 11.4 and 11.5.3, `AstrometricSolution` (11.5.3.7) included, get the type of the specification when the program creates them; see [Properties](properties.md#read-and-set-values).
- The `format` attribute is kept as written; the library does not format values for display. Its syntax is checked (section 8.4.3), and a `TimePoint` has none (section 8.4.3.1): setting another throws an `ArgumentException`, a save refuses one read from a file. The `comment` attribute, whose use section 11.1.2 discourages, is kept and written back.

## Tables (sections 8.4.4.7, 11.2, 11.3)

- A table is written with its `Structure` inside it, before its rows, with `rows` and `columns`; cells as properties of their types are, never with `id`, `type` or `format`; strings never in a `value` attribute (revision 2 corrected the examples on this point).
- A `Structure` at the root, reached by a `Reference` from a table, is read; the root element is kept as an unknown element.
- Refused on read, with a message that names the table, the row and the cell: no structure or several, a structure without fields, two fields with one identifier, a field of type `Table`, a row with a number of cells other than the number of fields or with other content, `rows` or `columns` that do not match, a cell that is not a valid value of its type.
- Read leniently: `id`, `type` and `format` attributes on a cell are ignored; a `Reference` to a `Structure` defined inside another table, which section 11.3 does not allow, is followed; identifiers of fields read from a file are kept as written, as for properties; a save refuses one that breaks the identifier rule of section 8.4.1.
- A `Property` element of type `Table`, which section 11.1 does not allow, is kept as a property of an unknown type; a save refuses it.
- The specification does not say where a table may be besides an image and the root: a `Table` in the `Metadata` element is ignored on read, and a save refuses a table property in the metadata.
- A table with a field of a type that the library does not know is kept as an unknown element and written back.

## Metadata (section 11.4)

- A save writes the two properties that section 11.4 makes mandatory, `XISF:CreationTime` (a `TimePoint`) and `XISF:CreatorApplication`, and also `XISF:CreatorModule`, `XISF:CreatorOS`, `XISF:BlockAlignmentSize` and `XISF:MaxInlineBlockSize`, `XISF:ChecksumAlgorithms` when blocks have checksums, `XISF:CompressionCodecs` when blocks are compressed, and `XISF:CompressionLevel` when they are all compressed with one codec at one level (section 11.4.2). The other properties of the `Metadata` collection are written as they are; an `XISF:BriefDescription` longer than 256 characters is refused. `XISF:OutputHints` is not written by the library.
- The optional metadata properties of section 11.4 get their types when the program creates them (`XISF:BlockAlignmentSize` is a `UInt16`, `XISF:OriginalCreationTime` a `TimePoint`...). A file whose `XISF:CreationTime` is a `String`, as some versions of PixInsight write, is read as it is.

## Images (sections 8.5, 11.5)

- Any number of dimensions and channels, the sample formats `UInt8`, `UInt16`, `UInt32`, `UInt64`, `Float32`, `Float64`, `Complex32` and `Complex64`, both pixel storage models, the color spaces `Gray`, `RGB` and `CIELab`.
- `bounds` is written for every `Float32` and `Float64` image (0 to 1 when none is set), as section 11.5.1 requires; complex images, whose range is undefined, get none by default; the bounds of an integer image that are its default range are not written (section 11.5.1: they "should not be specified").
- `id` (`[_a-zA-Z][_a-zA-Z0-9]*`, unique among the images of the unit), `uuid` (a version 4 UUID in canonical text, written in lowercase), `imageType` (the 15 values of section 11.5.2) and `offset` (at least 0) are checked when a file is saved; a value read from a file that breaks these rules is kept, and must be corrected before the file is saved.
- The pixels of an image, and those of a thumbnail, are never written inline (section 11.5): a block small enough to be in the header is embedded.
- `orientation` is read and written; the library does not rotate pixels.
- The library transforms no image geometrically, so the rule of section 11.5.3.7 (remove the `AstrometricSolution` properties after a geometric transformation) is left to the program that does.
- The empty image cannot be created (section 8.5.1).
- An image without `RGBWorkingSpace` or `DisplayFunction` has a null `RgbWorkingSpace` or `DisplayFunction`: the library does not put in the defaults of section 8.5 (sRGB, and the identity function), which apply to how the image is shown.
- `uuid` is kept as written; the library does not generate UUIDs.
- `Image:GroupId` and `Image:SubgroupId` follow the rule of section 11.5.3.5 on save, and a subgroup needs a group.

## Structure (sections 9, 10)

- A monolithic file is written as section 9.2 says: `XISF0100`, the header length, a zero reserved field, the header from byte 16, then the attached blocks at multiples of `XISF:BlockAlignmentSize`, the gaps filled with zeros.
- The header starts with `<?xml version="1.0" encoding="UTF-8"?>` and an initial comment that names the format and the library; the root element is `xisf`, version `1.0`, with the XISF namespace and the schema location of section 9.5.
- A header file (`.xish`) holds the XML header alone (section 9.3). Data that starts with `XISF0100` is a monolithic file, whatever its name. Attached blocks are refused in a header file (section 10.1), and external blocks in a monolithic file (section 10.2).
- A data blocks file (`.xisb`) is written and read as section 9.4 says; a free element is one whose position is 0. Ids are random 64-bit numbers from xoshiro256\*\*, as section 9.4 recommends, seeded for each save from the cryptographic generator of .NET, written after the location as `0x` and 16 hexadecimal digits; decimal, hexadecimal, octal and binary ids are read (section 10.3); an id without prefix is decimal.
- `path(...)` locations are written relative to the header, with `@header_dir/`. Absolute paths and relative paths without `@header_dir` are read within the directories allowed (see [Distributed units](distributed.md#paths-allowed)). A URL or path extends to the last closing parenthesis.
- Checksums are written with the primary names (`sha-1`, `sha-256`...), the digest in lowercase hexadecimal; the alternate names and any case are read. A digest is computed on the stored bytes: decoded from base64 or hexadecimal, before decompression (section 10.6.2). A block whose checksum fails is never decompressed.
- Compressed sub-blocks that do not get smaller are stored uncompressed (revision 2); a block that compression does not make smaller is written without `compression`. Every compressed sub-block must decompress to exactly its announced size.
- For an embedded block, `compression` and `subblocks` are on the `Data` element (section 10.6). The specification does not say where the `checksum` and `byteOrder` of an embedded block go: the library writes them on the element of the block, and reads them from either.
- The `path(...)` and `url(...)` locations inside elements that the library does not interpret are not read: they are copied as they are into a distributed unit, and a save of a monolithic file refuses them (section 10.2). Their `inline:hex` and embedded hexadecimal blocks are written in lowercase.
- Blocks are written `inline:base64`, `embedded` (base64), attached, or in a data blocks file; `inline:hex` is read (any case) and never written.
- White space between the children of the root element is ignored (revision 1). Elements of other namespaces at the root, which revision 1 allows as extensions, are kept as unknown elements.
- A signed file gets a checksum on every block outside the header (sections 9.5 and 10.5).

## Optional elements (sections 11.6 to 11.13)

- `FITSKeyword`: names are written without padding and in upper case, values without padding, and the value of `COMMENT`, `HISTORY` and blank keywords empty, their text in the comment (section 11.6). A save refuses a name or a value outside the rules of FITS 4.0 (at most 8 characters among `A`-`Z`, `0`-`9`, `-`, `_`; no leading zero in the index of an indexed keyword of the standard; a string, logical, integer, real or complex value); a lowercase exponent and characters beyond ASCII in a string are accepted.
- `ICCProfile`: written without `byteOrder`, its embedded profile flag set (section 11.7).
- `RGBWorkingSpace`: the luminance coefficients are derived from the chromaticities and the D50 reference white on save (section 8.5.4.1). `XisfRgbWorkingSpace.Srgb` holds the values of the example of section 11.8. The gamma `sRGB` is read in any case.
- `DisplayFunction`: four values per parameter, in the order red (or gray), green, blue, lightness.
- `ColorFilterArray`: the letters `0`, `R`, `G`, `B`, `W`, `C`, `M`, `Y`, row by row. The library cannot know whether an image is mosaiced: setting a color filter array on an image that is not is up to the program (section 11.10).
- `Resolution`: `unit` is `inch` (the default) or `cm`.
- `Thumbnail`: two dimensions, `UInt8` or `UInt16`, gray or RGB with at most one alpha channel, no `bounds` (section 11.12). Its width and height are at most 1024 pixels, as section 11.12 recommends: `XisfThumbnail.Create` refuses more, and a save refuses a larger thumbnail read from a file.
- `Reference`: resolved on read, wherever it appears; a reference to a reference, which section 11.13 does not allow, is followed. A save writes each referenced element in full in place of its references.
- These elements are typed on images. At the root of the header, they are read through the references that point to them, and kept as unknown elements.

## Not supported

- The color space transformations of Annex B, the display function algorithm of sections 8.5.6 and 8.5.7, the evaluation of astrometric solutions (section 11.5.3.7: the equations of its projections and splines are given as images in the specification, and the library does not check that the layers of a solution are complete) and the interpretation of ICC profiles: the library stores these objects; applying them is left to the program.
- Property format specifiers (section 8.4.3) are kept, not applied.
