# Compatibility

Eleris.XisfNet reads the files of every XISF writer it was tried with, and writes files that other programs read. The first part of this page says what to write for a given program; the rest lists what is verified, and against which version. [Comparison](comparison.md) compares the libraries themselves.

## Writing files for other programs

Section 7.2 of the specification requires every decoder to read monolithic files of `UInt8`, `UInt16` and `Float32` gray or RGB images, in both pixel storages, with all the codecs: when you do not know the program, write that, uncompressed. The rest depends on what the reader supports:

| Reader | What to keep in mind |
| --- | --- |
| PixInsight | The reference implementation of XISF. It works on floating point pixels in the range 0 to 1, which is the default `Bounds` of `XisfImage.Create`. Zstandard (`zstd`) was added to XISF by revision 1 of the specification (September 2026): an older version of PixInsight may not read it; use `Lz4Hc` or `Zlib` for it. |
| Siril | Reads XISF files since version 1.2.1, through the libXISF library, and does not write them ([Siril documentation](https://siril.readthedocs.io/en/latest/file-formats/XISF.html)). libXISF reads zlib, LZ4 and LZ4HC; its Zstandard support can be left out when it is built. Write monolithic files, compressed with `Lz4Hc` or `Zlib` if at all. |
| The Python package `xisf` | Reads monolithic files of `UInt8`, `UInt16`, `UInt32`, `Float32` and `Float64` samples with every codec of XISF 1.0 (see [below](#python-implementation)); not `UInt64` or complex samples, not distributed units, not the optional image elements. |
| Programs built on FITS | Many astronomy programs work with FITS keywords. When a value matters to another program (the exposure time, the date, the filter), write it as a FITS keyword as well as an XISF property. |

<!-- example: compatibility-portable -->
```csharp
var image = XisfImage.Create<ushort>(pixels, width: 640, height: 480);
image.ImageType = "Light";
image.Properties.Set("Instrument:ExposureTime", 120.0);
image.FitsKeywords.Add(new XisfFitsKeyword("EXPTIME", "120.", "exposure time in seconds"));
image.FitsKeywords.Add(new XisfFitsKeyword("IMAGETYP", "'Light Frame'", "type of the image"));

var file = new XisfFile();
file.Images.Add(image);
file.Save("light.xisf", new XisfWriteOptions { Compression = XisfCompression.Lz4Hc });
```
<!-- /example -->

The reader accepts every form of XISF 1.0: all the codecs with or without byte shuffling, sub-blocks, every checksum, both byte orders, inline, embedded and attached blocks (see [Standard coverage](standard-coverage.md)). A file written by another program that does not read is a bug: report it as an issue, with the program and its version.

## Verification

This part lists what the tests and the runs on real files verify.

### Python implementation

The reference implementation is the Python package [`xisf`](https://pypi.org/project/xisf/), which reads and writes XISF files with numpy, and [python-lz4](https://pypi.org/project/lz4/) for the raw LZ4 blocks. The automated tests run against these versions, pinned in `tests/Eleris.XisfNet.Tests/Interop/requirements.txt`:

| Package | Version |
| --- | --- |
| `xisf` | 1.0.1 |
| `numpy` | 2.5.5 |
| `lz4` | 4.4.5 |
| `zstandard` | 0.26.0 |

The tests use Python 3.12. They run in the `interop` job of the continuous integration, and locally as described in [CONTRIBUTING.md](https://github.com/sputier/xisf-net/blob/main/CONTRIBUTING.md#interoperability-tests).

#### Files written by Eleris.XisfNet, read by Python

Every file is read by the Python package, which verifies the checksums, and every sample is compared bit for bit with what was written (floating point values included: zero, negative zero, infinities, NaN, the smallest and largest values).

| Verified | Details |
| --- | --- |
| Sample formats | `UInt8`, `UInt16`, `UInt32`, `Float32`, `Float64` |
| Pixel storage | Planar and Normal, for gray, RGB, four-channel and two-channel images |
| Geometry | One, two, three and four dimensions, one pixel, tiny and larger images |
| Block locations | Inline (base64) and attached blocks |
| Codecs | `zlib`, `lz4`, `lz4hc`, `zstd`, each with and without byte shuffling (`+sh`), at levels 1, 50, 100 and the default (`lz4` has no 50), byte shuffling having no effect on `UInt8` |
| Sub-blocks | Every codec, with and without shuffling, and a mix of noise and compressible data |
| Blocks that do not shrink | Stored uncompressed, as the specification says |
| Checksums | `sha-1`, `sha-256`, `sha-512`, `sha3-256`, `sha3-512`, on uncompressed and compressed blocks, and on property blocks; a damaged block is refused by Python |
| Several images | One file with images of different formats, storage and codecs, read in order |
| Properties | Every scalar type, `Boolean`, `String` (Unicode, XML special characters, line breaks, empty), `TimePoint`, vectors and matrices of all twelve element types, inline and attached, compressed or not; on the images and in the metadata |
| FITS keywords | Names, quoted and numeric values, comments with special characters, repeated keywords, `HISTORY` and `COMMENT` |
| Image attributes | Identifier, RGB color space, geometry, sample format, codec |

#### Files written by Python, read by Eleris.XisfNet

Files written by the Python package are read by this library and compared with the arrays that Python was given.

| Verified | Details |
| --- | --- |
| Sample formats | `UInt8`, `UInt16`, `UInt32`, `Float32`, `Float64`, gray, RGB, four channels, one to four dimensions |
| Codecs | `zlib`, `lz4`, `lz4hc`, `zstd`, with and without byte shuffling, at several levels, plus data that does not shrink |
| Checksums | `sha-1`, `sha-256`, `sha-512`, `sha3-256`, `sha3-512`, none; a damaged block is refused |
| Properties | Every scalar type (and the alternate names `Int`, `UInt`, `Float`, `Byte`, `Short`, `UShort`), `Boolean`, `String`, `TimePoint`, vectors and matrices of all twelve element types, inline and attached |
| FITS keywords | Values, comments and repeated keywords, read in the order of the file |
| Metadata | Properties of the `Metadata` element, and the creator application |

#### Raw LZ4 blocks

The blocks inside the `lz4` and `lz4hc` codecs are cross-checked with `lz4.block` of python-lz4, in both directions: blocks compressed by this library (fast mode and levels 1 to 12 of the high compression mode) are decompressed by python-lz4, and blocks compressed by python-lz4 with the same modes are decompressed by this library. The samples range from 3 bytes to 600 KB and include data that does not compress and data with long matches.

#### Not covered

What the Python package does not read or write cannot be compared with it:

* Pixels of `UInt64`, `Complex32` and `Complex64`. The package refuses these sample formats.
* Scalar `Complex32` and `Complex64` properties are read by the package as a pair of numbers, and it cannot write them. Vectors and matrices of complex numbers are compared.
* The reverse direction for what the package cannot write: the Normal pixel storage, several images in one file and sub-blocks are written by Eleris.XisfNet and read by Python (see above), but the package writes one image, in the planar storage, without sub-blocks. It reads big-endian blocks, which this library does not write.
* The optional image elements (resolution, color filter array, thumbnail, ICC profile...), which the package does not read.
* Distributed units (`.xish`) and signatures.

### PixInsight

A file written by PixInsight 1.9.3 (three `Float32` RGB images of 4144 x 2822 with a header of 1.2 MB) is read by tests of the library when it is on the machine. The file is large and not part of the repository, so these tests are skipped when it is absent, and in the continuous integration.

#### 43 files saved by PixInsight

The library was run on 43 files saved by PixInsight (versions 1.8.9 to 1.9.6, on Windows, macOS and Linux; 49 MB to 1.3 GB, 60 images in all, none compressed, `Float32` and `UInt8` samples). Every file was opened with `XisfFile.Open`, all the properties, keywords and optional elements were read, every pixel was read by rows, and the file was saved again, read again and also read with the Python package. These files belong to third parties and are not part of the repository; the tests in `PixInsightFormTests` reproduce the forms of `Resolution`, `DisplayFunction`, `Thumbnail` and `ICCProfile` and of a `String` creation time with synthetic data; the other lines of the table were checked by running the 43 files.

| Element | Seen in the files | Result |
| --- | --- | --- |
| `Resolution` | 22 files: `horizontal`, `vertical` and `unit="inch"`, always 72 | Read as it is, saved back identically |
| `DisplayFunction` | 21 files: `m`, `s`, `h`, `l` and `r`, four values each (red, green, blue, lightness; lightness midtones always 0.5), up to 19 significant digits, no `name` | Read to the last digit, saved back identically |
| `Thumbnail` | 22 files, one per image: `UInt8`, two dimensions, 400 pixels wide, `Gray` or `RGB`, no `pixelStorage`, no `bounds`, attached block | Decoded; its bytes are those of the block; saved back identically |
| `ICCProfile` | 4 files: no attribute but the location, inline in base64 (3 files) or attached (1 file) | The bytes are those of the block. PixInsight leaves the embedded profile flag clear; a save sets it, as section 11.7 requires, and changes nothing else |
| Properties and `FITSKeyword` | All files, 11 property types: `String`, `Float64`, `F64Vector`, `F64Matrix`, `Boolean`, `TimePoint`, `UInt16`, `UInt32`, `Int32`, `Float32`, `UI32Vector` | Read; saved back with the same values |
| `Metadata` | `XISF:CreationTime` is a `String` (an ISO 8601 date) in most files and a `TimePoint` in the others; `XISF:BlockAlignmentSize` and `XISF:MaxInlineBlockSize` are `UInt16` | Read as they are; a save writes its own values for the properties that describe the file |

No element was left in `UnknownElements`, no exception or warning was raised, and the pixels read from a saved copy are those of the original (also read by the Python package, bit for bit). `ColorFilterArray` and `RGBWorkingSpace` are in none of the files: their forms are still written from the specification only, and remain unverified against PixInsight.
