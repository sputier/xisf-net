# Properties

A property of XISF is an identifier, a typed value, and an optional comment and format. Properties are attached to the file (`XisfFile.Properties`), to its metadata (`XisfFile.Metadata`) and to each image (`XisfImage.Properties`). The three are `XisfPropertyCollection`s.

## Read and set values

```csharp
XisfPropertyCollection properties = file.Images[0].Properties;

string target = properties.Get<string>("Observation:Object:Name");
DateTimeOffset start = properties.Get<DateTimeOffset>("Observation:Time:Start");
double[] sigmas = properties.Get<double[]>("PCL:Noise:Sigmas");
long binning = properties.Get<long>("Instrument:Camera:XBinning");   // an Int32 read as a long: numbers convert when they fit

if (properties.TryGetValue("Instrument:Filter:Name", out string? filter))
    Console.WriteLine(filter);

// Set replaces the property of the same identifier in place, or adds it at the end. The type follows from the .NET type.
properties.Set("Observation:Object:Name", "M42")
          .Set("Instrument:Sensor:Temperature", -10.0, "degrees Celsius")   // a reserved identifier: Float32, as XISF defines it
          .Set("Processing:Weights", new float[] { 0.8f, 1.0f, 1.2f });

// An explicit type, with a format for display.
properties.Set(new XisfProperty("Processing:Rejected", XisfPropertyType.UInt16, 120, comment: "pixels", format: "width:6"));
```

`Get` throws a `KeyNotFoundException` when no property has the identifier, and an `InvalidCastException` when the value cannot be given in the type asked for. A floating point value is never converted to an integer. `Find` returns the `XisfProperty` itself, with its `Type`, `TypeName`, `Value`, `Comment`, `Format` and, when the value was in a data block, its `DataBlock`. A file may hold the same identifier twice: both are kept, and `Get` and `Set` act on the first.

Identifiers are tokens separated by colons, each a letter or an underscore followed by letters, digits or underscores (`Observation:Object:Name`). A property created by the program must follow the rule (`XisfProperty.IsValidId`); one read from a file is accepted as it is.

XISF 1.0 reserves identifiers, with their types: the `XISF:` metadata properties (section 11.4) and the astronomical properties of the `Observer`, `Organization`, `Observation`, `Instrument`, `Image` and `Processing` namespaces (section 11.5.3), such as `Instrument:ExposureTime` (`Float32`) or `Observation:Time:Start` (`TimePoint`). A property created with one of them gets the type of the specification, the value converted when it fits; an explicit other type throws an `ArgumentException`. A property read from a file keeps the type it was written with. The `AstrometricSolution` namespace (section 11.5.3.7) is kept as ordinary properties.

The `format` attribute is a property format specifier of section 8.4.3 (tokens such as `width:8;align:center`), kept as text: the library does not format values with it.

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

The data block of a vector or a matrix can be inline, embedded or attached, in either byte order; it is written inline when it is small (`MaxInlineBlockSize`), attached otherwise. The values of properties are read when the file is opened, within `MaxBlockSize` each.

The alternate names of XISF 1.0 are read: `Byte`, `Short`, `UShort`, `Int`, `UInt`, `Float`, `Double`, `Complex` for scalars, `ByteArray`, `IVector`, `UIVector`, `Vector` for vectors, `ByteMatrix`, `IMatrix`, `UIMatrix`, `Matrix` for matrices. The property has the canonical `Type` (`ByteArray` is `UI8Vector`), and keeps the name read in `TypeName`, with which it is written back.

A property of a type that this version does not know (the 128-bit types `Int128`, `Float128`...) is read with the type `Unknown`, its name in `TypeName`, and its raw value: the bytes of its data block, or its text. It is written back as it was read.

## Metadata

The `Metadata` element describes the file. A save sets `XISF:CreationTime`, `XISF:CreatorApplication`, `XISF:CreatorModule`, `XISF:CreatorOS`, `XISF:BlockAlignmentSize` and `XISF:MaxInlineBlockSize` (see [Saving](files.md#saving)); set the others yourself:

```csharp
file.Metadata.Set("XISF:Title", "The Orion Nebula")
             .Set("XISF:Authors", "A. Astronomer")
             .Set("XISF:Copyright", "CC BY 4.0");
```
