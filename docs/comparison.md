# Comparison with other XISF libraries

Several libraries read or write XISF. This page compares them with Eleris.XisfNet, from what their public documentation and source say, as of December 2026. When something is not stated there, the table says so rather than guessing. Corrections are welcome as issues.

No performance comparison is made: [Performance](performance.md) measures this library only, against the reference codecs.

## The libraries

| Library | Language | License | Reads | Writes | Dependencies |
| --- | --- | --- | --- | --- | --- |
| Eleris.XisfNet | C# (.NET 10) | MIT | Yes | Yes | None |
| [PCL](https://pixinsight.com/developer/pcl/doc/html/XISF_8h_source.html), the PixInsight Class Library | C++ | [PCL License](https://gitlab.com/pixinsight/PCL/-/raw/master/COPYING.md): free, for PixInsight modules and scripts only | Yes | Yes | Part of PCL |
| [`xisf`](https://pypi.org/project/xisf/) (Python) | Python | GPL-3.0-or-later | Yes | Yes | numpy, and Python packages for the codecs |
| [libXISF](https://gitea.nouspiro.space/nou/libXISF) | C++17 | GPL-3.0-or-later | Yes | Yes | zlib, lz4, pugixml; zstd optional |
| [XisfLib.Core](https://www.nuget.org/packages/XisfLib.Core) | C# (.NET 8 and 10) | MIT | Yes | Yes | K4os.Compression.LZ4, ZstdSharp.Port |
| [xisf-rs](https://lib.rs/crates/xisf-rs) | Rust | MIT | Yes | No | libxml2, lz4, zstd |

PCL is the implementation of PixInsight, by the authors of the specification. Its license allows its use only to build PixInsight extensions: it cannot be used in another program. libXISF is used by KStars and INDI, and by Siril to read XISF files. The Python package is the one the tests of this library run against (see [Compatibility](compatibility.md#python-implementation)).

## Features

| Feature | Eleris.XisfNet | PCL | `xisf` (Python) | libXISF | XisfLib.Core | xisf-rs |
| --- | --- | --- | --- | --- | --- | --- |
| Distributed units (`.xish`, `.xisb`) | Read and write | Not stated | No (monolithic only) | Not stated | Read and write | Read, in part |
| Codecs: zlib, LZ4, LZ4HC, Zstandard, byte shuffling | All | All | All | All | All; shuffling stated for LZ4HC and Zstandard | The four codecs; shuffling not stated |
| Checksums: SHA-1, SHA-2, SHA-3 | All, verified and written | All | All | Not stated | Written on request | Verified |
| Sample formats | All 8 | Not stated | `UInt8` to `UInt32`, `Float32`, `Float64` | All 8 | Not stated | Integers, floats and complex |
| Several images in one file | Read and write | Read and write | Read; writes one | Not stated | Not stated | Not stated |
| Property types | All, with tables and 128-bit types | Not stated | Scalars, vectors, matrices; no complex, no tables | Scalars, complex, strings, time points, vectors, matrices | Not stated | Not stated |
| FITS keywords | Yes | Yes | Yes | Yes | Not stated | Yes |
| Optional image elements | All six | Not stated | No | ICC profile, color filter array, thumbnail | Not stated | All six |
| `Reference` elements | Yes | Not stated | Not stated | Not stated | Not stated | Yes |
| XML signatures | Verified and written | Not stated | Not stated | Not stated | Not stated | No |
| Images larger than an array (read by rows) | Yes | Not stated | Not stated | Not stated | Not stated | No (no sub-blocks) |
| Limits for untrusted files | Yes ([Reliability](reliability.md)) | Not stated | Not stated | Not stated | Not stated | Not stated |

"All six" optional image elements are `ICCProfile`, `RGBWorkingSpace`, `DisplayFunction`, `ColorFilterArray`, `Resolution` and `Thumbnail`.

## Sources

- PCL: the [XISF.h header](https://pixinsight.com/developer/pcl/doc/html/XISF_8h_source.html) (PCL 2.16.0) lists the codecs, with and without byte shuffling, the five checksum algorithms and both byte orders; the [license](https://gitlab.com/pixinsight/PCL/-/raw/master/COPYING.md), version 3.0.
- `xisf` 1.0.1: its [project page](https://github.com/sergio-dr/xisf) lists the sample formats, codecs, checksums, property types and elements it supports, and that it writes a single image. The tests of this library check its codecs and checksums in both directions.
- libXISF 0.2.17: its [README and header](https://gitea.nouspiro.space/nou/libXISF); its use by [Siril](https://gitlab.com/free-astro/siril/-/raw/master/meson.build) and [KStars](https://invent.kde.org/education/kstars/-/raw/master/CMakeLists.txt) is in their build files.
- XisfLib.Core 1.4.13: its [NuGet page](https://www.nuget.org/packages/XisfLib.Core).
- xisf-rs 0.0.4: its [crate page](https://lib.rs/crates/xisf-rs), which lists what it reads and what is left out (tables, signatures, 128-bit floats, sub-blocks).

## What sets this library apart

- No dependency: the codecs, the checksums (SHA-3 included, where the system has none) and the XML signatures are written in C#, on top of .NET.
- The whole of XISF 1.0, section by section ([Standard coverage](standard-coverage.md)), with the optional 128-bit types, tables, references and signatures.
- Large files: pixels read on demand, by channel or by rows, so an image larger than memory or than a .NET array can be read ([Large images](large-images.md)).
- Untrusted input: every size a file announces is checked before anything is allocated, and the reader is fuzzed ([Reliability and limits](reliability.md)).
