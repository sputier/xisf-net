# XisfImage Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfImage`

An image of an XISF file: its geometry (any number of dimensions, and channels), the format and order of its samples, its color space, and the FITS keywords and properties attached to it. The pixels of an image read with [`XisfFile.Open`](Eleris.XisfNet.XisfFile.md#eleris-xisfnet-xisffile-open-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) stay in the file until they are asked for; those of an image read with `Read` or created with `Create` are in memory.

```csharp
public sealed class XisfImage
```

## Properties

| Member | Description |
| --- | --- |
| [`Bounds`](#eleris-xisfnet-xisfimage-bounds) | The range of the sample values. |
| [`ChannelCount`](#eleris-xisfnet-xisfimage-channelcount) | The number of channels. |
| [`ColorFilterArray`](#eleris-xisfnet-xisfimage-colorfilterarray) | The color filter array of a raw image (a `ColorFilterArray` element), or null. |
| [`ColorSpace`](#eleris-xisfnet-xisfimage-colorspace) | The color space. |
| [`Compression`](#eleris-xisfnet-xisfimage-compression) | How the pixels of this image are compressed when it is written, instead of [`XisfWriteOptions.Compression`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-compression); null (the default) to follow the options of the file, [`XisfCompression.None`](Eleris.XisfNet.XisfCompression.md#eleris-xisfnet-xisfcompression-none) to store this image uncompressed. |
| [`DataBlock`](#eleris-xisfnet-xisfimage-datablock) | How the pixels were stored in the file the image was read from; null for an image created in memory. |
| [`Dimensions`](#eleris-xisfnet-xisfimage-dimensions) | The size of each dimension: width, height, then the others. |
| [`DisplayFunction`](#eleris-xisfnet-xisfimage-displayfunction) | How the image is meant to be displayed (a `DisplayFunction` element), or null. |
| [`FitsKeywords`](#eleris-xisfnet-xisfimage-fitskeywords) | The FITS keywords of the image, in order. |
| [`Height`](#eleris-xisfnet-xisfimage-height) | The second dimension, the number of rows; 1 for an image of one dimension. |
| [`IccProfile`](#eleris-xisfnet-xisfimage-iccprofile) | The ICC color profile of the image (an `ICCProfile` element), or null. |
| [`Id`](#eleris-xisfnet-xisfimage-id) | The identifier of the image in the file (the `id` attribute), or null. |
| [`ImageType`](#eleris-xisfnet-xisfimage-imagetype) | The type of the image, such as `Light`, `MasterDark` or `RejectionMapLow`, or null. |
| [`Offset`](#eleris-xisfnet-xisfimage-offset) | An offset (pedestal) added to the sample values, 0 by default: a finite number of at least 0 (section 11.5.2). |
| [`Orientation`](#eleris-xisfnet-xisfimage-orientation) | The orientation in which the image is meant to be shown. |
| [`PixelCount`](#eleris-xisfnet-xisfimage-pixelcount) | The number of pixels of one channel: the product of the dimensions. |
| [`PixelStorage`](#eleris-xisfnet-xisfimage-pixelstorage) | The order of the samples in the file: [`XisfPixelStorage.Planar`](Eleris.XisfNet.XisfPixelStorage.md#eleris-xisfnet-xisfpixelstorage-planar) (the default of XISF) or [`XisfPixelStorage.Normal`](Eleris.XisfNet.XisfPixelStorage.md#eleris-xisfnet-xisfpixelstorage-normal). |
| [`Properties`](#eleris-xisfnet-xisfimage-properties) | The properties of the image. |
| [`Resolution`](#eleris-xisfnet-xisfimage-resolution) | The spatial resolution of the image (a `Resolution` element), or null. |
| [`RgbWorkingSpace`](#eleris-xisfnet-xisfimage-rgbworkingspace) | The RGB working space of the image (an `RGBWorkingSpace` element), or null. |
| [`RowCount`](#eleris-xisfnet-xisfimage-rowcount) | The number of rows of a channel: [`XisfImage.PixelCount`](#eleris-xisfnet-xisfimage-pixelcount) divided by [`XisfImage.Width`](#eleris-xisfnet-xisfimage-width). |
| [`SampleCount`](#eleris-xisfnet-xisfimage-samplecount) | The number of samples: [`XisfImage.PixelCount`](#eleris-xisfnet-xisfimage-pixelcount) times [`XisfImage.ChannelCount`](#eleris-xisfnet-xisfimage-channelcount). |
| [`SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat) | The type of the samples. |
| [`Thumbnail`](#eleris-xisfnet-xisfimage-thumbnail) | A small version of the image (a `Thumbnail` element), or null. |
| [`UnknownElements`](#eleris-xisfnet-xisfimage-unknownelements) | The child elements of the image that this version of the library does not interpret. |
| [`Uuid`](#eleris-xisfnet-xisfimage-uuid) | The UUID of the image (the `uuid` attribute), or null: a version 4 UUID (random, RFC 9562) in its canonical text form, such as `Guid.NewGuid().ToString()` gives (section 11.5.2: "Version 4 UUIDs must be used"). |
| [`Width`](#eleris-xisfnet-xisfimage-width) | The first dimension: the number of columns. |

## Methods

| Member | Description |
| --- | --- |
| [`CopyChannel<T>(int, Span<T>, CancellationToken)`](#eleris-xisfnet-xisfimage-copychannel-1-system-int32-system-span-0-system-threading-cancellationtoken) | Reads the samples of one channel into a span of at least [`XisfImage.PixelCount`](#eleris-xisfnet-xisfimage-pixelcount) items (see [`XisfImage.ReadChannel`](#eleris-xisfnet-xisfimage-readchannel-1-system-int32-system-threading-cancellationtoken)). |
| [`CopyChannelAsync<T>(int, Memory<T>, CancellationToken)`](#eleris-xisfnet-xisfimage-copychannelasync-1-system-int32-system-memory-0-system-threading-cancellationtoken) | The asynchronous version of [`XisfImage.CopyChannel`](#eleris-xisfnet-xisfimage-copychannel-1-system-int32-system-span-0-system-threading-cancellationtoken). |
| [`CopyPixels<T>(Span<T>, XisfPixelStorage, CancellationToken)`](#eleris-xisfnet-xisfimage-copypixels-1-system-span-0-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken) | Reads all the samples into a span of at least [`XisfImage.SampleCount`](#eleris-xisfnet-xisfimage-samplecount) items (see [`XisfImage.ReadPixels`](#eleris-xisfnet-xisfimage-readpixels-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken)). |
| [`CopyPixelsAsync<T>(Memory<T>, XisfPixelStorage, CancellationToken)`](#eleris-xisfnet-xisfimage-copypixelsasync-1-system-memory-0-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken) | The asynchronous version of [`XisfImage.CopyPixels`](#eleris-xisfnet-xisfimage-copypixels-1-system-span-0-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken). |
| [`CopyRows<T>(int, long, int, Span<T>, CancellationToken)`](#eleris-xisfnet-xisfimage-copyrows-1-system-int32-system-int64-system-int32-system-span-0-system-threading-cancellationtoken) | Reads rows of one channel: the way to read an image whose channel is too large for an array (more than 2 147 483 591 samples), or to read a large image band by band. |
| [`CopyRowsAsync<T>(int, long, int, Memory<T>, CancellationToken)`](#eleris-xisfnet-xisfimage-copyrowsasync-1-system-int32-system-int64-system-int32-system-memory-0-system-threading-cancellationtoken) | The asynchronous version of [`XisfImage.CopyRows`](#eleris-xisfnet-xisfimage-copyrows-1-system-int32-system-int64-system-int32-system-span-0-system-threading-cancellationtoken). |
| [`Create<T>(ReadOnlySpan<T>, IReadOnlyList<int>, int, XisfPixelStorage)`](#eleris-xisfnet-xisfimage-create-1-system-readonlyspan-0-system-collections-generic-ireadonlylist-system-int32-system-int32-eleris-xisfnet-xisfpixelstorage) | Creates an image of any number of dimensions from samples in a given order. |
| [`Create<T>(ReadOnlySpan<T>, int, int, int)`](#eleris-xisfnet-xisfimage-create-1-system-readonlyspan-0-system-int32-system-int32-system-int32) | Creates a two-dimensional image from samples in planar order (all the samples of channel 0, then of channel 1...). |
| [`ReadChannel<T>(int, CancellationToken)`](#eleris-xisfnet-xisfimage-readchannel-1-system-int32-system-threading-cancellationtoken) | Reads the samples of one channel. |
| [`ReadChannelAsync<T>(int, CancellationToken)`](#eleris-xisfnet-xisfimage-readchannelasync-1-system-int32-system-threading-cancellationtoken) | Reads the samples of one channel, with asynchronous I/O (see [`XisfImage.ReadChannel`](#eleris-xisfnet-xisfimage-readchannel-1-system-int32-system-threading-cancellationtoken)). |
| [`ReadPixels<T>(XisfPixelStorage, CancellationToken)`](#eleris-xisfnet-xisfimage-readpixels-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken) | Reads all the samples. |
| [`ReadPixelsAsync<T>(XisfPixelStorage, CancellationToken)`](#eleris-xisfnet-xisfimage-readpixelsasync-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken) | Reads all the samples, with asynchronous I/O (see [`XisfImage.ReadPixels`](#eleris-xisfnet-xisfimage-readpixels-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken)). |
| [`ReadRows<T>(int, long, int, CancellationToken)`](#eleris-xisfnet-xisfimage-readrows-1-system-int32-system-int64-system-int32-system-threading-cancellationtoken) | Reads rows of one channel into a new array (see [`XisfImage.CopyRows`](#eleris-xisfnet-xisfimage-copyrows-1-system-int32-system-int64-system-int32-system-span-0-system-threading-cancellationtoken)). |
| [`ReadRowsAsync<T>(int, long, int, CancellationToken)`](#eleris-xisfnet-xisfimage-readrowsasync-1-system-int32-system-int64-system-int32-system-threading-cancellationtoken) | Reads rows of one channel into a new array, with asynchronous I/O (see [`XisfImage.CopyRows`](#eleris-xisfnet-xisfimage-copyrows-1-system-int32-system-int64-system-int32-system-span-0-system-threading-cancellationtoken)). |
| [`SetPixels<T>(ReadOnlySpan<T>, XisfPixelStorage)`](#eleris-xisfnet-xisfimage-setpixels-1-system-readonlyspan-0-eleris-xisfnet-xisfpixelstorage) | Replaces the samples, keeping the geometry. |
| [`ToString()`](#eleris-xisfnet-xisfimage-tostring) | A text for display: the geometry, the sample format, the color space and the identifier. |

## Property details

<a id="eleris-xisfnet-xisfimage-bounds"></a>
### `Bounds`

The range of the sample values. XISF requires it for floating point images; `Create` sets 0 to 1 for them.

```csharp
public XisfBounds? Bounds { get; set; }
```

<a id="eleris-xisfnet-xisfimage-channelcount"></a>
### `ChannelCount`

The number of channels.

```csharp
public int ChannelCount { get; }
```

<a id="eleris-xisfnet-xisfimage-colorfilterarray"></a>
### `ColorFilterArray`

The color filter array of a raw image (a `ColorFilterArray` element), or null.

```csharp
public XisfColorFilterArray? ColorFilterArray { get; set; }
```

<a id="eleris-xisfnet-xisfimage-colorspace"></a>
### `ColorSpace`

The color space. RGB and CIE L\*a\*b\* need at least 3 channels; channels beyond the nominal ones are alpha channels.

```csharp
public XisfColorSpace ColorSpace { get; set; }
```

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The image has fewer channels than the color space needs.

<a id="eleris-xisfnet-xisfimage-compression"></a>
### `Compression`

How the pixels of this image are compressed when it is written, instead of [`XisfWriteOptions.Compression`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-compression); null (the default) to follow the options of the file, [`XisfCompression.None`](Eleris.XisfNet.XisfCompression.md#eleris-xisfnet-xisfcompression-none) to store this image uncompressed. This is a choice for writing: it is not read from a file. [`XisfDataBlock.Compression`](Eleris.XisfNet.XisfDataBlock.md#eleris-xisfnet-xisfdatablock-compression) of [`XisfImage.DataBlock`](#eleris-xisfnet-xisfimage-datablock) says how the pixels were stored, with this type: `image.Compression = image.DataBlock?.Compression` writes them the same way. For a codec that XISF 1.0 does not define, that is null: leave this property null to copy such a block as it was stored.

```csharp
public XisfCompression? Compression { get; set; }
```

<a id="eleris-xisfnet-xisfimage-datablock"></a>
### `DataBlock`

How the pixels were stored in the file the image was read from; null for an image created in memory.

```csharp
public XisfDataBlock? DataBlock { get; }
```

<a id="eleris-xisfnet-xisfimage-dimensions"></a>
### `Dimensions`

The size of each dimension: width, height, then the others. An image has at least one.

```csharp
public IReadOnlyList<int> Dimensions { get; }
```

<a id="eleris-xisfnet-xisfimage-displayfunction"></a>
### `DisplayFunction`

How the image is meant to be displayed (a `DisplayFunction` element), or null.

```csharp
public XisfDisplayFunction? DisplayFunction { get; set; }
```

<a id="eleris-xisfnet-xisfimage-fitskeywords"></a>
### `FitsKeywords`

The FITS keywords of the image, in order. Adding or setting a null keyword throws an [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception).

```csharp
public IList<XisfFitsKeyword> FitsKeywords { get; }
```

<a id="eleris-xisfnet-xisfimage-height"></a>
### `Height`

The second dimension, the number of rows; 1 for an image of one dimension.

```csharp
public int Height { get; }
```

<a id="eleris-xisfnet-xisfimage-iccprofile"></a>
### `IccProfile`

The ICC color profile of the image (an `ICCProfile` element), or null. It is read into memory with the header.

```csharp
public XisfIccProfile? IccProfile { get; set; }
```

<a id="eleris-xisfnet-xisfimage-id"></a>
### `Id`

The identifier of the image in the file (the `id` attribute), or null. XISF requires `[_a-zA-Z][_a-zA-Z0-9]*` (section 11.5.2), unique among the images of the unit (a save checks it). An image read with another id keeps it, but cannot be saved before it is corrected.

```csharp
public string? Id { get; set; }
```

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The value set does not follow the rule of XISF.

<a id="eleris-xisfnet-xisfimage-imagetype"></a>
### `ImageType`

The type of the image, such as `Light`, `MasterDark` or `RejectionMapLow`, or null. It must be one of the values of XISF 1.0 (section 11.5.2): Bias, Dark, Flat, Light, MasterBias, MasterDark, MasterFlat, MasterLight, DefectMap, RejectionMapHigh, RejectionMapLow, BinaryRejectionMapHigh, BinaryRejectionMapLow, SlopeMap, WeightMap. An image read from a file keeps the value it was written with, even another one; a save refuses that value until it is corrected.

```csharp
public string? ImageType { get; set; }
```

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The value set is not one of XISF 1.0.

<a id="eleris-xisfnet-xisfimage-offset"></a>
### `Offset`

An offset (pedestal) added to the sample values, 0 by default: a finite number of at least 0 (section 11.5.2). An image read from a file keeps the value it was written with, even another one; a save refuses that value until it is corrected.

```csharp
public double Offset { get; set; }
```

**Exceptions**

- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — The value set is negative, infinite or NaN.

<a id="eleris-xisfnet-xisfimage-orientation"></a>
### `Orientation`

The orientation in which the image is meant to be shown.

```csharp
public XisfImageOrientation Orientation { get; set; }
```

<a id="eleris-xisfnet-xisfimage-pixelcount"></a>
### `PixelCount`

The number of pixels of one channel: the product of the dimensions.

```csharp
public long PixelCount { get; }
```

<a id="eleris-xisfnet-xisfimage-pixelstorage"></a>
### `PixelStorage`

The order of the samples in the file: [`XisfPixelStorage.Planar`](Eleris.XisfNet.XisfPixelStorage.md#eleris-xisfnet-xisfpixelstorage-planar) (the default of XISF) or [`XisfPixelStorage.Normal`](Eleris.XisfNet.XisfPixelStorage.md#eleris-xisfnet-xisfpixelstorage-normal). Changing it changes how the image is written; the samples are reordered when it is saved. Reading pixels gives the order you ask for, whatever this is.

```csharp
public XisfPixelStorage PixelStorage { get; set; }
```

<a id="eleris-xisfnet-xisfimage-properties"></a>
### `Properties`

The properties of the image.

```csharp
public XisfPropertyCollection Properties { get; }
```

<a id="eleris-xisfnet-xisfimage-resolution"></a>
### `Resolution`

The spatial resolution of the image (a `Resolution` element), or null.

```csharp
public XisfResolution? Resolution { get; set; }
```

<a id="eleris-xisfnet-xisfimage-rgbworkingspace"></a>
### `RgbWorkingSpace`

The RGB working space of the image (an `RGBWorkingSpace` element), or null.

```csharp
public XisfRgbWorkingSpace? RgbWorkingSpace { get; set; }
```

<a id="eleris-xisfnet-xisfimage-rowcount"></a>
### `RowCount`

The number of rows of a channel: [`XisfImage.PixelCount`](#eleris-xisfnet-xisfimage-pixelcount) divided by [`XisfImage.Width`](#eleris-xisfnet-xisfimage-width). A row is a run of [`XisfImage.Width`](#eleris-xisfnet-xisfimage-width) samples; for an image of more than two dimensions, the rows of every plane follow each other.

```csharp
public long RowCount { get; }
```

<a id="eleris-xisfnet-xisfimage-samplecount"></a>
### `SampleCount`

The number of samples: [`XisfImage.PixelCount`](#eleris-xisfnet-xisfimage-pixelcount) times [`XisfImage.ChannelCount`](#eleris-xisfnet-xisfimage-channelcount).

```csharp
public long SampleCount { get; }
```

<a id="eleris-xisfnet-xisfimage-sampleformat"></a>
### `SampleFormat`

The type of the samples. It changes only with [`XisfImage.SetPixels`](#eleris-xisfnet-xisfimage-setpixels-1-system-readonlyspan-0-eleris-xisfnet-xisfpixelstorage).

```csharp
public XisfSampleFormat SampleFormat { get; }
```

<a id="eleris-xisfnet-xisfimage-thumbnail"></a>
### `Thumbnail`

A small version of the image (a `Thumbnail` element), or null. It is read into memory with the header.

```csharp
public XisfThumbnail? Thumbnail { get; set; }
```

<a id="eleris-xisfnet-xisfimage-unknownelements"></a>
### `UnknownElements`

The child elements of the image that this version of the library does not interpret. They are written back as they were, with their data blocks. This includes an optional element (`ColorFilterArray`, `Resolution`, `ICCProfile`, `Thumbnail`, `DisplayFunction`, `RGBWorkingSpace`) that has an attribute or a child element that XISF 1.0 does not define, or whose data is in another file; the matching property is then null. Adding or setting a null element throws an [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception).

```csharp
public IList<XElement> UnknownElements { get; }
```

<a id="eleris-xisfnet-xisfimage-uuid"></a>
### `Uuid`

The UUID of the image (the `uuid` attribute), or null: a version 4 UUID (random, RFC 9562) in its canonical text form, such as `Guid.NewGuid().ToString()` gives (section 11.5.2: "Version 4 UUIDs must be used"). It is written in lowercase. An image read from a file keeps the text it was written with, even of another form or version; a save refuses that text until it is corrected.

```csharp
public string? Uuid { get; set; }
```

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The value set is not a version 4 UUID in its canonical text form.

<a id="eleris-xisfnet-xisfimage-width"></a>
### `Width`

The first dimension: the number of columns.

```csharp
public int Width { get; }
```

## Method details

<a id="eleris-xisfnet-xisfimage-copychannel-1-system-int32-system-span-0-system-threading-cancellationtoken"></a>
### `CopyChannel<T>(int, Span<T>, CancellationToken)`

Reads the samples of one channel into a span of at least [`XisfImage.PixelCount`](#eleris-xisfnet-xisfimage-pixelcount) items (see [`XisfImage.ReadChannel`](#eleris-xisfnet-xisfimage-readchannel-1-system-int32-system-threading-cancellationtoken)).

```csharp
public void CopyChannel<T>(int channel, Span<T> destination, CancellationToken cancellationToken = default) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of the [`XisfImage.SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat).

**Parameters**

- `channel` — The zero-based index of the channel.
- `destination` — Receives the samples in its first [`XisfImage.PixelCount`](#eleris-xisfnet-xisfimage-pixelcount) items.
- `cancellationToken` — Stops the read between two chunks of data.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `channel` is not a channel of the image.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `destination` holds fewer than [`XisfImage.PixelCount`](#eleris-xisfnet-xisfimage-pixelcount) items.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The stored data cannot be read: it is damaged ([`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md), [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md), which also reports a codec that this version does not implement), exceeds a limit of the reading options ([`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md)), or is in a resource of a distributed unit that cannot be reached ([`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md)).
- [`ObjectDisposedException`](https://learn.microsoft.com/dotnet/api/system.objectdisposedexception) — The file the image was opened from is disposed.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file the image was opened from cannot be read.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisfimage-copychannelasync-1-system-int32-system-memory-0-system-threading-cancellationtoken"></a>
### `CopyChannelAsync<T>(int, Memory<T>, CancellationToken)`

The asynchronous version of [`XisfImage.CopyChannel`](#eleris-xisfnet-xisfimage-copychannel-1-system-int32-system-span-0-system-threading-cancellationtoken).

```csharp
public Task CopyChannelAsync<T>(int channel, Memory<T> destination, CancellationToken cancellationToken = default) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of the [`XisfImage.SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat).

**Parameters**

- `channel` — The zero-based index of the channel.
- `destination` — Receives the samples in its first [`XisfImage.PixelCount`](#eleris-xisfnet-xisfimage-pixelcount) items.
- `cancellationToken` — Stops the read between two chunks of data.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `channel` is not a channel of the image.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `destination` holds fewer than [`XisfImage.PixelCount`](#eleris-xisfnet-xisfimage-pixelcount) items.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The stored data cannot be read: it is damaged ([`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md), [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md), which also reports a codec that this version does not implement), exceeds a limit of the reading options ([`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md)), or is in a resource of a distributed unit that cannot be reached ([`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md)).
- [`ObjectDisposedException`](https://learn.microsoft.com/dotnet/api/system.objectdisposedexception) — The file the image was opened from is disposed.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file the image was opened from cannot be read.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisfimage-copypixels-1-system-span-0-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken"></a>
### `CopyPixels<T>(Span<T>, XisfPixelStorage, CancellationToken)`

Reads all the samples into a span of at least [`XisfImage.SampleCount`](#eleris-xisfnet-xisfimage-samplecount) items (see [`XisfImage.ReadPixels`](#eleris-xisfnet-xisfimage-readpixels-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken)).

```csharp
public void CopyPixels<T>(Span<T> destination, XisfPixelStorage layout = XisfPixelStorage.Planar, CancellationToken cancellationToken = default) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of the [`XisfImage.SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat).

**Parameters**

- `destination` — Receives the samples in its first [`XisfImage.SampleCount`](#eleris-xisfnet-xisfimage-samplecount) items.
- `layout` — The order of the samples.
- `cancellationToken` — Stops the read between two chunks of data.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `layout` is not a defined value.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `destination` holds fewer than [`XisfImage.SampleCount`](#eleris-xisfnet-xisfimage-samplecount) items.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The stored data cannot be read: it is damaged ([`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md), [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md), which also reports a codec that this version does not implement), exceeds a limit of the reading options ([`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md)), or is in a resource of a distributed unit that cannot be reached ([`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md)).
- [`ObjectDisposedException`](https://learn.microsoft.com/dotnet/api/system.objectdisposedexception) — The file the image was opened from is disposed.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file the image was opened from cannot be read.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisfimage-copypixelsasync-1-system-memory-0-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken"></a>
### `CopyPixelsAsync<T>(Memory<T>, XisfPixelStorage, CancellationToken)`

The asynchronous version of [`XisfImage.CopyPixels`](#eleris-xisfnet-xisfimage-copypixels-1-system-span-0-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken).

```csharp
public Task CopyPixelsAsync<T>(Memory<T> destination, XisfPixelStorage layout = XisfPixelStorage.Planar, CancellationToken cancellationToken = default) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of the [`XisfImage.SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat).

**Parameters**

- `destination` — Receives the samples in its first [`XisfImage.SampleCount`](#eleris-xisfnet-xisfimage-samplecount) items.
- `layout` — The order of the samples.
- `cancellationToken` — Stops the read between two chunks of data.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `layout` is not a defined value.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `destination` holds fewer than [`XisfImage.SampleCount`](#eleris-xisfnet-xisfimage-samplecount) items.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The stored data cannot be read: it is damaged ([`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md), [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md), which also reports a codec that this version does not implement), exceeds a limit of the reading options ([`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md)), or is in a resource of a distributed unit that cannot be reached ([`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md)).
- [`ObjectDisposedException`](https://learn.microsoft.com/dotnet/api/system.objectdisposedexception) — The file the image was opened from is disposed.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file the image was opened from cannot be read.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisfimage-copyrows-1-system-int32-system-int64-system-int32-system-span-0-system-threading-cancellationtoken"></a>
### `CopyRows<T>(int, long, int, Span<T>, CancellationToken)`

Reads rows of one channel: the way to read an image whose channel is too large for an array (more than 2 147 483 591 samples), or to read a large image band by band. From a file opened with [`XisfFile.Open`](Eleris.XisfNet.XisfFile.md#eleris-xisfnet-xisffile-open-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken), only the bytes of the rows are read when the block is attached and not compressed; a compressed block is decoded one unit at a time, within [`XisfReadOptions.MaxBlockSize`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-maxblocksize): a sub-block when it has several and is not byte-shuffled, else the whole block. The file keeps the last decoded unit once it is asked for twice in a row, so that reading band by band decodes each unit a bounded number of times. A block that has a checksum is read through once, in chunks, the first time, so that the checksum is verified; the rows that follow are read directly.

```csharp
public void CopyRows<T>(int channel, long firstRow, int rowCount, Span<T> destination, CancellationToken cancellationToken = default) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of the [`XisfImage.SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat).

**Parameters**

- `channel` — The zero-based index of the channel.
- `firstRow` — The zero-based index of the first row, from 0 to [`XisfImage.RowCount`](#eleris-xisfnet-xisfimage-rowcount).
- `rowCount` — The number of rows.
- `destination` — Receives the samples, `rowCount` times [`XisfImage.Width`](#eleris-xisfnet-xisfimage-width) of them, in its first items.
- `cancellationToken` — Stops the read between two chunks of data.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `channel` is not a channel of the image, the rows are not in the image, or they hold more samples than an array.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `destination` holds fewer than `rowCount` times [`XisfImage.Width`](#eleris-xisfnet-xisfimage-width) items.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The stored data cannot be read: it is damaged ([`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md), [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md), which also reports a codec that this version does not implement), exceeds a limit of the reading options ([`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md)), or is in a resource of a distributed unit that cannot be reached ([`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md)).
- [`ObjectDisposedException`](https://learn.microsoft.com/dotnet/api/system.objectdisposedexception) — The file the image was opened from is disposed.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file the image was opened from cannot be read.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisfimage-copyrowsasync-1-system-int32-system-int64-system-int32-system-memory-0-system-threading-cancellationtoken"></a>
### `CopyRowsAsync<T>(int, long, int, Memory<T>, CancellationToken)`

The asynchronous version of [`XisfImage.CopyRows`](#eleris-xisfnet-xisfimage-copyrows-1-system-int32-system-int64-system-int32-system-span-0-system-threading-cancellationtoken).

```csharp
public Task CopyRowsAsync<T>(int channel, long firstRow, int rowCount, Memory<T> destination, CancellationToken cancellationToken = default) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of the [`XisfImage.SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat).

**Parameters**

- `channel` — The zero-based index of the channel.
- `firstRow` — The zero-based index of the first row.
- `rowCount` — The number of rows.
- `destination` — Receives the samples in its first `rowCount` times [`XisfImage.Width`](#eleris-xisfnet-xisfimage-width) items.
- `cancellationToken` — Stops the read between two chunks of data.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `channel` is not a channel of the image, the rows are not in the image, or they hold more samples than an array.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `destination` holds fewer than `rowCount` times [`XisfImage.Width`](#eleris-xisfnet-xisfimage-width) items.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The stored data cannot be read: it is damaged ([`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md), [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md), which also reports a codec that this version does not implement), exceeds a limit of the reading options ([`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md)), or is in a resource of a distributed unit that cannot be reached ([`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md)).
- [`ObjectDisposedException`](https://learn.microsoft.com/dotnet/api/system.objectdisposedexception) — The file the image was opened from is disposed.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file the image was opened from cannot be read.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisfimage-create-1-system-readonlyspan-0-system-collections-generic-ireadonlylist-system-int32-system-int32-eleris-xisfnet-xisfpixelstorage"></a>
### `Create<T>(ReadOnlySpan<T>, IReadOnlyList<int>, int, XisfPixelStorage)`

Creates an image of any number of dimensions from samples in a given order.

```csharp
public static XisfImage Create<T>(ReadOnlySpan<T> samples, IReadOnlyList<int> dimensions, int channelCount, XisfPixelStorage layout = XisfPixelStorage.Planar) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of a sample format (see [`XisfImage.Create`](#eleris-xisfnet-xisfimage-create-1-system-readonlyspan-0-system-int32-system-int32-system-int32)).

**Parameters**

- `samples` — The samples, the first dimension varying fastest, copied into the image.
- `dimensions` — The size of each dimension (width, height, depth...), at least one, each at least 1.
- `channelCount` — The number of channels, at least 1.
- `layout` — The order of `samples`. It also becomes the [`XisfImage.PixelStorage`](#eleris-xisfnet-xisfimage-pixelstorage) of the image.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The geometry is not valid, its number of samples is not the length of `samples`, or `T` is not the type of a sample format.

<a id="eleris-xisfnet-xisfimage-create-1-system-readonlyspan-0-system-int32-system-int32-system-int32"></a>
### `Create<T>(ReadOnlySpan<T>, int, int, int)`

Creates a two-dimensional image from samples in planar order (all the samples of channel 0, then of channel 1...).

```csharp
public static XisfImage Create<T>(ReadOnlySpan<T> samples, int width, int height, int channelCount = 1) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of a sample format: [`Byte`](https://learn.microsoft.com/dotnet/api/system.byte), [`UInt16`](https://learn.microsoft.com/dotnet/api/system.uint16), [`UInt32`](https://learn.microsoft.com/dotnet/api/system.uint32), [`UInt64`](https://learn.microsoft.com/dotnet/api/system.uint64), [`Single`](https://learn.microsoft.com/dotnet/api/system.single), [`Double`](https://learn.microsoft.com/dotnet/api/system.double), [`XisfComplex32`](Eleris.XisfNet.XisfComplex32.md) or [`Complex`](https://learn.microsoft.com/dotnet/api/system.numerics.complex).

**Parameters**

- `samples` — The samples, row by row (the first dimension varies fastest), copied into the image.
- `width` — The number of columns.
- `height` — The number of rows.
- `channelCount` — The number of channels, 1 by default. With 3 or more, set [`XisfImage.ColorSpace`](#eleris-xisfnet-xisfimage-colorspace) to RGB for a color image.

<a id="eleris-xisfnet-xisfimage-readchannel-1-system-int32-system-threading-cancellationtoken"></a>
### `ReadChannel<T>(int, CancellationToken)`

Reads the samples of one channel. In a planar image attached to a file, only the bytes of that channel are read, unless the block has a checksum to verify.

```csharp
public T[] ReadChannel<T>(int channel, CancellationToken cancellationToken = default) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of the [`XisfImage.SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat).

**Parameters**

- `channel` — The zero-based index of the channel.
- `cancellationToken` — Stops the read between two chunks of data.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format, or the samples of a channel do not fit in an array (read it by rows).
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `channel` is not a channel of the image.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The stored data cannot be read: it is damaged ([`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md), [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md), which also reports a codec that this version does not implement), exceeds a limit of the reading options ([`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md)), or is in a resource of a distributed unit that cannot be reached ([`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md)).
- [`ObjectDisposedException`](https://learn.microsoft.com/dotnet/api/system.objectdisposedexception) — The file the image was opened from is disposed.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file the image was opened from cannot be read.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisfimage-readchannelasync-1-system-int32-system-threading-cancellationtoken"></a>
### `ReadChannelAsync<T>(int, CancellationToken)`

Reads the samples of one channel, with asynchronous I/O (see [`XisfImage.ReadChannel`](#eleris-xisfnet-xisfimage-readchannel-1-system-int32-system-threading-cancellationtoken)).

```csharp
public Task<T[]> ReadChannelAsync<T>(int channel, CancellationToken cancellationToken = default) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of the [`XisfImage.SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat).

**Parameters**

- `channel` — The zero-based index of the channel.
- `cancellationToken` — Stops the read between two chunks of data.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format, or the samples of a channel do not fit in an array (read it by rows).
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `channel` is not a channel of the image.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The stored data cannot be read: it is damaged ([`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md), [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md), which also reports a codec that this version does not implement), exceeds a limit of the reading options ([`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md)), or is in a resource of a distributed unit that cannot be reached ([`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md)).
- [`ObjectDisposedException`](https://learn.microsoft.com/dotnet/api/system.objectdisposedexception) — The file the image was opened from is disposed.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file the image was opened from cannot be read.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisfimage-readpixels-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken"></a>
### `ReadPixels<T>(XisfPixelStorage, CancellationToken)`

Reads all the samples.

```csharp
public T[] ReadPixels<T>(XisfPixelStorage layout = XisfPixelStorage.Planar, CancellationToken cancellationToken = default) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of the [`XisfImage.SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat) (see [`XisfSampleFormat`](Eleris.XisfNet.XisfSampleFormat.md)).

**Parameters**

- `layout` — The order of the returned samples: planar (the default) or normal, whatever the order in the file.
- `cancellationToken` — Stops the read between two chunks of data.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format, or the samples of the image do not fit in an array (read it by rows).
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `layout` is not a defined value.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The stored data cannot be read: it is damaged ([`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md), [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md), which also reports a codec that this version does not implement), exceeds a limit of the reading options ([`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md)), or is in a resource of a distributed unit that cannot be reached ([`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md)).
- [`ObjectDisposedException`](https://learn.microsoft.com/dotnet/api/system.objectdisposedexception) — The file the image was opened from is disposed.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file the image was opened from cannot be read.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisfimage-readpixelsasync-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken"></a>
### `ReadPixelsAsync<T>(XisfPixelStorage, CancellationToken)`

Reads all the samples, with asynchronous I/O (see [`XisfImage.ReadPixels`](#eleris-xisfnet-xisfimage-readpixels-1-eleris-xisfnet-xisfpixelstorage-system-threading-cancellationtoken)).

```csharp
public Task<T[]> ReadPixelsAsync<T>(XisfPixelStorage layout = XisfPixelStorage.Planar, CancellationToken cancellationToken = default) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of the [`XisfImage.SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat).

**Parameters**

- `layout` — The order of the returned samples.
- `cancellationToken` — Stops the read between two chunks of data.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format, or the samples of the image do not fit in an array (read it by rows).
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `layout` is not a defined value.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The stored data cannot be read: it is damaged ([`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md), [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md), which also reports a codec that this version does not implement), exceeds a limit of the reading options ([`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md)), or is in a resource of a distributed unit that cannot be reached ([`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md)).
- [`ObjectDisposedException`](https://learn.microsoft.com/dotnet/api/system.objectdisposedexception) — The file the image was opened from is disposed.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file the image was opened from cannot be read.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisfimage-readrows-1-system-int32-system-int64-system-int32-system-threading-cancellationtoken"></a>
### `ReadRows<T>(int, long, int, CancellationToken)`

Reads rows of one channel into a new array (see [`XisfImage.CopyRows`](#eleris-xisfnet-xisfimage-copyrows-1-system-int32-system-int64-system-int32-system-span-0-system-threading-cancellationtoken)).

```csharp
public T[] ReadRows<T>(int channel, long firstRow, int rowCount, CancellationToken cancellationToken = default) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of the [`XisfImage.SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat).

**Parameters**

- `channel` — The zero-based index of the channel.
- `firstRow` — The zero-based index of the first row.
- `rowCount` — The number of rows; `rowCount` times [`XisfImage.Width`](#eleris-xisfnet-xisfimage-width) samples must fit in an array.
- `cancellationToken` — Stops the read between two chunks of data.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `channel` is not a channel of the image, the rows are not in the image, or they hold more samples than an array.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The stored data cannot be read: it is damaged ([`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md), [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md), which also reports a codec that this version does not implement), exceeds a limit of the reading options ([`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md)), or is in a resource of a distributed unit that cannot be reached ([`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md)).
- [`ObjectDisposedException`](https://learn.microsoft.com/dotnet/api/system.objectdisposedexception) — The file the image was opened from is disposed.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file the image was opened from cannot be read.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisfimage-readrowsasync-1-system-int32-system-int64-system-int32-system-threading-cancellationtoken"></a>
### `ReadRowsAsync<T>(int, long, int, CancellationToken)`

Reads rows of one channel into a new array, with asynchronous I/O (see [`XisfImage.CopyRows`](#eleris-xisfnet-xisfimage-copyrows-1-system-int32-system-int64-system-int32-system-span-0-system-threading-cancellationtoken)).

```csharp
public Task<T[]> ReadRowsAsync<T>(int channel, long firstRow, int rowCount, CancellationToken cancellationToken = default) where T : unmanaged
```

**Type parameters**

- `T` — The .NET type of the [`XisfImage.SampleFormat`](#eleris-xisfnet-xisfimage-sampleformat).

**Parameters**

- `channel` — The zero-based index of the channel.
- `firstRow` — The zero-based index of the first row.
- `rowCount` — The number of rows.
- `cancellationToken` — Stops the read between two chunks of data.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — `channel` is not a channel of the image, the rows are not in the image, or they hold more samples than an array.
- [`XisfException`](Eleris.XisfNet.XisfException.md) — The stored data cannot be read: it is damaged ([`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md), [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md), which also reports a codec that this version does not implement), exceeds a limit of the reading options ([`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md)), or is in a resource of a distributed unit that cannot be reached ([`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md)).
- [`ObjectDisposedException`](https://learn.microsoft.com/dotnet/api/system.objectdisposedexception) — The file the image was opened from is disposed.
- [`IOException`](https://learn.microsoft.com/dotnet/api/system.io.ioexception) — The file the image was opened from cannot be read.
- [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) — `cancellationToken` was cancelled.

<a id="eleris-xisfnet-xisfimage-setpixels-1-system-readonlyspan-0-eleris-xisfnet-xisfpixelstorage"></a>
### `SetPixels<T>(ReadOnlySpan<T>, XisfPixelStorage)`

Replaces the samples, keeping the geometry. The sample format becomes the one of `T`; the [`XisfImage.PixelStorage`](#eleris-xisfnet-xisfimage-pixelstorage) becomes `layout`.

```csharp
public void SetPixels<T>(ReadOnlySpan<T> samples, XisfPixelStorage layout = XisfPixelStorage.Planar) where T : unmanaged
```

**Type parameters**

- `T` — The type of the samples, which gives the sample format (see [`XisfSampleFormat`](Eleris.XisfNet.XisfSampleFormat.md)).

**Parameters**

- `samples` — The samples, [`XisfImage.SampleCount`](#eleris-xisfnet-xisfimage-samplecount) of them, copied into the image.
- `layout` — The order of `samples`.

<a id="eleris-xisfnet-xisfimage-tostring"></a>
### `ToString()`

A text for display: the geometry, the sample format, the color space and the identifier.

```csharp
public override string ToString()
```
