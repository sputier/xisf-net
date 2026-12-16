# XisfComplex32 Struct

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `ValueType` → `XisfComplex32`

A complex number of two 32-bit floating point values, the `Complex32` type of XISF. Its layout, the real part then the imaginary part, is the one of the file. `Complex64` is read as [`Complex`](https://learn.microsoft.com/dotnet/api/system.numerics.complex), which has the same layout with 64-bit values.

```csharp
public readonly struct XisfComplex32 : IEquatable<XisfComplex32>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfComplex32(float, float)`](#eleris-xisfnet-xisfcomplex32-ctor-system-single-system-single) | A complex number of two 32-bit floating point values, the `Complex32` type of XISF. Its layout, the real part then the imaginary part, is the one of the file. |

## Properties

| Member | Description |
| --- | --- |
| [`Imaginary`](#eleris-xisfnet-xisfcomplex32-imaginary) | The imaginary part. |
| [`Real`](#eleris-xisfnet-xisfcomplex32-real) | The real part. |

## Methods

| Member | Description |
| --- | --- |
| [`ToString()`](#eleris-xisfnet-xisfcomplex32-tostring) | The number in the form of XISF, `(real,imaginary)`. |

## Constructor details

<a id="eleris-xisfnet-xisfcomplex32-ctor-system-single-system-single"></a>
### `XisfComplex32(float, float)`

A complex number of two 32-bit floating point values, the `Complex32` type of XISF. Its layout, the real part then the imaginary part, is the one of the file. `Complex64` is read as [`Complex`](https://learn.microsoft.com/dotnet/api/system.numerics.complex), which has the same layout with 64-bit values.

```csharp
public XisfComplex32(float Real, float Imaginary)
```

**Parameters**

- `Real` — The real part.
- `Imaginary` — The imaginary part.

## Property details

<a id="eleris-xisfnet-xisfcomplex32-imaginary"></a>
### `Imaginary`

The imaginary part.

```csharp
public float Imaginary { get; init; }
```

<a id="eleris-xisfnet-xisfcomplex32-real"></a>
### `Real`

The real part.

```csharp
public float Real { get; init; }
```

## Method details

<a id="eleris-xisfnet-xisfcomplex32-tostring"></a>
### `ToString()`

The number in the form of XISF, `(real,imaginary)`.

```csharp
public override string ToString()
```
