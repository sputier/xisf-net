# Images

An [`XisfImage`](#create-an-image) is an `Image` element of a file: a geometry, a sample format, an order of the samples, a color space, and the FITS keywords and properties attached to it.

## Geometry and samples

| Member | Meaning |
| --- | --- |
| `Dimensions` | The size of each dimension: width, height, and any others (an image has at least one) |
| `Width`, `Height` | The first two dimensions (`Height` is 1 for an image of one dimension) |
| `ChannelCount` | The number of channels |
| `PixelCount`, `SampleCount` | The pixels of one channel, and the samples of all channels |
| `SampleFormat` | The type of the samples |
| `PixelStorage` | `Planar` (one plane per channel, the default of XISF) or `Normal` (the channels of each pixel together) |

Each sample format is read as one .NET type:

| Sample format | .NET type |
| --- | --- |
| `UInt8` | `byte` |
| `UInt16` | `ushort` |
| `UInt32` | `uint` |
| `UInt64` | `ulong` |
| `Float32` | `float` |
| `Float64` | `double` |
| `Complex32` | `XisfComplex32` |
| `Complex64` | `System.Numerics.Complex` |

The type parameter of the methods that read pixels must be that type: reading a `Float32` image as `double` throws an `InvalidOperationException`. Conversions between formats are left to the caller.

## Read pixels

The order of the samples you get is the one you ask for, whatever the order in the file. The first dimension varies fastest: the sample of pixel (x, y) of channel c is at `c * PixelCount + y * Width + x` in planar order, and at `(y * Width + x) * ChannelCount + c` in normal order.

```csharp
using var file = XisfFile.Open("m42.xisf");
XisfImage image = file.Images[0];

float[] planar = image.ReadPixels<float>();                         // R plane, then G, then B
float[] interleaved = image.ReadPixels<float>(XisfPixelStorage.Normal);
float[] green = image.ReadChannel<float>(1);                        // one channel

// Into memory you own, without an intermediate array.
var buffer = new float[image.SampleCount];
image.CopyPixels<float>(buffer, XisfPixelStorage.Normal);

// With asynchronous I/O and a cancellation token.
float[] blue = await image.ReadChannelAsync<float>(2, token);
```

For an image of a file opened with `Open`, uncompressed and attached, the pixels are read in chunks of 1 MiB directly into the result, and `ReadChannel` of a planar image reads only the bytes of that channel, unless the block has a checksum to verify (the whole block is then read once to check it). Compressed, inline and embedded blocks are decoded whole, within `MaxBlockSize`.

### Several images, and only one of them

A file can hold several images (`file.Images`; PixInsight writes an integration and its rejection maps in one). With `Open`, reading the pixels of one image reads nothing of the others: each block is read from its own position in the file.

### Rows, for images too large for an array

A .NET array or span holds at most 2 147 483 591 items. An image with more samples than that (a 50 000 x 50 000 mosaic of 8-bit samples has 2.5 billion) cannot be read with `ReadPixels`, nor even with `ReadChannel` when one channel has more: they throw an `InvalidOperationException`. Read it by rows instead. A row is a run of `Width` samples; `RowCount` is `PixelCount / Width` (for more than two dimensions, the rows of every plane follow each other).

```csharp
// The limit of samples is raised on purpose: the default (MaxPixelCount = 2 147 483 591) refuses such an image when the header is read.
using var file = XisfFile.Open("mosaic.xisf", new XisfReadOptions { MaxPixelCount = 1L << 40 });
XisfImage image = file.Images[0];

var band = new byte[64 * image.Width];
for (long row = 0; row < image.RowCount; row += 64)
{
    int rows = (int)Math.Min(64, image.RowCount - row);
    image.CopyRows<byte>(channel: 0, firstRow: row, rowCount: rows, band);   // or ReadRows, CopyRowsAsync, ReadRowsAsync
    Process(band.AsSpan(0, rows * image.Width));
}
```

`CopyRows`, `ReadRows`, `CopyRowsAsync` and `ReadRowsAsync` read the rows of one channel, whatever the order of the samples in the file, with the byte order converted. From a file opened with `Open`, an attached, uncompressed block is read only where the rows are, in chunks of 1 MiB: the image is never in memory. The first read of a block that has a checksum reads the whole block once, in chunks, to verify it (a mismatch throws an `XisfChecksumException`); the reads that follow go straight to the rows. An inline or embedded block is held in memory already. A compressed block is decoded one *unit* at a time, within `MaxBlockSize`: a unit is a sub-block when the block is divided into several (the `subblocks` attribute) and not byte-shuffled, so a read decodes only the sub-blocks that cover the rows; otherwise the unit is the whole block. Byte shuffling (`+sh`) is applied to the whole block before it is divided, so one row needs a byte from every part of it: a shuffled block is always decoded whole. To read an image band by band without decoding the same unit for every band, the file keeps **one** decoded unit, and only once it is asked for twice in a row: a read of a few rows leaves nothing held, a run of bands decodes each unit twice at most (once when the collector has not run in between), whatever the number of bands. The unit kept is at most `MaxBlockSize` bytes, one per file whatever the number of images, and is freed when the file is disposed. When the first read of a block that has a checksum reads its stored bytes through to verify them, a mismatch is found whichever sub-blocks the rows are in. Positions and sizes are computed in 64 bits and checked before the first byte is read.

`Read` loads whole blocks and so cannot load an image of more than 2 GB; use `Open` for it. `Save` copies such an image in chunks.

The asynchronous methods of an image: `ReadPixelsAsync`, `CopyPixelsAsync`, `ReadChannelAsync`, `CopyChannelAsync`, `ReadRowsAsync`, `CopyRowsAsync`. Every one takes a `CancellationToken`, checked between two chunks.

## Create an image

```csharp
// Two dimensions, samples in planar order.
var image = XisfImage.Create<float>(pixels, width: 4144, height: 2822, channelCount: 3);
image.ColorSpace = XisfColorSpace.Rgb;

// Any number of dimensions.
var cube = XisfImage.Create<ushort>(samples, dimensions: [256, 256, 64], channelCount: 1);

// Samples in normal (interleaved) order: the image is stored that way too.
var rgb = XisfImage.Create<byte>(interleaved, dimensions: [640, 480], channelCount: 3, layout: XisfPixelStorage.Normal);

// New samples for an existing image: same geometry, any sample format.
image.SetPixels<double>(newSamples);
```

The samples are copied into the image. An image in memory holds at most 2 GB of samples; larger images are read from files opened with `Open`. Setting `PixelStorage` changes the order in which the image is written; the samples are reordered when the file is saved, also for an image read from a file.

## Attributes

| Member | Attribute | Notes |
| --- | --- | --- |
| `ColorSpace` | `colorSpace` | `Gray` (default), `Rgb`, `CieLab`. RGB and CIE L\*a\*b\* need at least 3 channels; more channels are alpha channels. |
| `Bounds` | `bounds` | The range of the values, `lower:upper`. Required by XISF for `Float32` and `Float64` images: `Create` sets 0 to 1 for them, and such an image without bounds is written with 0 to 1. Complex images have no range: no bounds unless you set them. |
| `ImageType` | `imageType` | Text, one of the values of section 11.5.2: `Bias`, `Dark`, `Flat`, `Light`, `MasterBias`, `MasterDark`, `MasterFlat`, `MasterLight`, `DefectMap`, `RejectionMapHigh`, `RejectionMapLow`, `BinaryRejectionMapHigh`, `BinaryRejectionMapLow`, `SlopeMap`, `WeightMap` |
| `Offset` | `offset` | A pedestal, 0 by default; a finite number of at least 0 |
| `Orientation` | `orientation` | `0`, `flip`, `90`, `90;flip`, `-90`, `-90;flip`, `180`, `180;flip` |
| `Id`, `Uuid` | `id`, `uuid` | Text. An `Id` is `[_a-zA-Z][_a-zA-Z0-9]*` and, to be saved, unique among the images of the file; a `Uuid` is the canonical text of a UUID (`Guid.NewGuid().ToString()`) |
| `DataBlock` | `location`... | How the pixels were stored in the file read: location, byte order, checksum, compression |

Other attributes and child elements that XISF 1.0 does not define are kept and written back as they were (see [Optional elements](#optional-elements)).

Setting a `ColorSpace`, `PixelStorage`, `Orientation`, `Compression`, `Id`, `Uuid`, `ImageType` or `Offset` outside the rules above throws an `ArgumentException` (an `ArgumentOutOfRangeException` for a number or an enumeration value) named `value`: the mistake is reported where it is made. The lists `FitsKeywords` and `UnknownElements`, like `XisfFile.Images`, refuse a null item with an `ArgumentNullException`.

Attributes read from a file are kept as they are, even when they break the rules of the specification. A save writes only what a conforming encoder may write: an `Id`, `Uuid`, `ImageType` or `Offset` read outside the rules above, or two images with one `Id`, make it throw an `InvalidOperationException` that names the attribute and the section. Correct the value, or set it to null, before saving.

## Optional elements

An `Image` can carry six optional child elements. Each is a typed, immutable value on `XisfImage`, null when the image has none; assign a new value to change it, and it is written by the next save.

| Member | Element | Type |
| --- | --- | --- |
| `ColorFilterArray` | `ColorFilterArray` | `XisfColorFilterArray`: `Pattern`, `Width`, `Height`, `Name` |
| `Resolution` | `Resolution` | `XisfResolution`: `Horizontal`, `Vertical` (pixels per unit), `Unit` (`Inch` or `Centimeter`) |
| `DisplayFunction` | `DisplayFunction` | `XisfDisplayFunction`: `Midtones`, `Shadows`, `Highlights`, `LowRange`, `HighRange` (an `XisfChannelValues` each: red, green, blue, luminance), `Name` |
| `RgbWorkingSpace` | `RGBWorkingSpace` | `XisfRgbWorkingSpace`: `X`, `Y` (chromaticity of the primaries, relative to D50), `Luminance`, `Gamma` (`XisfGamma`: a number, or sRGB), `Name`. `FromPrimaries` derives `Luminance`; `Srgb` holds the values of the specification |
| `IccProfile` | `ICCProfile` | `XisfIccProfile`: the bytes of the profile, in `Data` |
| `Thumbnail` | `Thumbnail` | `XisfThumbnail`: a 2-D image of 8 or 16 bits per sample, gray or RGB with at most one alpha channel, `Width`, `Height`, `ChannelCount`, `ColorSpace`, `PixelStorage`, `Bounds` (read only from files that have them), `ReadPixels<T>()` |

```csharp
using var file = XisfFile.Open("raw.xisf");
XisfImage image = file.Images[0];

if (image.ColorFilterArray is { } cfa)
    Console.WriteLine($"{cfa.Pattern} ({cfa.Width} x {cfa.Height}), filter at 1,0: {cfa.FilterAt(1, 0)}");   // RGGB (2 x 2), filter at 1,0: G

if (image.Resolution is { } resolution)
    Console.WriteLine($"{resolution.Horizontal} x {resolution.Vertical} pixels per {resolution.Unit}");

byte[]? icc = image.IccProfile?.ToArray();
byte[]? preview = image.Thumbnail?.ReadPixels<byte>();   // the samples, in the order of Thumbnail.PixelStorage

// Writing.
image.ColorFilterArray = new XisfColorFilterArray("RGGB", width: 2, height: 2, name: "Bayer RGGB");
image.Resolution = new XisfResolution(300, 300, XisfResolutionUnit.Inch);
image.RgbWorkingSpace = XisfRgbWorkingSpace.Srgb;
image.DisplayFunction = XisfDisplayFunction.Identity;
image.IccProfile = new XisfIccProfile(File.ReadAllBytes("profile.icc"));
image.Thumbnail = XisfThumbnail.Create<byte>(rgbPlanes, width: 160, height: 120, channelCount: 3);   // RGB, planar
file.Save("out.xisf");
```

### Values and what is refused

Every value of these elements is validated when it is created and when it is read, so a value you hold is always valid. A file with an invalid one is refused with an `XisfException` whose message names the image, the element and the problem; an invalid value you create throws an `ArgumentException`.

| Element | Valid |
| --- | --- |
| `ColorFilterArray` | `width` and `height` at least 1; a `pattern` of exactly `width` x `height` characters among `R`, `G`, `B`, `W`, `C`, `M`, `Y` and `0`, row by row |
| `Resolution` | `horizontal` and `vertical` finite and greater than 0; `unit` is `inch` (the default) or `cm` |
| `DisplayFunction` | `m`, `s`, `h`, `l` and `r` all present, each four finite numbers separated by colons (red, green, blue, luminance); `m`, `s` and `h` from 0 to 1, and `s` not above `h` |
| `RGBWorkingSpace` | `x`, `y` and `Y` present, each three numbers from 0 to 1; `gamma` is `sRGB` or a finite number greater than 0 |
| `ICCProfile` | a data block of at least one byte, within `MaxBlockSize` (and the budget `MaxTotalDecodedBytes`) |
| `Thumbnail` | `geometry` of the form `width:height:channels` (two dimensions), `sampleFormat` `UInt8` or `UInt16`, a color space that the channels allow, a data block of exactly the size of the geometry; within `MaxPixelCount` and `MaxBlockSize` |

The data of the profile and of the thumbnail is read, with its checksum verified and decompressed, when the header is read, and counts against the limits of `XisfReadOptions`. A thumbnail is written like the pixels: attached, or embedded when small (never inline, as an image), with the checksum and the compression of the save options.

What a save writes follows the specification:

- `RGBWorkingSpace`: the luminance coefficients `Y` are not free parameters (section 8.5.4.1): they are derived from `x`, `y` and the D50 reference white, and written with six decimals. A space read with other coefficients is written with the derived ones; primaries that define no working space make the save throw an `InvalidOperationException`.
- `ICCProfile`: the embedded profile flag (bit 0 of the flags of the profile header) is set, as section 11.7 requires; nothing else of the profile changes, and the `XisfIccProfile` you hold is not changed.
- `Thumbnail`: no `bounds` attribute (section 11.12); the bounds of a thumbnail read from a file are not written back.

An optional element that this version cannot interpret is not interpreted: it stays in `UnknownElements`, the matching property is null, and the element is written back exactly as it was. That is the case of an element that has an attribute or a child element the specification does not give it, or whose data is in another file (`location="path(...)"` or `url(...)`, which is not read with the header), or compressed with a codec this version cannot decode. A second element of the same kind is kept the same way: only the first is interpreted, and when the first cannot be, the ones that follow are not either (a save writes the typed element first: a file must read back with the same element typed). The profile is written uncompressed; a thumbnail follows the compression of the save options. The bounds of a thumbnail must have the lower below the upper.

## FITS keywords

`FitsKeywords` holds the `FITSKeyword` elements of the image, in order. The value and the comment are kept as text, exactly as written: a string value keeps its single quotes, a number its digits. `UnquotedValue` gives the text of a string value. A save writes the names as section 11.6 wants them, without padding and in upper case, and the value of a `COMMENT` or `HISTORY` keyword empty: its text goes to the comment.

```csharp
foreach (XisfFitsKeyword keyword in image.FitsKeywords)
    Console.WriteLine($"{keyword.Name} = {keyword.Value} / {keyword.Comment}");

image.FitsKeywords.Add(new XisfFitsKeyword("OBSERVER", "'A. Astronomer'", "who took the image"));
string observer = image.FitsKeywords.First(k => k.Name == "OBSERVER").UnquotedValue;   // A. Astronomer
```
