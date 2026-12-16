# XisfWriteOptions Record

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfWriteOptions`

Options of [`XisfFile.Save`](Eleris.XisfNet.XisfFile.md#eleris-xisfnet-xisffile-save-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken) and its overloads. Set them with an object initializer, or derive them from [`XisfWriteOptions.Default`](#eleris-xisfnet-xisfwriteoptions-default) with a `with` expression. They are checked when they are passed to a method: a value out of its range throws an [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) named `options`.

```csharp
public sealed record XisfWriteOptions : IEquatable<XisfWriteOptions>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfWriteOptions()`](#eleris-xisfnet-xisfwriteoptions-ctor) | Options with the default values, the same as [`XisfWriteOptions.Default`](#eleris-xisfnet-xisfwriteoptions-default). |

## Properties

| Member | Description |
| --- | --- |
| [`BlockAlignment`](#eleris-xisfnet-xisfwriteoptions-blockalignment) | The alignment of the attached blocks, in bytes, from 1 (no alignment) to 65535. |
| [`ChecksumAlgorithm`](#eleris-xisfnet-xisfwriteoptions-checksumalgorithm) | The algorithm of the checksum written for every data block, or [`XisfChecksumAlgorithm.None`](Eleris.XisfNet.XisfChecksumAlgorithm.md#eleris-xisfnet-xisfchecksumalgorithm-none) (the default, as in PixInsight) for none. |
| [`Compression`](#eleris-xisfnet-xisfwriteoptions-compression) | How the pixels of the images and the blocks of the properties are compressed, or null (the default) for no compression. |
| [`CreatorApplication`](#eleris-xisfnet-xisfwriteoptions-creatorapplication) | The value of the `XISF:CreatorApplication` metadata property: the name and version of your program, as section 11.4.1 asks (`My Stacker 2.1`). |
| [`Default`](#eleris-xisfnet-xisfwriteoptions-default) | The default options. |
| [`MaxInlineBlockSize`](#eleris-xisfnet-xisfwriteoptions-maxinlineblocksize) | The largest block, in bytes, written inline in the XML header (encoded in base64) instead of being attached after it, from 0 (never inline) to 65535. |
| [`Signing`](#eleris-xisfnet-xisfwriteoptions-signing) | Signs the header with an XML signature, or null (the default) for none. |

## Constructor details

<a id="eleris-xisfnet-xisfwriteoptions-ctor"></a>
### `XisfWriteOptions()`

Options with the default values, the same as [`XisfWriteOptions.Default`](#eleris-xisfnet-xisfwriteoptions-default).

```csharp
public XisfWriteOptions()
```

## Property details

<a id="eleris-xisfnet-xisfwriteoptions-blockalignment"></a>
### `BlockAlignment`

The alignment of the attached blocks, in bytes, from 1 (no alignment) to 65535. Each attached block starts at a multiple of it, and the gap is filled with zeros. The default, 4096, is the one of PixInsight.

```csharp
public int BlockAlignment { get; init; }
```

<a id="eleris-xisfnet-xisfwriteoptions-checksumalgorithm"></a>
### `ChecksumAlgorithm`

The algorithm of the checksum written for every data block, or [`XisfChecksumAlgorithm.None`](Eleris.XisfNet.XisfChecksumAlgorithm.md#eleris-xisfnet-xisfchecksumalgorithm-none) (the default, as in PixInsight) for none.

```csharp
public XisfChecksumAlgorithm ChecksumAlgorithm { get; init; }
```

<a id="eleris-xisfnet-xisfwriteoptions-compression"></a>
### `Compression`

How the pixels of the images and the blocks of the properties are compressed, or null (the default) for no compression. An image can override it with [`XisfImage.Compression`](Eleris.XisfNet.XisfImage.md#eleris-xisfnet-xisfimage-compression). See [`XisfCompression`](Eleris.XisfNet.XisfCompression.md).

```csharp
public XisfCompression? Compression { get; init; }
```

<a id="eleris-xisfnet-xisfwriteoptions-creatorapplication"></a>
### `CreatorApplication`

The value of the `XISF:CreatorApplication` metadata property: the name and version of your program, as section 11.4.1 asks (`My Stacker 2.1`). When null (the default), the library writes its own name and version. An empty or blank value makes a save throw an [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception).

```csharp
public string? CreatorApplication { get; init; }
```

<a id="eleris-xisfnet-xisfwriteoptions-default"></a>
### `Default`

The default options.

```csharp
public static XisfWriteOptions Default { get; }
```

<a id="eleris-xisfnet-xisfwriteoptions-maxinlineblocksize"></a>
### `MaxInlineBlockSize`

The largest block, in bytes, written inline in the XML header (encoded in base64) instead of being attached after it, from 0 (never inline) to 65535. The default, 3072, is the one of PixInsight.

```csharp
public int MaxInlineBlockSize { get; init; }
```

<a id="eleris-xisfnet-xisfwriteoptions-signing"></a>
### `Signing`

Signs the header with an XML signature, or null (the default) for none. A signed file needs a checksum on each block outside the header: when [`XisfWriteOptions.ChecksumAlgorithm`](#eleris-xisfnet-xisfwriteoptions-checksumalgorithm) is [`XisfChecksumAlgorithm.None`](Eleris.XisfNet.XisfChecksumAlgorithm.md#eleris-xisfnet-xisfchecksumalgorithm-none), SHA-256 is used; SHA-1 is refused.

```csharp
public XisfSigningOptions? Signing { get; init; }
```
