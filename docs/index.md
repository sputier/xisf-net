# Eleris.XisfNet

Eleris.XisfNet is a .NET library to read and write XISF files (Extensible Image Serialization Format), the image format of PixInsight. It is written in C# only: no native code and no dependency.

The goal is to cover the XISF 1.0 specification: monolithic (`.xisf`) and distributed (`.xish`) units, all the standard compression codecs, checksums, properties, FITS keywords and ICC profiles.

The library is at its very beginning: the repository is set up, and the API is not available yet. This page will grow with the library.

## Installation

Eleris.XisfNet targets .NET 10 and has no dependency. Once a version is published, add the [NuGet package](https://www.nuget.org/packages/Eleris.XisfNet):

```shell
dotnet add package Eleris.XisfNet
```

## Next

* [Getting started](getting-started.md)
