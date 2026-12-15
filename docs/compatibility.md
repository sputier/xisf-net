# Compatibility

Eleris.XisfNet is checked against other implementations of XISF, so that the files it writes can be read elsewhere and the files written elsewhere can be read by it. This page lists what is verified, and against which version.

## Python implementation

The reference implementation is the Python package [`xisf`](https://pypi.org/project/xisf/), which reads and writes XISF files with numpy, and [python-lz4](https://pypi.org/project/lz4/) for the raw LZ4 blocks. The automated tests run against these versions, pinned in `tests/Eleris.XisfNet.Tests/Interop/requirements.txt`:

| Package | Version |
| --- | --- |
| `xisf` | 1.0.1 |
| `numpy` | 2.5.5 |
| `lz4` | 4.4.5 |
| `zstandard` | 0.26.0 |

The tests use Python 3.12. They run in the `interop` job of the continuous integration, and locally as described in [CONTRIBUTING.md](https://github.com/sputier/xisf-net/blob/main/CONTRIBUTING.md#interoperability-tests).

### Files written by Eleris.XisfNet, read by Python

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

### Files written by Python, read by Eleris.XisfNet

Files written by the Python package are read by this library and compared with the arrays that Python was given.

| Verified | Details |
| --- | --- |
| Sample formats | `UInt8`, `UInt16`, `UInt32`, `Float32`, `Float64`, gray, RGB, four channels, one to four dimensions |
| Codecs | `zlib`, `lz4`, `lz4hc`, `zstd`, with and without byte shuffling, at several levels, plus data that does not shrink |
| Checksums | `sha-1`, `sha-256`, `sha-512`, `sha3-256`, `sha3-512`, none; a damaged block is refused |
| Properties | Every scalar type (and the alternate names `Int`, `UInt`, `Float`, `Byte`, `Short`, `UShort`), `Boolean`, `String`, `TimePoint`, vectors and matrices of all twelve element types, inline and attached |
| FITS keywords | Values, comments and repeated keywords, read in the order of the file |
| Metadata | Properties of the `Metadata` element, and the creator application |

### Raw LZ4 blocks

The blocks inside the `lz4` and `lz4hc` codecs are cross-checked with `lz4.block` of python-lz4, in both directions: blocks compressed by this library (fast mode and levels 1 to 12 of the high compression mode) are decompressed by python-lz4, and blocks compressed by python-lz4 with the same modes are decompressed by this library. The samples range from 3 bytes to 600 KB and include data that does not compress and data with long matches.

### Not covered

What the Python package does not read or write cannot be compared with it:

* Pixels of `UInt64`, `Complex32` and `Complex64`. The package refuses these sample formats.
* Scalar `Complex32` and `Complex64` properties are read by the package as a pair of numbers, and it cannot write them. Vectors and matrices of complex numbers are compared.
* The reverse direction for what the package cannot write: the Normal pixel storage, several images in one file and sub-blocks are written by Eleris.XisfNet and read by Python (see above), but the package writes one image, in the planar storage, without sub-blocks. It reads big-endian blocks, which this library does not write.
* The optional image elements (resolution, color filter array, thumbnail, ICC profile...), which the package does not read.
* Distributed units (`.xish`) and signatures.

## PixInsight

A file written by PixInsight 1.9.3 (three `Float32` RGB images of 4144 x 2822 with a header of 1.2 MB) is read by tests of the library when it is on the machine. The file is large and not part of the repository, so these tests are skipped when it is absent, and in the continuous integration.
