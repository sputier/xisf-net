# XisfPropertyType Enum

**Namespace:** `Eleris.XisfNet`

The type of an XISF property, named as in the `type` attribute. Each type has one .NET type for its value: scalars are the .NET numbers (`Int8` is [`SByte`](https://learn.microsoft.com/dotnet/api/system.sbyte), `UInt8`[`Byte`](https://learn.microsoft.com/dotnet/api/system.byte), ..., `Float64`[`Double`](https://learn.microsoft.com/dotnet/api/system.double)), `Complex32` is [`XisfComplex32`](Eleris.XisfNet.XisfComplex32.md), `Complex64`[`Complex`](https://learn.microsoft.com/dotnet/api/system.numerics.complex), `String`[`String`](https://learn.microsoft.com/dotnet/api/system.string), `TimePoint`[`DateTimeOffset`](https://learn.microsoft.com/dotnet/api/system.datetimeoffset), vectors are one-dimensional arrays (`F64Vector` is `double[]`) and matrices two-dimensional arrays (`F64Matrix` is `double[,]`, rows first). The 128-bit types are [`Int128`](https://learn.microsoft.com/dotnet/api/system.int128), [`UInt128`](https://learn.microsoft.com/dotnet/api/system.uint128), [`XisfFloat128`](Eleris.XisfNet.XisfFloat128.md) and [`XisfComplex128`](Eleris.XisfNet.XisfComplex128.md); a `Table` is an [`XisfTable`](Eleris.XisfNet.XisfTable.md).

```csharp
public enum XisfPropertyType : int
```

## Members

| Name | Value | Description |
| --- | ---: | --- |
| <a id="eleris-xisfnet-xisfpropertytype-unknown"></a>`Unknown` | 0 | A type that this version of the library does not know. |
| <a id="eleris-xisfnet-xisfpropertytype-boolean"></a>`Boolean` | 1 | A [`Boolean`](https://learn.microsoft.com/dotnet/api/system.boolean). |
| <a id="eleris-xisfnet-xisfpropertytype-int8"></a>`Int8` | 2 | An [`SByte`](https://learn.microsoft.com/dotnet/api/system.sbyte). |
| <a id="eleris-xisfnet-xisfpropertytype-uint8"></a>`UInt8` | 3 | A [`Byte`](https://learn.microsoft.com/dotnet/api/system.byte). |
| <a id="eleris-xisfnet-xisfpropertytype-int16"></a>`Int16` | 4 | A [`Int16`](https://learn.microsoft.com/dotnet/api/system.int16). |
| <a id="eleris-xisfnet-xisfpropertytype-uint16"></a>`UInt16` | 5 | A [`UInt16`](https://learn.microsoft.com/dotnet/api/system.uint16). |
| <a id="eleris-xisfnet-xisfpropertytype-int32"></a>`Int32` | 6 | An [`Int32`](https://learn.microsoft.com/dotnet/api/system.int32). |
| <a id="eleris-xisfnet-xisfpropertytype-uint32"></a>`UInt32` | 7 | A [`UInt32`](https://learn.microsoft.com/dotnet/api/system.uint32). |
| <a id="eleris-xisfnet-xisfpropertytype-int64"></a>`Int64` | 8 | A [`Int64`](https://learn.microsoft.com/dotnet/api/system.int64). |
| <a id="eleris-xisfnet-xisfpropertytype-uint64"></a>`UInt64` | 9 | A [`UInt64`](https://learn.microsoft.com/dotnet/api/system.uint64). |
| <a id="eleris-xisfnet-xisfpropertytype-float32"></a>`Float32` | 10 | A [`Single`](https://learn.microsoft.com/dotnet/api/system.single). |
| <a id="eleris-xisfnet-xisfpropertytype-float64"></a>`Float64` | 11 | A [`Double`](https://learn.microsoft.com/dotnet/api/system.double). |
| <a id="eleris-xisfnet-xisfpropertytype-complex32"></a>`Complex32` | 12 | An [`XisfComplex32`](Eleris.XisfNet.XisfComplex32.md). |
| <a id="eleris-xisfnet-xisfpropertytype-complex64"></a>`Complex64` | 13 | A [`Complex`](https://learn.microsoft.com/dotnet/api/system.numerics.complex). |
| <a id="eleris-xisfnet-xisfpropertytype-string"></a>`String` | 14 | A [`String`](https://learn.microsoft.com/dotnet/api/system.string). |
| <a id="eleris-xisfnet-xisfpropertytype-timepoint"></a>`TimePoint` | 15 | A [`DateTimeOffset`](https://learn.microsoft.com/dotnet/api/system.datetimeoffset), written in ISO 8601. |
| <a id="eleris-xisfnet-xisfpropertytype-i8vector"></a>`I8Vector` | 16 | An `sbyte[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-ui8vector"></a>`UI8Vector` | 17 | A `byte[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-i16vector"></a>`I16Vector` | 18 | A `short[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-ui16vector"></a>`UI16Vector` | 19 | A `ushort[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-i32vector"></a>`I32Vector` | 20 | An `int[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-ui32vector"></a>`UI32Vector` | 21 | A `uint[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-i64vector"></a>`I64Vector` | 22 | A `long[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-ui64vector"></a>`UI64Vector` | 23 | A `ulong[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-f32vector"></a>`F32Vector` | 24 | A `float[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-f64vector"></a>`F64Vector` | 25 | A `double[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-c32vector"></a>`C32Vector` | 26 | An `XisfComplex32[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-c64vector"></a>`C64Vector` | 27 | A `Complex[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-i8matrix"></a>`I8Matrix` | 28 | An `sbyte[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-ui8matrix"></a>`UI8Matrix` | 29 | A `byte[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-i16matrix"></a>`I16Matrix` | 30 | A `short[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-ui16matrix"></a>`UI16Matrix` | 31 | A `ushort[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-i32matrix"></a>`I32Matrix` | 32 | An `int[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-ui32matrix"></a>`UI32Matrix` | 33 | A `uint[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-i64matrix"></a>`I64Matrix` | 34 | A `long[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-ui64matrix"></a>`UI64Matrix` | 35 | A `ulong[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-f32matrix"></a>`F32Matrix` | 36 | A `float[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-f64matrix"></a>`F64Matrix` | 37 | A `double[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-c32matrix"></a>`C32Matrix` | 38 | An `XisfComplex32[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-c64matrix"></a>`C64Matrix` | 39 | A `Complex[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-int128"></a>`Int128` | 40 | An [`Int128`](https://learn.microsoft.com/dotnet/api/system.int128) (optional in XISF 1.0, section 8.1). |
| <a id="eleris-xisfnet-xisfpropertytype-uint128"></a>`UInt128` | 41 | A [`UInt128`](https://learn.microsoft.com/dotnet/api/system.uint128) (optional in XISF 1.0, section 8.1). |
| <a id="eleris-xisfnet-xisfpropertytype-float128"></a>`Float128` | 42 | An [`XisfFloat128`](Eleris.XisfNet.XisfFloat128.md), IEEE 754 binary128 (optional in XISF 1.0, section 8.1; alternate name `Quad`). |
| <a id="eleris-xisfnet-xisfpropertytype-complex128"></a>`Complex128` | 43 | An [`XisfComplex128`](Eleris.XisfNet.XisfComplex128.md) (optional in XISF 1.0, section 8.4.4.2). |
| <a id="eleris-xisfnet-xisfpropertytype-i128vector"></a>`I128Vector` | 44 | An `Int128[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-ui128vector"></a>`UI128Vector` | 45 | A `UInt128[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-f128vector"></a>`F128Vector` | 46 | An `XisfFloat128[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-c128vector"></a>`C128Vector` | 47 | An `XisfComplex128[]`. |
| <a id="eleris-xisfnet-xisfpropertytype-i128matrix"></a>`I128Matrix` | 48 | An `Int128[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-ui128matrix"></a>`UI128Matrix` | 49 | A `UInt128[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-f128matrix"></a>`F128Matrix` | 50 | An `XisfFloat128[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-c128matrix"></a>`C128Matrix` | 51 | An `XisfComplex128[,]`. |
| <a id="eleris-xisfnet-xisfpropertytype-table"></a>`Table` | 52 | An [`XisfTable`](Eleris.XisfNet.XisfTable.md): a table of rows of typed cells, written as a `Table` element (sections 8.4.4.7, 11.2 and 11.3). |
