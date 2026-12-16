# XisfComplex128 Struct

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `ValueType` → `XisfComplex128`

A complex number of two binary128 floating point values ([`XisfFloat128`](Eleris.XisfNet.XisfFloat128.md)), the `Complex128` type of XISF. Its layout, the real part then the imaginary part, is the one of the file.

```csharp
public readonly struct XisfComplex128 : IEquatable<XisfComplex128>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfComplex128(XisfFloat128, XisfFloat128)`](#eleris-xisfnet-xisfcomplex128-ctor-eleris-xisfnet-xisffloat128-eleris-xisfnet-xisffloat128) | A complex number of two binary128 floating point values ([`XisfFloat128`](Eleris.XisfNet.XisfFloat128.md)), the `Complex128` type of XISF. Its layout, the real part then the imaginary part, is the one of the file. |

## Properties

| Member | Description |
| --- | --- |
| [`Imaginary`](#eleris-xisfnet-xisfcomplex128-imaginary) | The imaginary part. |
| [`Real`](#eleris-xisfnet-xisfcomplex128-real) | The real part. |

## Methods

| Member | Description |
| --- | --- |
| [`ToString()`](#eleris-xisfnet-xisfcomplex128-tostring) | The number in the form of XISF, `(real,imaginary)`. |

## Operators

| Member | Description |
| --- | --- |
| [`static explicit operator Complex(XisfComplex128)`](#eleris-xisfnet-xisfcomplex128-op-explicit-eleris-xisfnet-xisfcomplex128-system-numerics-complex) | The [`Complex`](https://learn.microsoft.com/dotnet/api/system.numerics.complex) nearest to the number: each part rounded to the nearest [`Double`](https://learn.microsoft.com/dotnet/api/system.double). |
| [`static implicit operator XisfComplex128(Complex)`](#eleris-xisfnet-xisfcomplex128-op-implicit-system-numerics-complex-eleris-xisfnet-xisfcomplex128) | The complex number of a [`Complex`](https://learn.microsoft.com/dotnet/api/system.numerics.complex), exactly. |

## Constructor details

<a id="eleris-xisfnet-xisfcomplex128-ctor-eleris-xisfnet-xisffloat128-eleris-xisfnet-xisffloat128"></a>
### `XisfComplex128(XisfFloat128, XisfFloat128)`

A complex number of two binary128 floating point values ([`XisfFloat128`](Eleris.XisfNet.XisfFloat128.md)), the `Complex128` type of XISF. Its layout, the real part then the imaginary part, is the one of the file.

```csharp
public XisfComplex128(XisfFloat128 Real, XisfFloat128 Imaginary)
```

**Parameters**

- `Real` — The real part.
- `Imaginary` — The imaginary part.

## Property details

<a id="eleris-xisfnet-xisfcomplex128-imaginary"></a>
### `Imaginary`

The imaginary part.

```csharp
public XisfFloat128 Imaginary { get; init; }
```

<a id="eleris-xisfnet-xisfcomplex128-real"></a>
### `Real`

The real part.

```csharp
public XisfFloat128 Real { get; init; }
```

## Method details

<a id="eleris-xisfnet-xisfcomplex128-tostring"></a>
### `ToString()`

The number in the form of XISF, `(real,imaginary)`.

```csharp
public override string ToString()
```

## Operator details

<a id="eleris-xisfnet-xisfcomplex128-op-explicit-eleris-xisfnet-xisfcomplex128-system-numerics-complex"></a>
### `static explicit operator Complex(XisfComplex128)` (explicit)

The [`Complex`](https://learn.microsoft.com/dotnet/api/system.numerics.complex) nearest to the number: each part rounded to the nearest [`Double`](https://learn.microsoft.com/dotnet/api/system.double).

```csharp
public static explicit operator Complex(XisfComplex128 value)
```

**Parameters**

- `value` — The value.

<a id="eleris-xisfnet-xisfcomplex128-op-implicit-system-numerics-complex-eleris-xisfnet-xisfcomplex128"></a>
### `static implicit operator XisfComplex128(Complex)` (implicit)

The complex number of a [`Complex`](https://learn.microsoft.com/dotnet/api/system.numerics.complex), exactly.

```csharp
public static implicit operator XisfComplex128(Complex value)
```

**Parameters**

- `value` — The value.
