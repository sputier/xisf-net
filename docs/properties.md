# Properties

A property of XISF is an identifier, a typed value, and an optional comment and format. Properties are attached to the file (`XisfFile.Properties`), to its metadata (`XisfFile.Metadata`) and to each image (`XisfImage.Properties`). The three are `XisfPropertyCollection`s.

## Read and set values

<!-- example: props-read-set -->
```csharp
XisfPropertyCollection properties = file.Images[0].Properties;

string target = properties.GetValue<string>("Observation:Object:Name");
DateTimeOffset start = properties.GetValue<DateTimeOffset>("Observation:Time:Start");
double[] sigmas = properties.GetValue<double[]>("PCL:Noise:Sigmas");
long binning = properties.GetValue<long>("Instrument:Camera:XBinning");   // an Int32 read as a long: numbers convert when they fit

if (properties.TryGetValue("Instrument:Filter:Name", out string? filter))
    Console.WriteLine(filter);

// Set replaces the property of the same identifier in place, or adds it at the end. The type follows from the .NET type.
properties.Set("Observation:Object:Name", "M42")
          .Set("Instrument:Sensor:Temperature", -10.0, "degrees Celsius")   // a reserved identifier: Float32, as XISF defines it
          .Set("Processing:Weights", new float[] { 0.8f, 1.0f, 1.2f });

// An explicit type, with a format for display.
properties.Set(new XisfProperty("Processing:Rejected", XisfPropertyType.UInt16, 120, comment: "pixels", format: "width:6"));
```
<!-- /example -->

`GetValue` throws a `KeyNotFoundException` when no property has the identifier, and an `InvalidCastException` when the value cannot be given in the type asked for. A floating point value is never converted to an integer. `Find` returns the `XisfProperty` itself, with its `Type`, `TypeName`, `Value`, `Comment`, `Format` and, when the value was in a data block, its `DataBlock`. A file may hold the same identifier twice: both are kept, and `GetValue`, `TryGetValue` and `Set` act on the first. Section 8.4.1 makes an identifier unique for its object, so a save refuses the collection until one of them is removed, and refuses an identifier read from a file that breaks the rule (`InvalidOperationException` naming the section). A string with the character U+0000, which section 8.4.4.3 excludes, is refused the same way.

Identifiers are tokens separated by colons, each a letter or an underscore followed by letters, digits or underscores (`Observation:Object:Name`). A property created by the program must follow the rule (`XisfProperty.IsValidId`); one read from a file is accepted as it is.

XISF 1.0 reserves identifiers, with their types: the `XISF:` metadata properties (section 11.4) and the astronomical properties of the `Observer`, `Organization`, `Observation`, `Instrument`, `Image` and `Processing` namespaces (section 11.5.3), such as `Instrument:ExposureTime` (`Float32`) or `Observation:Time:Start` (`TimePoint`), and the `AstrometricSolution` properties of section 11.5.3.7, such as `AstrometricSolution:LinearTransformationMatrix` (`F64Matrix`) or `AstrometricSolution:DistortionModel:ImageToProjection:Order` (`Int32`). A property created with one of them gets the type of the specification, the value converted when it fits; an explicit other type throws an `ArgumentException`. A property read from a file keeps the type it was written with. An astrometric solution is stored as its properties: the library does not evaluate it, nor check that its layers are complete.

The `format` attribute is a property format specifier of section 8.4.3 (tokens such as `width:8;align:center`), kept as text: the library does not format values with it, since section 11.1 leaves that to decoders "claiming support for property format specifiers", which display values. It checks the syntax: tokens `width`, `fill`, `align`, `sign`, `precision`, `float`, `bool`, `base` and `unit` separated by semicolons, each with a value of its kind, white space ignored; a `TimePoint` has no format (section 8.4.3.1). Setting another format throws an `ArgumentException`, and a save refuses one read from a file with an `InvalidOperationException`.

## Types

| Type | .NET value | Stored as |
| --- | --- | --- |
| `Boolean` | `bool` | `value="true"` (`1`, `0`, `true` and `false` are read) |
| `Int8`, `UInt8`, `Int16`, `UInt16`, `Int32`, `UInt32`, `Int64`, `UInt64` | `sbyte` ... `ulong` | `value` attribute, in decimal; decimal with a sign, hexadecimal (`0xff39`), octal (`0o17`) and binary (`0b101`) are read |
| `Float32`, `Float64` | `float`, `double` | `value` attribute, shortest text that reads back the same; `NaN`, `+Inf`, `-Inf` as section 8.3.3 recommends (`nan`, `inf`, `-inf` are read too) |
| `Complex32`, `Complex64` | `XisfComplex32`, `System.Numerics.Complex` | `value="(real,imaginary)"` |
| `String` | `string` | The text of the element; a string with characters that XML cannot hold (control characters) is written in a data block, in UTF-8. A `value` attribute, which some writers use, is read when the element has no text |
| `TimePoint` | `DateTimeOffset` | ISO 8601, with its fraction of second and its offset (`Z` for UTC) |
| `I8Vector` ... `UI64Vector`, `F32Vector`, `F64Vector`, `C32Vector`, `C64Vector` | `sbyte[]` ... `Complex[]` | `length` attribute and a data block |
| `I8Matrix` ... `C64Matrix` | `sbyte[,]` ... `Complex[,]`, rows first | `rows` and `columns` attributes and a data block |
| `Int128`, `UInt128` | `Int128`, `UInt128` | `value` attribute, in decimal; the other integer forms are read |
| `Float128` | `XisfFloat128` | `value` attribute, shortest text that reads back the same (at most 36 digits) |
| `Complex128` | `XisfComplex128` | `value="(real,imaginary)"` |
| `I128Vector` ... `C128Vector`, `I128Matrix` ... `C128Matrix` | `Int128[]` ... `XisfComplex128[,]` | as the other vectors and matrices |
| `Table` | `XisfTable` | a `Table` element; see [Tables](tables.md) |

The data block of a vector or a matrix can be inline, embedded or attached, in either byte order; it is written inline when it is small (`MaxInlineBlockSize`), attached otherwise. The values of properties are read when the file is opened, within `MaxBlockSize` each.

The alternate names of XISF 1.0 are read: `Byte`, `Short`, `UShort`, `Int`, `UInt`, `Float`, `Double`, `Complex` for scalars, `ByteArray`, `IVector`, `UIVector`, `Vector` for vectors, `ByteMatrix`, `IMatrix`, `UIMatrix`, `Matrix` for matrices, and `Quad` for `Float128`. The property has the canonical `Type` (`ByteArray` is `UI8Vector`), and keeps the name read in `TypeName`, with which it is written back.

A property of a type that this version does not know (a type of a later version of XISF, or of another program) is read with the type `Unknown`, its name in `TypeName`, and its raw value: the bytes of its data block, or its text. It is written back as it was read.

## 128-bit types

The 128-bit types are optional in XISF 1.0 (sections 8.1 and 8.4.4); the library reads and writes them all. `Int128` and `UInt128` are the .NET types. .NET has no quadruple precision number: a `Float128` value is an `XisfFloat128`, which holds the 16 bytes of the IEEE 754 binary128 number exactly as stored, so a value read from a file is written back bit for bit. It does no arithmetic; it converts:

<!-- example: props-float128 -->
```csharp
XisfFloat128 quad = XisfFloat128.Parse("3.14159265358979323846264338327950288");   // rounded to nearest, ties to even
double d = quad.ToDouble();          // rounded to the nearest double
decimal m = quad.ToDecimal();        // rounded to 28 decimal places; OverflowException beyond the range of decimal
XisfFloat128 exact = 0.1;            // every double converts exactly; (XisfFloat128)someLong too, (XisfFloat128)someInt128 rounded
string text = quad.ToString();       // "3.1415926535897932384626433832795028": the fewest digits that read back the same
UInt128 bits = quad.Bits;            // or GetBytes() / FromBytes(), little-endian

properties.Set("Lab:Constant", quad).Set("Lab:Counter", (Int128)1 << 100);
double value = properties.GetValue<double>("Lab:Constant");   // numbers convert when they fit, as for the other types
```
<!-- /example -->

Two `XisfFloat128` are equal when their bits are: a NaN equals the same NaN, and `+0` differs from `-0`. An `XisfComplex128` is a pair of them, real part first; it converts from `System.Numerics.Complex` exactly, and to it by rounding each part.

## Metadata

The `Metadata` element describes the file. A save sets `XISF:CreationTime`, `XISF:CreatorApplication`, `XISF:CreatorModule`, `XISF:CreatorOS`, `XISF:BlockAlignmentSize` and `XISF:MaxInlineBlockSize` (see [Saving](files.md#saving)); set the others yourself:

<!-- example: props-metadata -->
```csharp
file.Metadata.Set("XISF:Title", "The Orion Nebula")
             .Set("XISF:Authors", "A. Astronomer")
             .Set("XISF:Copyright", "CC BY 4.0");
```
<!-- /example -->
