# Standard coverage

This page lists, section by section, how Eleris.XisfNet follows the [XISF 1.0 specification](https://pixinsight.com/doc/docs/XISF-1.0-spec/XISF-1.0-spec.html), revision 2 (version 1.02, October 2026): every requirement ("shall", "must") and every recommendation ("should", "recommended") of the specification, and what the library does with it.

The rule of the library is the one of section 7: what it writes satisfies every requirement and every recommendation of the specification that applies to it, unless a reason is given below. What it reads is accepted as widely as the specification allows: a decoder must refuse little, and a file written by another program that breaks a rule in a way that can still be understood is read. Such a value is kept as it was read, and a save refuses it with an `InvalidOperationException` that names the section, until the program corrects it; a value set by the program is refused when it is set, with an `ArgumentException`.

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
| 8.4.3 Property format specifiers | Checked and kept as text; not applied (display) |
| 8.4.4.7 Table property type | Supported (see [Tables](tables.md)) |
| 8.5 Images: geometry, storage models, color spaces, representable range | Supported |
| 8.5.4.2 and Annex B Color space transformations | Not applied: the library converts no colors |
| 8.5.6, 8.5.7 Display function and its adaptive algorithm | The `DisplayFunction` element is read and written; the function is not applied or computed |
| 9.1, 9.2 Monolithic files | Supported |
| 9.1.2, 9.3, 9.4 Distributed units: header files, data blocks files | Supported |
| 9.5 Header, XML signature | Supported (see [Signatures](signatures.md)) |
| 9.6 File name suffixes | Supported for the files the library names |
| 10.1 to 10.4 Data blocks: attached, external, locations, byte order | Supported |
| 10.5 Checksums | Supported: SHA-1, SHA-256, SHA-512, SHA3-256, SHA3-512 |
| 10.6 Compression, sub-blocks, byte shuffling, every codec | Supported |
| 11.1 to 11.4 Property, Structure, Table, Metadata | Supported |
| 11.5 Image, 11.5.1 and 11.5.2 attributes | Supported |
| 11.5.3.1 to 11.5.3.6 Astronomical image properties | Supported: the reserved identifiers get their types |
| 11.5.3.7 AstrometricSolution namespace | Stored and preserved; solutions are not evaluated |
| 11.6 to 11.12 FITSKeyword, ICCProfile, RGBWorkingSpace, DisplayFunction, ColorFilterArray, Resolution, Thumbnail | Supported; `ColorFilterArray` and `RGBWorkingSpace` not verified against files saved by PixInsight |
| 11.13 Reference | Supported on read; a save writes the references expanded |
| XML Schema of revision 1 | Not used: headers are checked by the rules of the specification, not validated against the schema |

## Checklist

One line per rule. Level: **R** a requirement, **r** a recommendation, **-** a case the specification does not settle. Status, by its first word:

- **Met**: the library does what the rule says, and the tests check it.
- **Fixed**: the library did not, and does since issue #58 (see the [changelog](https://github.com/sputier/xisf-net/blob/main/CHANGELOG.md)).
- **Leniency**: the library accepts what breaks the rule, for the reason given; a save never writes what breaks a requirement.
- **Out of scope**: the rule binds a program that displays, converts, evaluates or creates the data (the specification scopes it to "any implementation that declares support for that feature", section 7), not a library that stores it; the reason is given.

Totals: 138 rules, 85 met, 24 fixed, 15 leniencies, 14 out of scope.

### Conformance (section 7)

| Rule | Level | Status |
| --- | --- | --- |
| An encoder writes only units that satisfy every requirement applicable to what it writes | R | Fixed: the refusals at save listed on this page |
| A decoder treats an object it does not support as unavailable and keeps the rest accessible | R | Met: an `XisfException` says why when its data is asked for |
| A decoder should report the situation to the user | r | Met: the message of the exception |
| Unrecognized elements, attributes and properties are ignored | R | Met: kept, and written back where the rules allow (see section 9.5) |
| Baseline encoder (7.1): monolithic file, Metadata, 8 to 64-bit scalars, one image, attached block, planar, `UInt16`, gray and RGB | R | Met |
| Baseline decoder (7.2): monolithic files, several images, inline, embedded and attached blocks, both byte orders, planar and normal, `UInt8`, `UInt16`, `Float32`, gray and RGB | R | Met |
| Baseline decoder: verify SHA-1, SHA-256 and SHA-512 checksums; decompress every codec, `zstd` and uncompressed sub-blocks included | R | Met |
| An encoder that needs readers older than revision 1 should use codecs other than `zstd` | r | Met: no compression by default; [Compatibility](compatibility.md) says when to choose `zlib` or `lz4hc` |

### Scalars, endianness and text (sections 8.1 to 8.3)

| Rule | Level | Status |
| --- | --- | --- |
| 8, 16, 32 and 64-bit scalars; NaN and infinities serialized and deserialized | R | Met |
| 128-bit scalars (optional) | - | Met: `Int128`, `UInt128`, `XisfFloat128` (bit for bit, text read with correct rounding, written with at most 36 digits) |
| Structural integers (header length, block index) little-endian | R | Met |
| ICC profiles big-endian, other blocks in either byte order | R | Met: both read; the library writes little-endian |
| Plain text of scalars follows the rules of 8.3 | R | Met: integers in decimal, floats in the shortest text that reads back the same |
| Integers read in decimal, binary (`0b`), octal (`0o`) and hexadecimal (`0x`) | R | Met; a value that does not fit its type is refused |
| Encoders should write `NaN`, `+Inf`, `-Inf`; decoders accept `nan`, `-nan`, `inf`, `-inf` too | R/r | Met |
| Booleans written `true` and `false`; decoders accept `1` and `0` | R | Met |
| Booleans in another case (`True`), floats such as `1.` or `Infinity`, decimal integers with leading zeros | - | Leniency: section 8.3 does not ask decoders to refuse them, and their value is unambiguous |
| Leading and trailing white space: not written, ignored on read | R/r | Met |

### Properties (sections 8.4, 11.1)

| Rule | Level | Status |
| --- | --- | --- |
| Identifier `[_a-zA-Z][_a-zA-Z0-9]*(:[_a-zA-Z][_a-zA-Z0-9]*)*`, no length limit | R | Fixed: refused when set (as before), and now at save when read from a file |
| Identifier unique for its object | R | Fixed: a file may repeat one (both kept, `Find` gives the first); a save refuses the repetition |
| Format specifier: tokens `width`, `fill`, `align`, `sign`, `precision`, `float`, `bool`, `base`, `unit`, white space ignored | R | Fixed: refused when set, and at save when read from a file |
| No format specifier on a `TimePoint` (8.4.3.1) | R | Fixed |
| Decoders apply format specifiers to structured values; decoders claiming support should apply them (11.1) | R/r | Out of scope: specifiers shape the text a program displays; the library gives values, not text |
| Complex numbers stored as two contiguous scalars, real part first | R | Met |
| Strings in UTF-8, Unicode 5.1 or later, no surrogate code point | R | Met: half of a surrogate pair refused at save |
| No U+0000 in a string (8.4.4.3) | R | Fixed: refused at save; a string read from a file with one is kept until the save |
| Time points in ISO 8601 extended format, full stop before fractions; a zone should be given, UTC+0 when absent | R/r | Met: written with the fraction and the offset (`Z` for UTC) |
| Time points in another form that .NET parses | - | Leniency: section 8.4.4.4 does not ask decoders to refuse them; PixInsight writes ISO 8601 |
| Vectors and matrices contiguous, matrices in row order; empty ones as an inline block with an empty content | R | Met |
| Property elements in `Metadata`, an `Image` or the root; never of type `Table` (11.1) | R | Fixed: a `Property` of type `Table` read from a file is kept as an unknown type, and refused at save |
| `id` and `type` attributes; scalars and complex numbers in `value` | R | Met |
| A string has no `value` attribute; its text is its value, white space preserved | R | Met: written as text, or in a data block when XML 1.0 cannot hold it |
| A string in a `value` attribute | - | Leniency: section 11.1 does not ask decoders to refuse it; a save writes it as text |
| Vectors with `length`, matrices with `rows` and `columns`, value in a data block | R | Met |
| The use of property comments is discouraged | r | Leniency: a comment set by the program or read from a file is written; dropping it would lose data |
| The alternate type names (`Byte`, `Double`, `Matrix`...) | R | Met: read, and written back as read |

### Tables (sections 8.4.4.7, 11.2, 11.3)

| Rule | Level | Status |
| --- | --- | --- |
| At least one field; field identifiers unique and valid; no field of type `Table`; as many fields as columns | R | Fixed: a field identifier read from a file that breaks 8.4.1 is refused at save; the rest was met |
| Each cell a valid value of its field's type, randomly accessible | R | Met: refused on read with the table, row and cell |
| A `Table` holds a unique `Structure` or a unique `Reference`, the structure before the rows | R/r | Met |
| A `Reference` to a structure that is a child of the root | R | Leniency: a structure inside another table is followed on read; a save writes structures inline |
| A standalone `Structure` has a `uid` | R | Met: kept; the library writes structures inline |
| `id`, `rows` and `columns` match the content | R | Met: refused on read when they do not |
| Each row holds only `Cell` elements, one per field; cells have no `id`, `type` or `format` | R | Met on write |
| `id`, `type` or `format` on a cell | - | Leniency: ignored on read, as section 7 asks for attributes that are not recognized |
| Headers and captions used as titles, field formats applied by decoders | r | Out of scope: display |
| Table comments discouraged | r | Leniency: written when set, as for properties |
| Vectors and matrices recommended over tables for large data | r | Out of scope: the choice of the program |
| A table in the `Metadata` element | - | Met: section 11.4 gives the metadata `Property` elements only; ignored on read, refused at save |

### Images (sections 8.5, 11.5)

| Rule | Level | Status |
| --- | --- | --- |
| No empty image | R | Met: cannot be created |
| Planar and normal storage in the orders of 8.5.3 | R | Met |
| The first alpha channel is the transparency; viewing conditions augment the color model | r | Out of scope: what the channels mean is for the program |
| Annex B transformations whenever an image is stored in a color space other than RGB, or gray is computed from RGB | R | Out of scope: see [below](#not-implemented-and-why) |
| RGB working space relative to D50, coefficients in 0 to 1, luminance derived from the chromaticities | R | Met: the luminance is derived on save |
| Default working space sRGB, default display function the identity | R | Met: a null `RgbWorkingSpace` or `DisplayFunction` means these defaults |
| A decoder claiming display functions implements 8.5.6; the adaptive algorithm of 8.5.7 for encoders claiming them | R/r | Out of scope: see [below](#not-implemented-and-why) |
| Pixel data in a single block, never inline | R | Met: a block small enough for the header is embedded |
| `geometry` and `sampleFormat` on every image, every dimension above 0 | R | Met |
| `bounds` on every `Float32` and `Float64` image | R | Met: 0 to 1 when none is set |
| No `bounds` when they are the default range of an integer image | r | Fixed |
| `imageType` one of the 15 values | R | Met: refused when set, and at save when read from a file |
| `imageType` written for raw bias, dark, flat and light frames | R | Out of scope: which frames are raw is known by the program |
| `pixelStorage` planar and `colorSpace` gray when absent | R | Met |
| `offset` at least 0, not used systematically | R/r | Met for the value; when to use one is the program's choice |
| A decoder should apply `orientation` for display, must not for processing | R/r | Met: the library never rotates pixels; display is out of scope |
| `id` `[_a-zA-Z][_a-zA-Z0-9]*`, unique in the unit | R | Met: refused when set, and at save when read from a file |
| `uuid` a version 4 UUID | R | Fixed: refused when set and at save; written in lowercase |
| UUIDs generated with xoshiro256\*\* | r | Out of scope: the library generates no UUID; `Guid.NewGuid()` gives version 4 UUIDs from the system generator |

### Astronomical properties (section 11.5.3)

| Rule | Level | Status |
| --- | --- | --- |
| Reserved identifiers with their types | R | Met: a property created by the program gets the type of the specification |
| A reserved property read from a file with another type | - | Leniency: kept as read; see [questions](#open-questions) |
| `Image:GroupId` and `Image:SubgroupId` follow `[_a-zA-Z0-9][_a-zA-Z0-9-.]*`; no subgroup without a group | R | Fixed: refused at save |
| `Processing:History` preserved; decoders do not rely on it | R | Met: kept as written |
| Encoders should write these properties; their meaning (ICRS and 2000.0 defaults, IAU names, binned pixel sizes, center versus solution) | r | Out of scope: the program knows the observation |

### Astrometric solutions (section 11.5.3.7)

| Rule | Level | Status |
| --- | --- | --- |
| Rules for "a decoder of astrometric solutions": evaluate in double precision, use the highest layer, never invert or recompute | R | Out of scope: see [below](#not-implemented-and-why) |
| A decoder that does not support the major revision preserves every property; an encoder that only preserves leaves them untouched | R | Met: every property is kept and written back as read |
| An encoder that generates a solution writes both directions of every layer | R | Out of scope: the library generates no solution |
| Remove the solution after a geometric transformation other than the exact ones | R | Out of scope: the library transforms no image |

### Structure of files (sections 9.1 to 9.4, 9.6)

| Rule | Level | Status |
| --- | --- | --- |
| A unit is one header and zero or more blocks | R | Met |
| Monolithic file: `XISF0100`, header length little-endian, zero reserved field, header from byte 16, zeros in unused space | R | Met |
| A header file (`.xish`) holds the header alone | R | Met: data that starts with `XISF0100` is a monolithic file, whatever its name |
| Data blocks file: `XISB0100`, zero reserved field, first node at byte 16, nodes and 40-byte elements little-endian, unique ids, free elements at position 0 with length 0, uncompressed length 0 when not compressed, zeros in unused space | R | Met |
| Block index ids from xoshiro256\*\* | r | Fixed: seeded for each save from the cryptographic generator |
| Monolithic files `.xisf`, header files `.xish`, data blocks files `.xisb` (9.6) | R | Leniency: the library names the `.xisb` file; the path of a monolithic or header file is the program's (see [questions](#open-questions)) |

### Header (section 9.5)

| Rule | Level | Status |
| --- | --- | --- |
| Valid XML 1.0 in UTF-8, beginning with `<?xml version="1.0" encoding="UTF-8"?>` | R | Met |
| An initial comment should say the document is an XISF unit; decoders do not rely on it | R/r | Met |
| One `xisf` root, `version="1.0"`, with the XISF namespace and schema location; no character data | R/r | Met |
| White space between the children of the root ignored | R | Met |
| Extension elements are children of the root | R | Met: written back there |
| Extension elements in another namespace than XISF | r | Leniency: an unknown XISF element at the root of a file read is written back, since it may be an element of a later revision |
| Core elements contain no element that XISF does not define | R | Fixed: such an element read inside an image or another core element is kept, and refused at save |
| Signature: detached, after the root, covering the root and its content, a checksum on every block outside the header, no reformatting after signing; decoders isolate the root | R | Met (see [Signatures](signatures.md)); signing refuses SHA-1 checksums, which no longer protect a signed file |

### Data blocks (section 10)

| Rule | Level | Status |
| --- | --- | --- |
| The location is defined by the header | R | Met |
| No attached block in a distributed unit, no external block in a monolithic file | R | Fixed: refused on read already; a save now refuses an unknown element with a `url(...)` or `path(...)` block in a monolithic file |
| `inline:base64`, `inline:hex`, `embedded` with a `Data` child holding only its encoded content, white space ignored | R | Met: blocks written in base64 |
| Hexadecimal in lowercase | R | Fixed: the hexadecimal blocks of unknown elements are written in lowercase; hexadecimal is read in any case |
| `url(...)`, `path(...)` with UNIX paths and `@header_dir`, the index id as an unsigned integer, preferably hexadecimal; absolute paths avoided | R/r | Met: written relative, `0x` and 16 hexadecimal digits; see [Distributed units](distributed.md) |
| `byteOrder` absent on `ICCProfile`, little-endian by default | R | Met |
| `byteOrder` not used for byte data | r | Leniency: blocks copied as stored from a file keep their byte order, since their item size is not known; the library writes none for its own blocks |
| Checksums verified before the block is available, on the stored bytes; a failed block is never decompressed | R | Met |
| A failed checksum should be reported, and should stop the load of a batch | r | Met: an `XisfException`; stopping a batch is the program's choice |
| Digests in lowercase hexadecimal; SHA-1 supported by encoders, SHA-256 and SHA-512 by decoders | R | Met: SHA-1, SHA-256, SHA-512, SHA3-256, SHA3-512, any case and alternate names read |
| SHA-1 recommended for general use | r | Met: available; the default is no checksum, as checksums are optional |
| `compression` syntax, unknown codec unavailable, `compression` and `subblocks` on the `Data` element of an embedded block | R | Met |
| Sub-blocks compressed independently, contiguous, shuffling before division; uncompressed when compression does not shrink them; decompressed size verified | R | Met |
| A block that compression does not reduce is written without `compression` | r | Met |
| Shuffling: trailing bytes unaltered; codecs in their formats (zlib, LZ4 block, one Zstandard frame per sub-block) | R | Met |
| `zstd` (with `+sh` for items of 16 bits or more) and `zlib` recommended | r | Met: available; the codec is chosen by the program |
| `checksum` and `byteOrder` of an embedded block | - | Met: the specification does not say where; written on the element of the block, read from it or from the `Data` element |

### Metadata (section 11.4)

| Rule | Level | Status |
| --- | --- | --- |
| One `Metadata` element of `Property` elements, with `XISF:CreationTime` (`TimePoint`) and `XISF:CreatorApplication` | R | Met |
| `XISF:CreatorApplication` holds the name and the version | R | Fixed: `Eleris.XisfNet` and its version by default; a blank value is refused |
| `XISF:CreationTime` as a `String` | - | Leniency: PixInsight writes it so (38 of 43 files, see [Compatibility](compatibility.md)); a save writes a `TimePoint` |
| `XISF:ChecksumAlgorithms` when blocks have checksums | r | Fixed |
| `XISF:CompressionCodecs` when blocks are compressed | r | Met |
| No `XISF:CompressionLevel` for blocks of different codecs or parameters | r | Fixed: written only for one codec at one level |
| `XISF:CreatorOS` one of `FreeBSD`, `Linux`, `macOS`, `Windows` | R | Met (`Unknown` elsewhere) |
| `XISF:BriefDescription` at most 256 characters | r | Fixed: refused at save |
| `XISF:BlockAlignmentSize` and `XISF:MaxInlineBlockSize` (`UInt16`) | - | Met: written with the options |
| Decoders do not rely on `XISF:OutputHints` | R | Met: not interpreted, not written |
| Lists separated by new lines; the other optional properties should be written when appropriate | R/r | Out of scope: the text of the program |

### Optional elements (sections 11.6 to 11.13)

| Rule | Level | Status |
| --- | --- | --- |
| `FITSKeyword` names comply with FITS 4.0: at most 8 characters among `A`-`Z`, `0`-`9`, `-`, `_`, no leading zero in an index | R | Fixed: lower case is written in upper case; other names refused at save (the index rule for the indexed keywords of the standard) |
| FITS values: quoted string, `T`/`F`, integer, real, complex | R | Fixed: refused at save |
| A lowercase exponent in a real, characters beyond ASCII in a string, comments and card length not checked | - | Leniency: to keep the files of other programs writable (see [questions](#open-questions)) |
| Names not padded | R | Met |
| Values not padded | r | Fixed |
| `HISTORY` and `COMMENT` with an empty value | R | Met: the text goes to the comment (also for a blank name) |
| A FITS-compatible decoder loads every keyword | R | Met: in order |
| `ICCProfile` unaltered but its embedded profile flag, set to one; no `byteOrder` | R | Met |
| `RGBWorkingSpace` `x`, `y`, `Y`, `gamma` (a number above 0 or `sRGB`), D50, `Y` derived by the encoder | R | Met |
| `DisplayFunction` `m`, `s`, `h`, `l`, `r` with four values each | R | Met |
| `ColorFilterArray` `pattern` of `width` x `height` filters among `0RGBWCMY`, sizes above 0 | R | Met |
| A color filter array only on a mosaiced image; a name recommended | R/r | Out of scope: whether an image is mosaiced, and the name, are known by the program |
| `Resolution` above 0, `unit` `inch` or `cm`, 72 per inch by default | R | Met |
| `Thumbnail`: two dimensions, `UInt8` or `UInt16`, gray or RGB with at most one alpha channel, no `bounds` | R | Met |
| `Thumbnail` at most 1024 pixels wide and high | r | Fixed: refused by `XisfThumbnail.Create` and at save |
| No `ColorFilterArray`, `Thumbnail` or reference to one in a thumbnail | R | Fixed: refused at save |
| The thumbnail of a mosaiced image is demosaiced | R | Out of scope: the pixels are the program's |
| Optional elements child of an `Image`, or of the root with a `uid` (recommended) and referenced | R/r | Met: written in the image; read at the root through references |
| `Reference` has `ref` only, its target in the unit, no chain | R | Met: the library writes none; missing or ambiguous targets and cycles refused on read |
| A reference to a reference | - | Leniency: followed, within the bounds of `MaxReferenceExpansion` |
| References should be used to avoid duplicate serializations | r | Leniency: a save writes each element in full in its image (see [questions](#open-questions)) |

## Not implemented, and why

Section 7 says that "several sections of this specification define requirements for implementations claiming support for a particular feature; these requirements apply to any implementation that declares support for that feature". The library declares support for storing these objects, not for applying them:

- **Color space transformations (8.5.4.2, Annex B).** Annex B is normative, and its transformations apply "whenever an image is serialized in a color space different from RGB or grayscale components have to be computed from RGB pixel data". The library never does either: it writes the samples the program gives, in the color space the program declares, and returns them as stored. A program that converts colors (to show a CIE L\*a\*b\* image, or to write one) must use Annex B and the `RgbWorkingSpace` of the image, which the library reads and writes.
- **Display function (8.5.6) and adaptive display function (8.5.7).** 8.5.6 binds "a decoder that claims support of display functions", 8.5.7 is recommended "for all encoders claiming support for display functions": both shape how an image is shown. The library reads and writes the `DisplayFunction` element and its parameters to the last digit, and shows nothing.
- **Evaluation of astrometric solutions (11.5.3.7).** The rules bind "a decoder of astrometric solutions" and an encoder that generates one. The library stores the properties of a solution with their types and preserves them unchanged, which is what section 11.5.3.7 asks of an implementation that does not interpret them. The equations of the projections (Annex A, informative) and of the distortion models are for the program that computes coordinates.
- **Property format specifiers (8.4.3).** Section 11.1 says that decoders "claiming support for property format specifiers should apply them, as appropriate, to generate plain text representations": the library gives values, not text for display. It checks the syntax of the specifiers it writes.
- **ICC profiles (11.7).** Interpreting a profile is color management; the library stores its bytes unaltered but for the embedded profile flag.

## Open questions

These choices keep files saved by PixInsight, or the programs that use the library, working where the specification could be read more strictly. Each stays until the maintainer decides:

1. **Reserved properties read with another type.** `XISF:CreationTime` is a `String` in 38 of 43 files saved by PixInsight, and a save replaces it. Other reserved properties (`XISF:OriginalCreationTime`, the astronomical ones) read with another type are written back as read: refusing them could refuse files of PixInsight whose forms were not all checked.
2. **FITS text beyond the rules.** Strings beyond ASCII, lowercase exponents and comments (FITS allows ASCII 32 to 126) are accepted, and the length of a card (80 characters) is not checked: XISF stores keywords as attributes, and whether PixInsight writes longer or non-ASCII keywords is not verified. Names of more than 8 characters (`HIERARCH`) are refused.
3. **File name suffixes (9.6).** `Save` and `SaveDistributed` write to the path the program gives, which can be a temporary name; enforcing `.xisf` and `.xish` would refuse it.
4. **References on save (11.13, recommended).** A save writes optional elements, keywords and properties in full in each image rather than once at the root with references: each image stays self-contained, and readers that do not resolve references still see them.
5. **Unknown XISF elements at the root.** Written back, although section 9.5 recommends another namespace for extensions: they may come from a later revision.
