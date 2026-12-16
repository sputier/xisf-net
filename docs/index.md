# Eleris.XisfNet

Eleris.XisfNet is a .NET library to read and write XISF files (Extensible Image Serialization Format), the image format of PixInsight. It is written in C# only: no native code and no dependency.

The goal is to cover the XISF 1.0 specification: monolithic (`.xisf`) and distributed (`.xish`) units, all the standard compression codecs, checksums, properties, FITS keywords and ICC profiles.

Monolithic files and distributed units (a header file and its data blocks files) are read and written: images of any geometry and sample format, properties of every type, FITS keywords, metadata, checksums and compression (zlib, LZ4, LZ4HC and Zstandard, with byte shuffling), with the pixels read on demand from large files.

## Installation

Eleris.XisfNet targets .NET 10 and has no dependency. Once a version is published, add the [NuGet package](https://www.nuget.org/packages/Eleris.XisfNet):

```shell
dotnet add package Eleris.XisfNet
```

## Next

* [Getting started](getting-started.md)
* [Files](files.md): open, read and save files, data blocks, limits and errors
* [Images](images.md): geometry, sample formats, pixel access, FITS keywords
* [Properties](properties.md): every property type, and the metadata
* [Tables](tables.md): table properties and their structures
* [Compression](compression.md)
* [Distributed units](distributed.md): header files (`.xish`), data blocks files (`.xisb`), safe paths and URLs
* [Signatures](signatures.md): detect, verify and write XML signatures of the header
* [Reliability and limits](reliability.md): what a damaged or hostile file can do, the limits, and the fuzzing of the reader
* [Compatibility](compatibility.md): what is checked against other implementations
* [Standard coverage](standard-coverage.md): each section of the XISF 1.0 specification, and how the library follows it
* [Performance](performance.md): what reading and writing cost, measured, and how to keep it low
