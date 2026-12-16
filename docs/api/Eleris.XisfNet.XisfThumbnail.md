# XisfThumbnail Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfThumbnail`

A small version of an image kept with it (a `Thumbnail` element): two dimensions, 8 or 16 bits per sample. Its samples are held in memory.

```csharp
public sealed class XisfThumbnail
```

## Properties

| Member | Description |
| --- | --- |
| [`Bounds`](#eleris-xisfnet-xisfthumbnail-bounds) | The range of the sample values read from a `bounds` attribute, or null for the whole range of the sample format. |
| [`ChannelCount`](#eleris-xisfnet-xisfthumbnail-channelcount) | The number of channels. |
| [`ColorSpace`](#eleris-xisfnet-xisfthumbnail-colorspace) | The color space. |
| [`Height`](#eleris-xisfnet-xisfthumbnail-height) | The number of rows. |
| [`PixelStorage`](#eleris-xisfnet-xisfthumbnail-pixelstorage) | The order of the samples, as [`XisfImage.PixelStorage`](Eleris.XisfNet.XisfImage.md#eleris-xisfnet-xisfimage-pixelstorage). |
| [`SampleCount`](#eleris-xisfnet-xisfthumbnail-samplecount) | The number of samples: width times height times channels. |
| [`SampleFormat`](#eleris-xisfnet-xisfthumbnail-sampleformat) | [`XisfSampleFormat.UInt8`](Eleris.XisfNet.XisfSampleFormat.md#eleris-xisfnet-xisfsampleformat-uint8) or [`XisfSampleFormat.UInt16`](Eleris.XisfNet.XisfSampleFormat.md#eleris-xisfnet-xisfsampleformat-uint16). |
| [`Width`](#eleris-xisfnet-xisfthumbnail-width) | The number of columns. |

## Methods

| Member | Description |
| --- | --- |
| [`Create<T>(ReadOnlySpan<T>, int, int, int, XisfColorSpace?, XisfPixelStorage)`](#eleris-xisfnet-xisfthumbnail-create-1-system-readonlyspan-0-system-int32-system-int32-system-int32-system-nullable-eleris-xisfnet-xisfcolorspace-eleris-xisfnet-xisfpixelstorage) | Creates a thumbnail from samples, which are copied. |
| [`ReadPixels<T>()`](#eleris-xisfnet-xisfthumbnail-readpixels-1) | Copies the samples, in the order of [`XisfThumbnail.PixelStorage`](#eleris-xisfnet-xisfthumbnail-pixelstorage). |
| [`ToString()`](#eleris-xisfnet-xisfthumbnail-tostring) | A text for display: the geometry, the sample format and the color space. |

## Property details

<a id="eleris-xisfnet-xisfthumbnail-bounds"></a>
### `Bounds`

The range of the sample values read from a `bounds` attribute, or null for the whole range of the sample format. Section 11.12 gives a thumbnail no `bounds`: it is read from the files that have one, and never written.

```csharp
public XisfBounds? Bounds { get; set; }
```

<a id="eleris-xisfnet-xisfthumbnail-channelcount"></a>
### `ChannelCount`

The number of channels.

```csharp
public int ChannelCount { get; }
```

<a id="eleris-xisfnet-xisfthumbnail-colorspace"></a>
### `ColorSpace`

The color space.

```csharp
public XisfColorSpace ColorSpace { get; }
```

<a id="eleris-xisfnet-xisfthumbnail-height"></a>
### `Height`

The number of rows.

```csharp
public int Height { get; }
```

<a id="eleris-xisfnet-xisfthumbnail-pixelstorage"></a>
### `PixelStorage`

The order of the samples, as [`XisfImage.PixelStorage`](Eleris.XisfNet.XisfImage.md#eleris-xisfnet-xisfimage-pixelstorage).

```csharp
public XisfPixelStorage PixelStorage { get; }
```

<a id="eleris-xisfnet-xisfthumbnail-samplecount"></a>
### `SampleCount`

The number of samples: width times height times channels.

```csharp
public int SampleCount { get; }
```

<a id="eleris-xisfnet-xisfthumbnail-sampleformat"></a>
### `SampleFormat`

[`XisfSampleFormat.UInt8`](Eleris.XisfNet.XisfSampleFormat.md#eleris-xisfnet-xisfsampleformat-uint8) or [`XisfSampleFormat.UInt16`](Eleris.XisfNet.XisfSampleFormat.md#eleris-xisfnet-xisfsampleformat-uint16).

```csharp
public XisfSampleFormat SampleFormat { get; }
```

<a id="eleris-xisfnet-xisfthumbnail-width"></a>
### `Width`

The number of columns.

```csharp
public int Width { get; }
```

## Method details

<a id="eleris-xisfnet-xisfthumbnail-create-1-system-readonlyspan-0-system-int32-system-int32-system-int32-system-nullable-eleris-xisfnet-xisfcolorspace-eleris-xisfnet-xisfpixelstorage"></a>
### `Create<T>(ReadOnlySpan<T>, int, int, int, XisfColorSpace?, XisfPixelStorage)`

Creates a thumbnail from samples, which are copied.

```csharp
public static XisfThumbnail Create<T>(ReadOnlySpan<T> samples, int width, int height, int channelCount = 1, XisfColorSpace? colorSpace = null, XisfPixelStorage layout = XisfPixelStorage.Planar) where T : unmanaged
```

**Type parameters**

- `T` — [`Byte`](https://learn.microsoft.com/dotnet/api/system.byte) for 8-bit samples ([`XisfSampleFormat.UInt8`](Eleris.XisfNet.XisfSampleFormat.md#eleris-xisfnet-xisfsampleformat-uint8)) or [`UInt16`](https://learn.microsoft.com/dotnet/api/system.uint16) for 16-bit samples ([`XisfSampleFormat.UInt16`](Eleris.XisfNet.XisfSampleFormat.md#eleris-xisfnet-xisfsampleformat-uint16)).

**Parameters**

- `samples` — The samples, `width` times `height` times `channelCount` of them, in the order of `layout`.
- `width` — The number of columns, from 1 to 1024 (section 11.12).
- `height` — The number of rows, from 1 to 1024 (section 11.12).
- `channelCount` — The number of channels, at least 1.
- `colorSpace` — The color space; by default RGB for 3 channels or more, and gray for fewer.
- `layout` — The order of the samples, which becomes the [`XisfThumbnail.PixelStorage`](#eleris-xisfnet-xisfthumbnail-pixelstorage) of the thumbnail.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — `T` is not [`Byte`](https://learn.microsoft.com/dotnet/api/system.byte) or [`UInt16`](https://learn.microsoft.com/dotnet/api/system.uint16), the number of samples is not the one of the geometry, or the color space needs more channels.

<a id="eleris-xisfnet-xisfthumbnail-readpixels-1"></a>
### `ReadPixels<T>()`

Copies the samples, in the order of [`XisfThumbnail.PixelStorage`](#eleris-xisfnet-xisfthumbnail-pixelstorage).

```csharp
public T[] ReadPixels<T>() where T : unmanaged
```

**Type parameters**

- `T` — [`Byte`](https://learn.microsoft.com/dotnet/api/system.byte) for [`XisfSampleFormat.UInt8`](Eleris.XisfNet.XisfSampleFormat.md#eleris-xisfnet-xisfsampleformat-uint8), [`UInt16`](https://learn.microsoft.com/dotnet/api/system.uint16) for [`XisfSampleFormat.UInt16`](Eleris.XisfNet.XisfSampleFormat.md#eleris-xisfnet-xisfsampleformat-uint16).

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) — `T` is not the type of the sample format.

<a id="eleris-xisfnet-xisfthumbnail-tostring"></a>
### `ToString()`

A text for display: the geometry, the sample format and the color space.

```csharp
public override string ToString()
```
