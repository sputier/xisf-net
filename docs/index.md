# Eleris.XisfNet

Eleris.XisfNet is a .NET library to read and write XISF files (Extensible Image Serialization Format), the image format of PixInsight. It is written in C# only: no native code and no dependency.

The goal is to cover the XISF 1.0 specification: monolithic (`.xisf`) and distributed (`.xish`) units, all the standard compression codecs, checksums, properties, FITS keywords and ICC profiles.

Monolithic files and distributed units (a header file and its data blocks files) are read and written: images of any geometry and sample format, properties of every type, FITS keywords, metadata, checksums and compression (zlib, LZ4, LZ4HC and Zstandard, with byte shuffling), with the pixels read on demand from large files.

## Installation

Eleris.XisfNet targets .NET 10 and has no dependency. Once a version is published, add the [NuGet package](https://www.nuget.org/packages/Eleris.XisfNet):

```shell
dotnet add package Eleris.XisfNet
```

## Find what you need

| To | Read |
| --- | --- |
| Read an image and its pixels | [Getting started](getting-started.md), then [Images](images.md#read-pixels) |
| Write a file | [Getting started](getting-started.md#write-an-image), then [Files](files.md#saving) |
| Choose a compression | [Compression](compression.md#choosing-a-codec) |
| Read an image of several gigabytes, or by rows | [Large images](large-images.md) |
| Read or set properties, FITS keywords, metadata | [Properties](properties.md), [Images](images.md#fits-keywords) |
| Store a table | [Tables](tables.md) |
| Read or write a header and its data blocks files | [Distributed units](distributed.md) |
| Sign a file, or check who signed it | [Signatures](signatures.md) |
| Read uploads and downloads safely | [Files you do not control](untrusted-files.md) |
| Write files for PixInsight, Siril or Python | [Compatibility](compatibility.md#writing-files-for-other-programs) |

## Reference

* [Reliability and limits](reliability.md): what a damaged or hostile file can do, the limits, and the fuzzing of the reader
* [Performance](performance.md): what reading and writing cost, measured, and how to keep it low
* [Standard coverage](standard-coverage.md): each section of the XISF 1.0 specification, and how the library follows it
* [Comparison](comparison.md): the other XISF libraries, and what each supports
* [API reference](api/index.md): every public type and member
