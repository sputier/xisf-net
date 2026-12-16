# XisfTableField Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfTableField`

A field of the structure of a table (section 8.4.4.7, the `Field` element of section 11.2): the identifier and the type of a column, with an optional header (the title of the column) and an optional format specifier for the display of its cells.

```csharp
public sealed class XisfTableField
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfTableField(string, XisfPropertyType, string, string)`](#eleris-xisfnet-xisftablefield-ctor-system-string-eleris-xisfnet-xisfpropertytype-system-string-system-string) | Creates a field. |

## Properties

| Member | Description |
| --- | --- |
| [`Format`](#eleris-xisfnet-xisftablefield-format) | The format specifier of the cells of the column (section 8.4.3), as text, or null. |
| [`Header`](#eleris-xisfnet-xisftablefield-header) | The title of the column, or null. |
| [`Id`](#eleris-xisfnet-xisftablefield-id) | The identifier of the field, unique in its structure. |
| [`Type`](#eleris-xisfnet-xisftablefield-type) | The type of the cells of the column. |
| [`TypeName`](#eleris-xisfnet-xisftablefield-typename) | The name of the type as in the `type` attribute: the name read from the file (an alternate name is kept), or the name of [`XisfTableField.Type`](#eleris-xisfnet-xisftablefield-type). |

## Methods

| Member | Description |
| --- | --- |
| [`ToString()`](#eleris-xisfnet-xisftablefield-tostring) | A text for display: the identifier and the type. |

## Constructor details

<a id="eleris-xisfnet-xisftablefield-ctor-system-string-eleris-xisfnet-xisfpropertytype-system-string-system-string"></a>
### `XisfTableField(string, XisfPropertyType, string, string)`

Creates a field.

```csharp
public XisfTableField(string id, XisfPropertyType type, string? header = null, string? format = null)
```

**Parameters**

- `id` — The identifier: a property identifier (tokens separated by colons, see [`XisfProperty.IsValidId`](Eleris.XisfNet.XisfProperty.md#eleris-xisfnet-xisfproperty-isvalidid-system-string)).
- `type` — The type of the cells of the column; any known type except [`XisfPropertyType.Table`](Eleris.XisfNet.XisfPropertyType.md#eleris-xisfnet-xisfpropertytype-table) (tables cannot be nested).
- `header` — An optional title of the column.
- `format` — An optional property format specifier (section 8.4.3), kept as text.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The identifier is not valid, the type is [`XisfPropertyType.Unknown`](Eleris.XisfNet.XisfPropertyType.md#eleris-xisfnet-xisfpropertytype-unknown) or [`XisfPropertyType.Table`](Eleris.XisfNet.XisfPropertyType.md#eleris-xisfnet-xisfpropertytype-table), or the format is not a format specifier of section 8.4.3 (or is given to a `TimePoint`).

## Property details

<a id="eleris-xisfnet-xisftablefield-format"></a>
### `Format`

The format specifier of the cells of the column (section 8.4.3), as text, or null.

```csharp
public string? Format { get; }
```

<a id="eleris-xisfnet-xisftablefield-header"></a>
### `Header`

The title of the column, or null.

```csharp
public string? Header { get; }
```

<a id="eleris-xisfnet-xisftablefield-id"></a>
### `Id`

The identifier of the field, unique in its structure.

```csharp
public string Id { get; }
```

<a id="eleris-xisfnet-xisftablefield-type"></a>
### `Type`

The type of the cells of the column.

```csharp
public XisfPropertyType Type { get; }
```

<a id="eleris-xisfnet-xisftablefield-typename"></a>
### `TypeName`

The name of the type as in the `type` attribute: the name read from the file (an alternate name is kept), or the name of [`XisfTableField.Type`](#eleris-xisfnet-xisftablefield-type).

```csharp
public string TypeName { get; }
```

## Method details

<a id="eleris-xisfnet-xisftablefield-tostring"></a>
### `ToString()`

A text for display: the identifier and the type.

```csharp
public override string ToString()
```
