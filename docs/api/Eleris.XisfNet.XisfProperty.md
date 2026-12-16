# XisfProperty Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfProperty`

A property of XISF: an identifier, a typed value, and an optional comment and format. Properties are attached to the file (metadata and standalone properties) and to images. The value is fixed at creation; to change it, set a new property with the same identifier in its [`XisfPropertyCollection`](Eleris.XisfNet.XisfPropertyCollection.md).

```csharp
public sealed class XisfProperty
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfProperty(string, object, string, string)`](#eleris-xisfnet-xisfproperty-ctor-system-string-system-object-system-string-system-string) | Creates a property whose type follows from the .NET type of the value: [`Double`](https://learn.microsoft.com/dotnet/api/system.double) gives `Float64`, `float[]` gives `F32Vector`, [`DateTimeOffset`](https://learn.microsoft.com/dotnet/api/system.datetimeoffset) gives `TimePoint`, and so on (see [`XisfPropertyType`](Eleris.XisfNet.XisfPropertyType.md)). |
| [`XisfProperty(string, XisfPropertyType, object, string, string)`](#eleris-xisfnet-xisfproperty-ctor-system-string-eleris-xisfnet-xisfpropertytype-system-object-system-string-system-string) | Creates a property of a given type. |

## Properties

| Member | Description |
| --- | --- |
| [`Comment`](#eleris-xisfnet-xisfproperty-comment) | The comment, or null. |
| [`DataBlock`](#eleris-xisfnet-xisfproperty-datablock) | How the value was stored in the file it was read from, when it was in a data block; null otherwise. |
| [`Format`](#eleris-xisfnet-xisfproperty-format) | The format specifier (section 8.4.3), a hint for the display of the value, such as `float:fixed;precision:2;unit:m/s`, or null. |
| [`Id`](#eleris-xisfnet-xisfproperty-id) | The identifier, such as `Observation:Object:Name`. |
| [`Type`](#eleris-xisfnet-xisfproperty-type) | The type, or [`XisfPropertyType.Unknown`](Eleris.XisfNet.XisfPropertyType.md#eleris-xisfnet-xisfpropertytype-unknown) for a type that this version of the library does not know. |
| [`TypeName`](#eleris-xisfnet-xisfproperty-typename) | The name of the type, as in the `type` attribute; for an unknown type, the name read from the file. |
| [`Value`](#eleris-xisfnet-xisfproperty-value) | The value, of the .NET type of [`XisfProperty.Type`](#eleris-xisfnet-xisfproperty-type). |

## Methods

| Member | Description |
| --- | --- |
| [`GetValue<T>()`](#eleris-xisfnet-xisfproperty-getvalue-1) | The value as a `T`: the value itself when it is a `T`, or a number converted to another number type when it fits (a `UInt32` can be read as an [`Int32`](https://learn.microsoft.com/dotnet/api/system.int32) or a [`Double`](https://learn.microsoft.com/dotnet/api/system.double); a floating point value is never converted to an integer). |
| [`IsValidId(string)`](#eleris-xisfnet-xisfproperty-isvalidid-system-string) | Whether an identifier follows the rules of XISF: tokens separated by colons, each `[_a-zA-Z][_a-zA-Z0-9]*`. |
| [`ToString()`](#eleris-xisfnet-xisfproperty-tostring) | A text for display: the identifier, the type and the value. |

## Constructor details

<a id="eleris-xisfnet-xisfproperty-ctor-system-string-system-object-system-string-system-string"></a>
### `XisfProperty(string, object, string, string)`

Creates a property whose type follows from the .NET type of the value: [`Double`](https://learn.microsoft.com/dotnet/api/system.double) gives `Float64`, `float[]` gives `F32Vector`, [`DateTimeOffset`](https://learn.microsoft.com/dotnet/api/system.datetimeoffset) gives `TimePoint`, and so on (see [`XisfPropertyType`](Eleris.XisfNet.XisfPropertyType.md)). An identifier that XISF 1.0 reserves (`XISF:*` metadata, the astronomical properties such as `Instrument:ExposureTime`) gets the type of the specification, a number being converted when it fits (`-10.0` makes the `Float32` of `Instrument:Sensor:Temperature`).

```csharp
public XisfProperty(string id, object value, string? comment = null, string? format = null)
```

**Parameters**

- `id` — The identifier: tokens separated by colons, each a letter or underscore followed by letters, digits or underscores (`Observation:Object:Name`).
- `value` — The value. Arrays are kept, not copied.
- `comment` — An optional comment.
- `format` — An optional format, a hint for the display of the value.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The identifier is not valid, or no property type holds the value.

<a id="eleris-xisfnet-xisfproperty-ctor-system-string-eleris-xisfnet-xisfpropertytype-system-object-system-string-system-string"></a>
### `XisfProperty(string, XisfPropertyType, object, string, string)`

Creates a property of a given type. The value must be of the .NET type of `type`; a number is converted to the scalar type when it fits (the integer 4096 can make a `UInt16`).

```csharp
public XisfProperty(string id, XisfPropertyType type, object value, string? comment = null, string? format = null)
```

**Parameters**

- `id` — The identifier (see [`XisfProperty`](#eleris-xisfnet-xisfproperty-ctor-system-string-system-object-system-string-system-string)).
- `type` — The type; not [`XisfPropertyType.Unknown`](Eleris.XisfNet.XisfPropertyType.md#eleris-xisfnet-xisfpropertytype-unknown).
- `value` — The value.
- `comment` — An optional comment.
- `format` — An optional format, a hint for the display of the value.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The identifier is not valid, the value does not fit the type, the identifier is reserved by XISF 1.0 for another type, or the format is not a format specifier of section 8.4.3 (or is given to a `TimePoint`).

## Property details

<a id="eleris-xisfnet-xisfproperty-comment"></a>
### `Comment`

The comment, or null.

```csharp
public string? Comment { get; set; }
```

<a id="eleris-xisfnet-xisfproperty-datablock"></a>
### `DataBlock`

How the value was stored in the file it was read from, when it was in a data block; null otherwise.

```csharp
public XisfDataBlock? DataBlock { get; }
```

<a id="eleris-xisfnet-xisfproperty-format"></a>
### `Format`

The format specifier (section 8.4.3), a hint for the display of the value, such as `float:fixed;precision:2;unit:m/s`, or null. The library keeps it as text and does not apply it. A format read from a file is kept as written; a save refuses one that is not a format specifier, or a format on a `TimePoint` (section 8.4.3.1).

```csharp
public string? Format { get; set; }
```

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The value set is not a format specifier of section 8.4.3, or the property is a `TimePoint`.

<a id="eleris-xisfnet-xisfproperty-id"></a>
### `Id`

The identifier, such as `Observation:Object:Name`.

```csharp
public string Id { get; }
```

<a id="eleris-xisfnet-xisfproperty-type"></a>
### `Type`

The type, or [`XisfPropertyType.Unknown`](Eleris.XisfNet.XisfPropertyType.md#eleris-xisfnet-xisfpropertytype-unknown) for a type that this version of the library does not know.

```csharp
public XisfPropertyType Type { get; }
```

<a id="eleris-xisfnet-xisfproperty-typename"></a>
### `TypeName`

The name of the type, as in the `type` attribute; for an unknown type, the name read from the file.

```csharp
public string TypeName { get; }
```

<a id="eleris-xisfnet-xisfproperty-value"></a>
### `Value`

The value, of the .NET type of [`XisfProperty.Type`](#eleris-xisfnet-xisfproperty-type). For an unknown type, the bytes of its data block (`byte[]`) when it has one, its text otherwise.

```csharp
public object Value { get; }
```

## Method details

<a id="eleris-xisfnet-xisfproperty-getvalue-1"></a>
### `GetValue<T>()`

The value as a `T`: the value itself when it is a `T`, or a number converted to another number type when it fits (a `UInt32` can be read as an [`Int32`](https://learn.microsoft.com/dotnet/api/system.int32) or a [`Double`](https://learn.microsoft.com/dotnet/api/system.double); a floating point value is never converted to an integer).

```csharp
public T? GetValue<T>()
```

**Type parameters**

- `T` — The type asked for.

**Exceptions**

- [`InvalidCastException`](https://learn.microsoft.com/dotnet/api/system.invalidcastexception) — The value cannot be given as a `T`.

<a id="eleris-xisfnet-xisfproperty-isvalidid-system-string"></a>
### `IsValidId(string)`

Whether an identifier follows the rules of XISF: tokens separated by colons, each `[_a-zA-Z][_a-zA-Z0-9]*`.

```csharp
public static bool IsValidId(string id)
```

**Parameters**

- `id` — The identifier; null is not valid.

<a id="eleris-xisfnet-xisfproperty-tostring"></a>
### `ToString()`

A text for display: the identifier, the type and the value.

```csharp
public override string ToString()
```
