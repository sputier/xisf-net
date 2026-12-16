# Eleris.XisfNet

A pure managed .NET library (net10.0, no dependency) to read and write **XISF** (Extensible Image Serialization Format) files, the image
format of PixInsight, monolithic and distributed, with all standard codecs.

Monolithic files and distributed units (`.xish` header files with their `.xisb` data blocks files) are read and written: images of
any geometry and sample format (planar or normal), properties of every type, FITS keywords, metadata, checksums and compression
(zlib, LZ4, LZ4HC and Zstandard, with byte shuffling), with the pixels of large files read on demand. Block paths of a distributed
unit cannot leave the directory of its header, and URLs are fetched only through a resolver you supply. Nothing is published on NuGet yet.

```shell
dotnet add package Eleris.XisfNet   # once a version is published
```

```csharp
using Eleris.XisfNet;

// Read: the header now, the pixels when asked.
using (var file = XisfFile.Open("masterLight.xisf"))
{
    XisfImage image = file.Images[0];
    Console.WriteLine($"{image.Width} x {image.Height} x {image.ChannelCount}, {image.SampleFormat}");
    Console.WriteLine(image.Properties.GetValue<string>("Observation:Object:Name"));
    float[] red = image.ReadChannel<float>(0);
}

// Write
var rgb = XisfImage.Create<ushort>(pixels, width: 640, height: 480, channelCount: 3);
rgb.ColorSpace = XisfColorSpace.Rgb;
rgb.FitsKeywords.Add(new XisfFitsKeyword("OBJECT", "'M42'"));
var output = new XisfFile();
output.Images.Add(rgb);
output.Save("m42.xisf", new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
```

## Documentation

The documentation is in [`docs/`](docs/index.md). It is plain Markdown, so it reads as is on GitHub and builds into a site with
[MkDocs](https://www.mkdocs.org/).

```shell
dotnet run -c Release --project tools/DocGen   # the API reference, docs/api, from the XML documentation
pip install -r docs/requirements.txt
python tools/check_docs.py      # format, links and anchors of the Markdown
mkdocs build --strict           # the site, in site/
```

## Repository layout

| Path | Content |
|---|---|
| `src/Eleris.XisfNet` | the library |
| `tests/Eleris.XisfNet.Tests` | xUnit tests |
| `tests/Eleris.XisfNet.Fuzzing` | the fuzzer of the reader, its seeds and the minimised inputs of past findings (see [Reliability](docs/reliability.md#fuzzing)) |
| `docs/` | the documentation |
| `tools/` | `DocGen` (the API reference of `docs/api`, generated from the XML documentation) and Python scripts: `check_docs.py` (Markdown checks), `changelog_notes.py` and `verify_package.py` (release) |

```shell
dotnet build -c Release
dotnet test -c Release
```

## Safe by default

The default limits read the largest masters of PixInsight (blocks of more than a gigabyte) and still cap what a few bytes can make a read
allocate: the compressed blocks of a file may not decompress to more than 1000 times their size, each and all together, above 16 MiB, and the header is bounded (4 MiB, 32 levels,
4 Mi characters added by references). A limit exceeded throws an `XisfLimitExceededException` that names it and says how to raise it. For
an upload or a download, the ready-made `Untrusted` set also bounds the sizes of blocks and images:

```csharp
using var file = XisfFile.Open(path, XisfReadOptions.Untrusted);
```

See [Reading options](docs/files.md#files-you-do-not-control) for the values and [Reliability and limits](docs/reliability.md#limits-for-untrusted-files) for what a hostile file can still do.

## Contributing and security

Issues and pull requests are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md) and the [code of conduct](CODE_OF_CONDUCT.md). A security problem is
reported privately, as [SECURITY.md](SECURITY.md) explains.

## License

Eleris.XisfNet is released under the [MIT license](LICENSE). The NuGet package is `Eleris.XisfNet`; [RELEASING.md](RELEASING.md) describes how a version is published.
