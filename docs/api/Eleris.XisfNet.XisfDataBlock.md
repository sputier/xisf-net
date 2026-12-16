# XisfDataBlock Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfDataBlock`

How a data block is stored in the file it was read from: its location, byte order, checksum and compression, as the attributes of its element say. It describes the file; changing an image or a property does not change it, and a save chooses its own layout.

```csharp
public sealed class XisfDataBlock
```

## Properties

| Member | Description |
| --- | --- |
| [`BlockIndexId`](#eleris-xisfnet-xisfdatablock-blockindexid) | The unique id of the block in the block index of an XISF data blocks file (`.xisb`), written after the parentheses as an unsigned integer, in hexadecimal with `0x` (`path(@header_dir/m42.xisb):0x1f`) or in decimal; null when the reference is the block itself, or for the other locations. |
| [`ByteOrder`](#eleris-xisfnet-xisfdatablock-byteorder) | The byte order of the items of the block. |
| [`Checksum`](#eleris-xisfnet-xisfdatablock-checksum) | The digest of the stored bytes, in lowercase hexadecimal, or null. |
| [`ChecksumAlgorithm`](#eleris-xisfnet-xisfdatablock-checksumalgorithm) | The algorithm of the checksum of the block, or [`XisfChecksumAlgorithm.None`](Eleris.XisfNet.XisfChecksumAlgorithm.md#eleris-xisfnet-xisfchecksumalgorithm-none). |
| [`Compression`](#eleris-xisfnet-xisfdatablock-compression) | How the block is compressed: its codec and whether its bytes are shuffled, with a null [`XisfCompression.Level`](Eleris.XisfNet.XisfCompression.md#eleris-xisfnet-xisfcompression-level) (a file does not record the level). |
| [`CompressionAttribute`](#eleris-xisfnet-xisfdatablock-compressionattribute) | The `compression` attribute as written (`codec:uncompressed-size[:item-size]`), or null when the block is not compressed. |
| [`Encoding`](#eleris-xisfnet-xisfdatablock-encoding) | The encoding of an inline or embedded block: `base64` or `hex`; null for the other locations. |
| [`Location`](#eleris-xisfnet-xisfdatablock-location) | Where the bytes are stored. |
| [`Position`](#eleris-xisfnet-xisfdatablock-position) | The position of an attached block from the start of the file, in bytes; 0 for the other locations, including the blocks of a distributed unit, whose place is in their own file. |
| [`Reference`](#eleris-xisfnet-xisfdatablock-reference) | The URL or path of a block of a distributed unit, as written between the parentheses, or null. |
| [`Size`](#eleris-xisfnet-xisfdatablock-size) | The number of bytes stored: after decoding the base64 or hexadecimal text, before decompression. -1 when unknown ([`XisfBlockLocation.Url`](Eleris.XisfNet.XisfBlockLocation.md#eleris-xisfnet-xisfblocklocation-url), [`XisfBlockLocation.Path`](Eleris.XisfNet.XisfBlockLocation.md#eleris-xisfnet-xisfblocklocation-path)). |
| [`SubblocksAttribute`](#eleris-xisfnet-xisfdatablock-subblocksattribute) | The `subblocks` attribute of a compressed block as written, or null. |

## Methods

| Member | Description |
| --- | --- |
| [`ToString()`](#eleris-xisfnet-xisfdatablock-tostring) | A text for display: the location, and the position and size of the block or its reference. |

## Property details

<a id="eleris-xisfnet-xisfdatablock-blockindexid"></a>
### `BlockIndexId`

The unique id of the block in the block index of an XISF data blocks file (`.xisb`), written after the parentheses as an unsigned integer, in hexadecimal with `0x` (`path(@header_dir/m42.xisb):0x1f`) or in decimal; null when the reference is the block itself, or for the other locations.

```csharp
public ulong? BlockIndexId { get; }
```

<a id="eleris-xisfnet-xisfdatablock-byteorder"></a>
### `ByteOrder`

The byte order of the items of the block.

```csharp
public XisfByteOrder ByteOrder { get; }
```

<a id="eleris-xisfnet-xisfdatablock-checksum"></a>
### `Checksum`

The digest of the stored bytes, in lowercase hexadecimal, or null.

```csharp
public string? Checksum { get; }
```

<a id="eleris-xisfnet-xisfdatablock-checksumalgorithm"></a>
### `ChecksumAlgorithm`

The algorithm of the checksum of the block, or [`XisfChecksumAlgorithm.None`](Eleris.XisfNet.XisfChecksumAlgorithm.md#eleris-xisfnet-xisfchecksumalgorithm-none).

```csharp
public XisfChecksumAlgorithm ChecksumAlgorithm { get; }
```

<a id="eleris-xisfnet-xisfdatablock-compression"></a>
### `Compression`

How the block is compressed: its codec and whether its bytes are shuffled, with a null [`XisfCompression.Level`](Eleris.XisfNet.XisfCompression.md#eleris-xisfnet-xisfcompression-level) (a file does not record the level). Null when the block is not compressed, and when its codec is not one of XISF 1.0: then only [`XisfDataBlock.CompressionAttribute`](#eleris-xisfnet-xisfdatablock-compressionattribute) says how it is stored. It is the type of [`XisfImage.Compression`](Eleris.XisfNet.XisfImage.md#eleris-xisfnet-xisfimage-compression): an image can be written as it was stored with `image.Compression = image.DataBlock?.Compression`.

```csharp
public XisfCompression? Compression { get; }
```

<a id="eleris-xisfnet-xisfdatablock-compressionattribute"></a>
### `CompressionAttribute`

The `compression` attribute as written (`codec:uncompressed-size[:item-size]`), or null when the block is not compressed. It is set for every compressed block, including one whose codec this version does not know.

```csharp
public string? CompressionAttribute { get; }
```

<a id="eleris-xisfnet-xisfdatablock-encoding"></a>
### `Encoding`

The encoding of an inline or embedded block: `base64` or `hex`; null for the other locations.

```csharp
public string? Encoding { get; }
```

<a id="eleris-xisfnet-xisfdatablock-location"></a>
### `Location`

Where the bytes are stored.

```csharp
public XisfBlockLocation Location { get; }
```

<a id="eleris-xisfnet-xisfdatablock-position"></a>
### `Position`

The position of an attached block from the start of the file, in bytes; 0 for the other locations, including the blocks of a distributed unit, whose place is in their own file.

```csharp
public long Position { get; }
```

<a id="eleris-xisfnet-xisfdatablock-reference"></a>
### `Reference`

The URL or path of a block of a distributed unit, as written between the parentheses, or null.

```csharp
public string? Reference { get; }
```

<a id="eleris-xisfnet-xisfdatablock-size"></a>
### `Size`

The number of bytes stored: after decoding the base64 or hexadecimal text, before decompression. -1 when unknown ([`XisfBlockLocation.Url`](Eleris.XisfNet.XisfBlockLocation.md#eleris-xisfnet-xisfblocklocation-url), [`XisfBlockLocation.Path`](Eleris.XisfNet.XisfBlockLocation.md#eleris-xisfnet-xisfblocklocation-path)).

```csharp
public long Size { get; }
```

<a id="eleris-xisfnet-xisfdatablock-subblocksattribute"></a>
### `SubblocksAttribute`

The `subblocks` attribute of a compressed block as written, or null.

```csharp
public string? SubblocksAttribute { get; }
```

## Method details

<a id="eleris-xisfnet-xisfdatablock-tostring"></a>
### `ToString()`

A text for display: the location, and the position and size of the block or its reference.

```csharp
public override string ToString()
```
