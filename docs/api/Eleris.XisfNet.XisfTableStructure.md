# XisfTableStructure Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfTableStructure`

The structure of a table (section 8.4.4.7, the `Structure` element of section 11.2): its fields, in the order of the columns. A structure has at least one field, and the identifiers of its fields are unique. It cannot be changed once created; tables can share it.

```csharp
public sealed class XisfTableStructure : IReadOnlyList<XisfTableField>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfTableStructure(IEnumerable<XisfTableField>)`](#eleris-xisfnet-xisftablestructure-ctor-system-collections-generic-ienumerable-eleris-xisfnet-xisftablefield) | Creates a structure of fields, in the order of the columns. |

## Properties

| Member | Description |
| --- | --- |
| [`Count`](#eleris-xisfnet-xisftablestructure-count) | The number of fields, which is the number of columns. |
| [`this[int]`](#eleris-xisfnet-xisftablestructure-item-system-int32) | The field of a column. |

## Methods

| Member | Description |
| --- | --- |
| [`GetEnumerator()`](#eleris-xisfnet-xisftablestructure-getenumerator) | Enumerates the fields, in the order of the columns. |
| [`IndexOf(string)`](#eleris-xisfnet-xisftablestructure-indexof-system-string) | The index of the field with an identifier, or -1. |

## Constructor details

<a id="eleris-xisfnet-xisftablestructure-ctor-system-collections-generic-ienumerable-eleris-xisfnet-xisftablefield"></a>
### `XisfTableStructure(IEnumerable<XisfTableField>)`

Creates a structure of fields, in the order of the columns.

```csharp
public XisfTableStructure(IEnumerable<XisfTableField> fields)
```

**Parameters**

- `fields` — The fields: at least one, with distinct identifiers.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — There is no field, a field is null, or two fields have the same identifier.

## Property details

<a id="eleris-xisfnet-xisftablestructure-count"></a>
### `Count`

The number of fields, which is the number of columns.

```csharp
public int Count { get; }
```

<a id="eleris-xisfnet-xisftablestructure-item-system-int32"></a>
### `this[int]`

The field of a column.

```csharp
public XisfTableField this[int index] { get; }
```

**Parameters**

- `index` — The zero-based index of the column.

## Method details

<a id="eleris-xisfnet-xisftablestructure-getenumerator"></a>
### `GetEnumerator()`

Enumerates the fields, in the order of the columns.

```csharp
public IEnumerator<XisfTableField> GetEnumerator()
```

<a id="eleris-xisfnet-xisftablestructure-indexof-system-string"></a>
### `IndexOf(string)`

The index of the field with an identifier, or -1.

```csharp
public int IndexOf(string id)
```

**Parameters**

- `id` — The identifier, compared exactly.
