# XisfCompression Record

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfCompression`

How the data blocks of a file are compressed when it is written: a codec, an optional byte shuffling step and a level. Set it for a whole file with [`XisfWriteOptions.Compression`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-compression), or for one image with [`XisfImage.Compression`](Eleris.XisfNet.XisfImage.md#eleris-xisfnet-xisfimage-compression).

```csharp
public sealed record XisfCompression : IEquatable<XisfCompression>
```

**Remarks**

A block is stored uncompressed when compression does not make it smaller. Blocks above 1 GiB are split into compression sub-blocks.

## Constructors

| Member | Description |
| --- | --- |
| [`XisfCompression(XisfCompressionCodec, int?, bool)`](#eleris-xisfnet-xisfcompression-ctor-eleris-xisfnet-xisfcompressioncodec-system-nullable-system-int32-system-boolean) | How the data blocks of a file are compressed when it is written: a codec, an optional byte shuffling step and a level. |

## Fields

| Member | Description |
| --- | --- |
| [`MaxLevel`](#eleris-xisfnet-xisfcompression-maxlevel) | The highest level of the codec-independent scale. |
| [`MinLevel`](#eleris-xisfnet-xisfcompression-minlevel) | The lowest level of the codec-independent scale. |

## Properties

| Member | Description |
| --- | --- |
| [`Codec`](#eleris-xisfnet-xisfcompression-codec) | The codec, or [`XisfCompressionCodec.None`](Eleris.XisfNet.XisfCompressionCodec.md#eleris-xisfnet-xisfcompressioncodec-none) for no compression. |
| [`Level`](#eleris-xisfnet-xisfcompression-level) | The compression level on the codec-independent scale of XISF, from 1 (fastest, largest output) to 100 (slowest, smallest output), or null for the default level of the codec. |
| [`Lz4`](#eleris-xisfnet-xisfcompression-lz4) | LZ4 (fast mode), with byte shuffling. |
| [`Lz4Hc`](#eleris-xisfnet-xisfcompression-lz4hc) | LZ4 high compression at its default level, with byte shuffling. |
| [`None`](#eleris-xisfnet-xisfcompression-none) | No compression. |
| [`Shuffle`](#eleris-xisfnet-xisfcompression-shuffle) | Whether the bytes of the items (the samples of an image, the elements of a vector or a matrix) are regrouped by significance before compressing (the `+sh` variants of the codecs). |
| [`Zlib`](#eleris-xisfnet-xisfcompression-zlib) | zlib at its default level, without shuffling. |
| [`Zstd`](#eleris-xisfnet-xisfcompression-zstd) | Zstandard at its default level, with byte shuffling. |

## Constructor details

<a id="eleris-xisfnet-xisfcompression-ctor-eleris-xisfnet-xisfcompressioncodec-system-nullable-system-int32-system-boolean"></a>
### `XisfCompression(XisfCompressionCodec, int?, bool)`

How the data blocks of a file are compressed when it is written: a codec, an optional byte shuffling step and a level. Set it for a whole file with [`XisfWriteOptions.Compression`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-compression), or for one image with [`XisfImage.Compression`](Eleris.XisfNet.XisfImage.md#eleris-xisfnet-xisfimage-compression).

```csharp
public XisfCompression(XisfCompressionCodec Codec, int? Level = null, bool Shuffle = false)
```

**Parameters**

- `Codec` — The codec, or [`XisfCompressionCodec.None`](Eleris.XisfNet.XisfCompressionCodec.md#eleris-xisfnet-xisfcompressioncodec-none) for no compression.
- `Level` — The compression level on the codec-independent scale of XISF, from 1 (fastest, largest output) to 100 (slowest, smallest output), or null for the default level of the codec. The scale is mapped linearly onto the levels of each codec: 1 to 9 for zlib, 1 to 12 for lz4hc and 1 to 9 for Zstandard. [`XisfCompressionCodec.Lz4`](Eleris.XisfNet.XisfCompressionCodec.md#eleris-xisfnet-xisfcompressioncodec-lz4) has no level and ignores it.
- `Shuffle` — Whether the bytes of the items (the samples of an image, the elements of a vector or a matrix) are regrouped by significance before compressing (the `+sh` variants of the codecs). It usually makes numeric data, such as 16-bit or floating point pixels, smaller. It has no effect on data of 1-byte items.

**Remarks**

A block is stored uncompressed when compression does not make it smaller. Blocks above 1 GiB are split into compression sub-blocks.

## Field details

<a id="eleris-xisfnet-xisfcompression-maxlevel"></a>
### `MaxLevel`

The highest level of the codec-independent scale.

```csharp
public const int MaxLevel = 100
```

<a id="eleris-xisfnet-xisfcompression-minlevel"></a>
### `MinLevel`

The lowest level of the codec-independent scale.

```csharp
public const int MinLevel = 1
```

## Property details

<a id="eleris-xisfnet-xisfcompression-codec"></a>
### `Codec`

The codec, or [`XisfCompressionCodec.None`](Eleris.XisfNet.XisfCompressionCodec.md#eleris-xisfnet-xisfcompressioncodec-none) for no compression.

```csharp
public XisfCompressionCodec Codec { get; init; }
```

<a id="eleris-xisfnet-xisfcompression-level"></a>
### `Level`

The compression level on the codec-independent scale of XISF, from 1 (fastest, largest output) to 100 (slowest, smallest output), or null for the default level of the codec. The scale is mapped linearly onto the levels of each codec: 1 to 9 for zlib, 1 to 12 for lz4hc and 1 to 9 for Zstandard. [`XisfCompressionCodec.Lz4`](Eleris.XisfNet.XisfCompressionCodec.md#eleris-xisfnet-xisfcompressioncodec-lz4) has no level and ignores it.

```csharp
public int? Level { get; init; }
```

<a id="eleris-xisfnet-xisfcompression-lz4"></a>
### `Lz4`

LZ4 (fast mode), with byte shuffling.

```csharp
public static XisfCompression Lz4 { get; }
```

<a id="eleris-xisfnet-xisfcompression-lz4hc"></a>
### `Lz4Hc`

LZ4 high compression at its default level, with byte shuffling.

```csharp
public static XisfCompression Lz4Hc { get; }
```

<a id="eleris-xisfnet-xisfcompression-none"></a>
### `None`

No compression.

```csharp
public static XisfCompression None { get; }
```

<a id="eleris-xisfnet-xisfcompression-shuffle"></a>
### `Shuffle`

Whether the bytes of the items (the samples of an image, the elements of a vector or a matrix) are regrouped by significance before compressing (the `+sh` variants of the codecs). It usually makes numeric data, such as 16-bit or floating point pixels, smaller. It has no effect on data of 1-byte items.

```csharp
public bool Shuffle { get; init; }
```

<a id="eleris-xisfnet-xisfcompression-zlib"></a>
### `Zlib`

zlib at its default level, without shuffling.

```csharp
public static XisfCompression Zlib { get; }
```

<a id="eleris-xisfnet-xisfcompression-zstd"></a>
### `Zstd`

Zstandard at its default level, with byte shuffling.

```csharp
public static XisfCompression Zstd { get; }
```
