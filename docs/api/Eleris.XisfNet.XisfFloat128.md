# XisfFloat128 Struct

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `ValueType` → `XisfFloat128`

A floating point number in the IEEE 754 binary128 format (quadruple precision: 1 sign bit, 15 exponent bits, 112 fraction bits), the `Float128` type of XISF (section 8.1). .NET has no such number: this structure holds its 16 bytes exactly as stored, so that a value read from a file is written back bit for bit, and converts it to and from [`Double`](https://learn.microsoft.com/dotnet/api/system.double), [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal) and text. No arithmetic is done on it. Two values are equal when their bits are (a NaN equals the same NaN; `+0` and `-0` differ).

```csharp
public readonly struct XisfFloat128 : IEquatable<XisfFloat128>
```

## Properties

| Member | Description |
| --- | --- |
| [`Bits`](#eleris-xisfnet-xisffloat128-bits) | The 128 bits of the number: bit 127 is the sign, bits 112 to 126 the biased exponent, bits 0 to 111 the fraction. |
| [`IsFinite`](#eleris-xisfnet-xisffloat128-isfinite) | Whether the number is neither a NaN nor an infinity. |
| [`IsInfinity`](#eleris-xisfnet-xisffloat128-isinfinity) | Whether the number is an infinity, positive or negative. |
| [`IsNaN`](#eleris-xisfnet-xisffloat128-isnan) | Whether the number is a NaN. |
| [`IsNegative`](#eleris-xisfnet-xisffloat128-isnegative) | Whether the sign bit is set (negative numbers, `-0`, `-Inf`, and NaNs of negative sign). |
| [`NaN`](#eleris-xisfnet-xisffloat128-nan) | Not a number (the quiet NaN of positive sign). |
| [`NegativeInfinity`](#eleris-xisfnet-xisffloat128-negativeinfinity) | Negative infinity. |
| [`PositiveInfinity`](#eleris-xisfnet-xisffloat128-positiveinfinity) | Positive infinity. |
| [`Zero`](#eleris-xisfnet-xisffloat128-zero) | Zero, with a positive sign. |

## Methods

| Member | Description |
| --- | --- |
| [`FromBits(UInt128)`](#eleris-xisfnet-xisffloat128-frombits-system-uint128) | The number of these bits (see [`XisfFloat128.Bits`](#eleris-xisfnet-xisffloat128-bits)). |
| [`FromBytes(ReadOnlySpan<byte>)`](#eleris-xisfnet-xisffloat128-frombytes-system-readonlyspan-system-byte) | The number of 16 bytes in little-endian order, the byte order of XISF by default. |
| [`FromDecimal(decimal)`](#eleris-xisfnet-xisffloat128-fromdecimal-system-decimal) | The binary128 number nearest to a [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal), ties to even (a decimal has up to 96 significant bits, so values such as 0.1 are rounded, as they are by any binary format). |
| [`FromDouble(double)`](#eleris-xisfnet-xisffloat128-fromdouble-system-double) | The binary128 number of a [`Double`](https://learn.microsoft.com/dotnet/api/system.double), exactly. |
| [`GetBytes()`](#eleris-xisfnet-xisffloat128-getbytes) | The 16 bytes of the number, in little-endian order. |
| [`Parse(string)`](#eleris-xisfnet-xisffloat128-parse-system-string) | Reads a number in the plain text form of section 8.3.3 (`-1.25e-3`, `NaN`, `+Inf`, `-Inf`; also `nan`, `inf`, `infinity`), white space around it ignored, rounded to the nearest binary128 number, ties to even. |
| [`ToDecimal()`](#eleris-xisfnet-xisffloat128-todecimal) | The [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal) nearest to the number, with at most 28 decimal places, without trailing zeros. |
| [`ToDouble()`](#eleris-xisfnet-xisffloat128-todouble) | The [`Double`](https://learn.microsoft.com/dotnet/api/system.double) nearest to the number, ties to even: exact when the number has at most 53 significant bits and is in the range of [`Double`](https://learn.microsoft.com/dotnet/api/system.double); a number too large becomes an infinity, one too small a zero. |
| [`ToSingle()`](#eleris-xisfnet-xisffloat128-tosingle) | The [`Single`](https://learn.microsoft.com/dotnet/api/system.single) nearest to the number, ties to even (rounded once, not through a [`Double`](https://learn.microsoft.com/dotnet/api/system.double)); a number too large becomes an infinity, one too small a zero. |
| [`ToString()`](#eleris-xisfnet-xisffloat128-tostring) | The number in the plain text form of XISF (section 8.3.3), invariant culture: a short decimal text that reads back the same number (the fewest significant digits that do when rounded to nearest, at most 36), `NaN`, `+Inf` or `-Inf`. |
| [`TryParse(string, XisfFloat128)`](#eleris-xisfnet-xisffloat128-tryparse-system-string-eleris-xisfnet-xisffloat128) | Reads a number as [`XisfFloat128.Parse`](#eleris-xisfnet-xisffloat128-parse-system-string) does; returns false when the text is not a number. |

## Operators

| Member | Description |
| --- | --- |
| [`static explicit operator XisfFloat128(Int128)`](#eleris-xisfnet-xisffloat128-op-explicit-system-int128-eleris-xisfnet-xisffloat128) | The binary128 number nearest to an [`Int128`](https://learn.microsoft.com/dotnet/api/system.int128), ties to even (exact up to 2^113 in magnitude). |
| [`static explicit operator XisfFloat128(UInt128)`](#eleris-xisfnet-xisffloat128-op-explicit-system-uint128-eleris-xisfnet-xisffloat128) | The binary128 number nearest to a [`UInt128`](https://learn.microsoft.com/dotnet/api/system.uint128), ties to even (exact up to 2^113). |
| [`static explicit operator XisfFloat128(decimal)`](#eleris-xisfnet-xisffloat128-op-explicit-system-decimal-eleris-xisfnet-xisffloat128) | The binary128 number nearest to a [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal), ties to even (see [`XisfFloat128.FromDecimal`](#eleris-xisfnet-xisffloat128-fromdecimal-system-decimal)). |
| [`static explicit operator XisfFloat128(long)`](#eleris-xisfnet-xisffloat128-op-explicit-system-int64-eleris-xisfnet-xisffloat128) | The binary128 number of a [`Int64`](https://learn.microsoft.com/dotnet/api/system.int64), exactly (an implicit conversion goes through [`Double`](https://learn.microsoft.com/dotnet/api/system.double), as in C#). |
| [`static explicit operator XisfFloat128(ulong)`](#eleris-xisfnet-xisffloat128-op-explicit-system-uint64-eleris-xisfnet-xisffloat128) | The binary128 number of a [`UInt64`](https://learn.microsoft.com/dotnet/api/system.uint64), exactly. |
| [`static explicit operator decimal(XisfFloat128)`](#eleris-xisfnet-xisffloat128-op-explicit-eleris-xisfnet-xisffloat128-system-decimal) | The [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal) nearest to the number (see [`XisfFloat128.ToDecimal`](#eleris-xisfnet-xisffloat128-todecimal)). |
| [`static explicit operator double(XisfFloat128)`](#eleris-xisfnet-xisffloat128-op-explicit-eleris-xisfnet-xisffloat128-system-double) | The [`Double`](https://learn.microsoft.com/dotnet/api/system.double) nearest to the number, ties to even (see [`XisfFloat128.ToDouble`](#eleris-xisfnet-xisffloat128-todouble)). |
| [`static implicit operator XisfFloat128(double)`](#eleris-xisfnet-xisffloat128-op-implicit-system-double-eleris-xisfnet-xisffloat128) | The binary128 number of a [`Double`](https://learn.microsoft.com/dotnet/api/system.double). |

## Property details

<a id="eleris-xisfnet-xisffloat128-bits"></a>
### `Bits`

The 128 bits of the number: bit 127 is the sign, bits 112 to 126 the biased exponent, bits 0 to 111 the fraction.

```csharp
public UInt128 Bits { get; }
```

<a id="eleris-xisfnet-xisffloat128-isfinite"></a>
### `IsFinite`

Whether the number is neither a NaN nor an infinity.

```csharp
public bool IsFinite { get; }
```

<a id="eleris-xisfnet-xisffloat128-isinfinity"></a>
### `IsInfinity`

Whether the number is an infinity, positive or negative.

```csharp
public bool IsInfinity { get; }
```

<a id="eleris-xisfnet-xisffloat128-isnan"></a>
### `IsNaN`

Whether the number is a NaN.

```csharp
public bool IsNaN { get; }
```

<a id="eleris-xisfnet-xisffloat128-isnegative"></a>
### `IsNegative`

Whether the sign bit is set (negative numbers, `-0`, `-Inf`, and NaNs of negative sign).

```csharp
public bool IsNegative { get; }
```

<a id="eleris-xisfnet-xisffloat128-nan"></a>
### `NaN`

Not a number (the quiet NaN of positive sign).

```csharp
public static XisfFloat128 NaN { get; }
```

<a id="eleris-xisfnet-xisffloat128-negativeinfinity"></a>
### `NegativeInfinity`

Negative infinity.

```csharp
public static XisfFloat128 NegativeInfinity { get; }
```

<a id="eleris-xisfnet-xisffloat128-positiveinfinity"></a>
### `PositiveInfinity`

Positive infinity.

```csharp
public static XisfFloat128 PositiveInfinity { get; }
```

<a id="eleris-xisfnet-xisffloat128-zero"></a>
### `Zero`

Zero, with a positive sign.

```csharp
public static XisfFloat128 Zero { get; }
```

## Method details

<a id="eleris-xisfnet-xisffloat128-frombits-system-uint128"></a>
### `FromBits(UInt128)`

The number of these bits (see [`XisfFloat128.Bits`](#eleris-xisfnet-xisffloat128-bits)).

```csharp
public static XisfFloat128 FromBits(UInt128 bits)
```

**Parameters**

- `bits` — The bits.

<a id="eleris-xisfnet-xisffloat128-frombytes-system-readonlyspan-system-byte"></a>
### `FromBytes(ReadOnlySpan<byte>)`

The number of 16 bytes in little-endian order, the byte order of XISF by default.

```csharp
public static XisfFloat128 FromBytes(ReadOnlySpan<byte> littleEndian)
```

**Parameters**

- `littleEndian` — Exactly 16 bytes.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The span does not hold 16 bytes.

<a id="eleris-xisfnet-xisffloat128-fromdecimal-system-decimal"></a>
### `FromDecimal(decimal)`

The binary128 number nearest to a [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal), ties to even (a decimal has up to 96 significant bits, so values such as 0.1 are rounded, as they are by any binary format).

```csharp
public static XisfFloat128 FromDecimal(decimal value)
```

**Parameters**

- `value` — The value.

<a id="eleris-xisfnet-xisffloat128-fromdouble-system-double"></a>
### `FromDouble(double)`

The binary128 number of a [`Double`](https://learn.microsoft.com/dotnet/api/system.double), exactly.

```csharp
public static XisfFloat128 FromDouble(double value)
```

**Parameters**

- `value` — The value.

<a id="eleris-xisfnet-xisffloat128-getbytes"></a>
### `GetBytes()`

The 16 bytes of the number, in little-endian order.

```csharp
public byte[] GetBytes()
```

<a id="eleris-xisfnet-xisffloat128-parse-system-string"></a>
### `Parse(string)`

Reads a number in the plain text form of section 8.3.3 (`-1.25e-3`, `NaN`, `+Inf`, `-Inf`; also `nan`, `inf`, `infinity`), white space around it ignored, rounded to the nearest binary128 number, ties to even.

```csharp
public static XisfFloat128 Parse(string text)
```

**Parameters**

- `text` — The text.

**Exceptions**

- [`FormatException`](https://learn.microsoft.com/dotnet/api/system.formatexception) — The text is not a number.

<a id="eleris-xisfnet-xisffloat128-todecimal"></a>
### `ToDecimal()`

The [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal) nearest to the number, with at most 28 decimal places, without trailing zeros. A [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal) holds 28 or 29 significant digits, a binary128 number about 34: the conversion is exact for numbers that a decimal can hold (integers up to 2^96, fractions such as 0.5 or 0.375), and rounded, ties to even, otherwise. A zero has no sign.

```csharp
public decimal ToDecimal()
```

**Exceptions**

- [`OverflowException`](https://learn.microsoft.com/dotnet/api/system.overflowexception) — The number is a NaN, an infinity, or larger in magnitude than [`Decimal.MaxValue`](https://learn.microsoft.com/dotnet/api/system.decimal).

<a id="eleris-xisfnet-xisffloat128-todouble"></a>
### `ToDouble()`

The [`Double`](https://learn.microsoft.com/dotnet/api/system.double) nearest to the number, ties to even: exact when the number has at most 53 significant bits and is in the range of [`Double`](https://learn.microsoft.com/dotnet/api/system.double); a number too large becomes an infinity, one too small a zero. A NaN stays a NaN, with its sign.

```csharp
public double ToDouble()
```

<a id="eleris-xisfnet-xisffloat128-tosingle"></a>
### `ToSingle()`

The [`Single`](https://learn.microsoft.com/dotnet/api/system.single) nearest to the number, ties to even (rounded once, not through a [`Double`](https://learn.microsoft.com/dotnet/api/system.double)); a number too large becomes an infinity, one too small a zero. A NaN stays a NaN, with its sign.

```csharp
public float ToSingle()
```

<a id="eleris-xisfnet-xisffloat128-tostring"></a>
### `ToString()`

The number in the plain text form of XISF (section 8.3.3), invariant culture: a short decimal text that reads back the same number (the fewest significant digits that do when rounded to nearest, at most 36), `NaN`, `+Inf` or `-Inf`. The payload and the sign of a NaN are not written.

```csharp
public override string ToString()
```

<a id="eleris-xisfnet-xisffloat128-tryparse-system-string-eleris-xisfnet-xisffloat128"></a>
### `TryParse(string, XisfFloat128)`

Reads a number as [`XisfFloat128.Parse`](#eleris-xisfnet-xisffloat128-parse-system-string) does; returns false when the text is not a number.

```csharp
public static bool TryParse(string? text, out XisfFloat128 value)
```

**Parameters**

- `text` — The text.
- `value` — The number, or zero.

## Operator details

<a id="eleris-xisfnet-xisffloat128-op-explicit-system-int128-eleris-xisfnet-xisffloat128"></a>
### `static explicit operator XisfFloat128(Int128)` (explicit)

The binary128 number nearest to an [`Int128`](https://learn.microsoft.com/dotnet/api/system.int128), ties to even (exact up to 2^113 in magnitude).

```csharp
public static explicit operator XisfFloat128(Int128 value)
```

**Parameters**

- `value` — The value.

<a id="eleris-xisfnet-xisffloat128-op-explicit-system-uint128-eleris-xisfnet-xisffloat128"></a>
### `static explicit operator XisfFloat128(UInt128)` (explicit)

The binary128 number nearest to a [`UInt128`](https://learn.microsoft.com/dotnet/api/system.uint128), ties to even (exact up to 2^113).

```csharp
public static explicit operator XisfFloat128(UInt128 value)
```

**Parameters**

- `value` — The value.

<a id="eleris-xisfnet-xisffloat128-op-explicit-system-decimal-eleris-xisfnet-xisffloat128"></a>
### `static explicit operator XisfFloat128(decimal)` (explicit)

The binary128 number nearest to a [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal), ties to even (see [`XisfFloat128.FromDecimal`](#eleris-xisfnet-xisffloat128-fromdecimal-system-decimal)).

```csharp
public static explicit operator XisfFloat128(decimal value)
```

**Parameters**

- `value` — The value.

<a id="eleris-xisfnet-xisffloat128-op-explicit-system-int64-eleris-xisfnet-xisffloat128"></a>
### `static explicit operator XisfFloat128(long)` (explicit)

The binary128 number of a [`Int64`](https://learn.microsoft.com/dotnet/api/system.int64), exactly (an implicit conversion goes through [`Double`](https://learn.microsoft.com/dotnet/api/system.double), as in C#).

```csharp
public static explicit operator XisfFloat128(long value)
```

**Parameters**

- `value` — The value.

<a id="eleris-xisfnet-xisffloat128-op-explicit-system-uint64-eleris-xisfnet-xisffloat128"></a>
### `static explicit operator XisfFloat128(ulong)` (explicit)

The binary128 number of a [`UInt64`](https://learn.microsoft.com/dotnet/api/system.uint64), exactly.

```csharp
public static explicit operator XisfFloat128(ulong value)
```

**Parameters**

- `value` — The value.

<a id="eleris-xisfnet-xisffloat128-op-explicit-eleris-xisfnet-xisffloat128-system-decimal"></a>
### `static explicit operator decimal(XisfFloat128)` (explicit)

The [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal) nearest to the number (see [`XisfFloat128.ToDecimal`](#eleris-xisfnet-xisffloat128-todecimal)).

```csharp
public static explicit operator decimal(XisfFloat128 value)
```

**Parameters**

- `value` — The value.

**Exceptions**

- [`OverflowException`](https://learn.microsoft.com/dotnet/api/system.overflowexception) — The number is not finite, or beyond the range of [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal).

<a id="eleris-xisfnet-xisffloat128-op-explicit-eleris-xisfnet-xisffloat128-system-double"></a>
### `static explicit operator double(XisfFloat128)` (explicit)

The [`Double`](https://learn.microsoft.com/dotnet/api/system.double) nearest to the number, ties to even (see [`XisfFloat128.ToDouble`](#eleris-xisfnet-xisffloat128-todouble)).

```csharp
public static explicit operator double(XisfFloat128 value)
```

**Parameters**

- `value` — The value.

<a id="eleris-xisfnet-xisffloat128-op-implicit-system-double-eleris-xisfnet-xisffloat128"></a>
### `static implicit operator XisfFloat128(double)` (implicit)

The binary128 number of a [`Double`](https://learn.microsoft.com/dotnet/api/system.double). Every [`Double`](https://learn.microsoft.com/dotnet/api/system.double) is exactly a binary128 number: the conversion is exact (a NaN keeps its sign and its payload).

```csharp
public static implicit operator XisfFloat128(double value)
```

**Parameters**

- `value` — The value.
