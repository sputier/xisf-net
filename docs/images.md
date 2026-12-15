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

## Create an image

```csharp
// Two dimensions, samples in planar order.
var image = XisfImage.Create<float>(pixels, width: 4144, height: 2822, channelCount: 3);
image.ColorSpace = XisfColorSpace.Rgb;

// Any number of dimensions, samples in normal (interleaved) order: the image is stored that way too.
var cube = XisfImage.Create<ushort>(samples, dimensions: [256, 256, 64], channelCount: 1);
var rgb = XisfImage.Create<byte>(interleaved, dimensions: [640, 480], channelCount: 3, samplesLayout: XisfPixelStorage.Normal);

// New samples for an existing image: same geometry, any sample format.
image.SetPixels<double>(newSamples);
```

The samples are copied into the image. An image in memory holds at most 2 GB of samples; larger images are read from files opened with `Open`. Setting `PixelStorage` changes the order in which the image is written; the samples are reordered when the file is saved, also for an image read from a file.

## Attributes

| Member | Attribute | Notes |
| --- | --- | --- |
| `ColorSpace` | `colorSpace` | `Gray` (default), `Rgb`, `CieLab`. RGB and CIE L\*a\*b\* need at least 3 channels; more channels are alpha channels. |
| `Bounds` | `bounds` | The range of the values, `lower:upper`. Required by XISF for floating point images: `Create` sets 0 to 1 for them, and a floating point image without bounds is written with 0 to 1. |
| `ImageType` | `imageType` | `Light`, `MasterDark`, `RejectionMapLow`..., kept as text |
| `Offset` | `offset` | A pedestal, 0 by default |
| `Orientation` | `orientation` | `0`, `flip`, `90`, `90;flip`, `-90`, `-90;flip`, `180`, `180;flip` |
| `Id`, `Uuid` | `id`, `uuid` | Kept as text |
| `DataBlock` | `location`... | How the pixels were stored in the file read: location, byte order, checksum, compression |

Other attributes and child elements (`ColorFilterArray`, `Resolution`, `ICCProfile`, `Thumbnail`, `DisplayFunction`, `RGBWorkingSpace`) are kept and written back as they were; they are interpreted by a later version.

## FITS keywords

`FitsKeywords` holds the `FITSKeyword` elements of the image, in order. The value and the comment are kept as text, exactly as written: a string value keeps its single quotes, a number its digits. `UnquotedValue` gives the text of a string value.

```csharp
foreach (XisfFitsKeyword keyword in image.FitsKeywords)
    Console.WriteLine($"{keyword.Name} = {keyword.Value} / {keyword.Comment}");

image.FitsKeywords.Add(new XisfFitsKeyword("OBSERVER", "'A. Astronomer'", "who took the image"));
string observer = image.FitsKeywords.First(k => k.Name == "OBSERVER").UnquotedValue;   // A. Astronomer
```
