# XisfIccProfile Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfIccProfile`

An ICC color profile embedded in an image (an `ICCProfile` element). The bytes are kept as they are, not interpreted.

```csharp
public sealed class XisfIccProfile
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfIccProfile(ReadOnlySpan<byte>)`](#eleris-xisfnet-xisficcprofile-ctor-system-readonlyspan-system-byte) | Creates a profile from its bytes, which are copied. |

## Properties

| Member | Description |
| --- | --- |
| [`Data`](#eleris-xisfnet-xisficcprofile-data) | The bytes of the profile. |
| [`Length`](#eleris-xisfnet-xisficcprofile-length) | The number of bytes of the profile. |

## Methods

| Member | Description |
| --- | --- |
| [`ToArray()`](#eleris-xisfnet-xisficcprofile-toarray) | A copy of the bytes of the profile. |
| [`ToString()`](#eleris-xisfnet-xisficcprofile-tostring) | A text for display: the size of the profile. |

## Constructor details

<a id="eleris-xisfnet-xisficcprofile-ctor-system-readonlyspan-system-byte"></a>
### `XisfIccProfile(ReadOnlySpan<byte>)`

Creates a profile from its bytes, which are copied.

```csharp
public XisfIccProfile(ReadOnlySpan<byte> data)
```

**Parameters**

- `data` — The bytes of the profile, at least 1.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — There are no bytes.

## Property details

<a id="eleris-xisfnet-xisficcprofile-data"></a>
### `Data`

The bytes of the profile.

```csharp
public ReadOnlyMemory<byte> Data { get; }
```

<a id="eleris-xisfnet-xisficcprofile-length"></a>
### `Length`

The number of bytes of the profile.

```csharp
public int Length { get; }
```

## Method details

<a id="eleris-xisfnet-xisficcprofile-toarray"></a>
### `ToArray()`

A copy of the bytes of the profile.

```csharp
public byte[] ToArray()
```

<a id="eleris-xisfnet-xisficcprofile-tostring"></a>
### `ToString()`

A text for display: the size of the profile.

```csharp
public override string ToString()
```
