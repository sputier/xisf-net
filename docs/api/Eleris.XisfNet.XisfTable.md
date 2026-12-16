# XisfTable Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfTable`

The value of a [`XisfPropertyType.Table`](Eleris.XisfNet.XisfPropertyType.md#eleris-xisfnet-xisfpropertytype-table) property (sections 8.4.4.7 and 11.3): rows of cells, each cell a value of the type of the field of its column (an [`Int32`](https://learn.microsoft.com/dotnet/api/system.int32) in an `Int32` column, a `double[]` in an `F64Vector` column...). A cell is set from a number of another type when it fits, as a property is. A table may have no rows; its structure is fixed when it is created. Arrays (vectors and matrices) are kept, not copied. A table is not safe for use by several threads at once while it changes.

```csharp
public sealed class XisfTable
```

**Example**

```csharp
var table = new XisfTable(new XisfTableStructure(
    new XisfTableField("number", XisfPropertyType.UInt8, "Messier Number"),
    new XisfTableField("name", XisfPropertyType.String, "Common Name"),
    new XisfTableField("distance", XisfPropertyType.Float32, "Distance", "float:fixed;precision:2;unit:kly")))
{ Caption = "The Messier Catalog" };
table.AddRow(1, "Crab Nebula", 6.5);
image.Properties.Set("MessierCatalog", table);
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfTable(XisfTableStructure)`](#eleris-xisfnet-xisftable-ctor-eleris-xisfnet-xisftablestructure) | Creates an empty table of a structure. |

## Properties

| Member | Description |
| --- | --- |
| [`Caption`](#eleris-xisfnet-xisftable-caption) | A title of the table for display (the `caption` attribute), or null. |
| [`ColumnCount`](#eleris-xisfnet-xisftable-columncount) | The number of columns: the number of fields of the structure. |
| [`RowCount`](#eleris-xisfnet-xisftable-rowcount) | The number of rows. |
| [`Structure`](#eleris-xisfnet-xisftable-structure) | The structure: the fields of the columns, in order. |
| [`this[int, int]`](#eleris-xisfnet-xisftable-item-system-int32-system-int32) | The cell at a row and a column. |
| [`this[int, string]`](#eleris-xisfnet-xisftable-item-system-int32-system-string) | The cell at a row, in the column of a field. |

## Methods

| Member | Description |
| --- | --- |
| [`AddRow(object[])`](#eleris-xisfnet-xisftable-addrow-system-object) | Adds a row at the end. |
| [`ClearRows()`](#eleris-xisfnet-xisftable-clearrows) | Removes every row. |
| [`GetRow(int)`](#eleris-xisfnet-xisftable-getrow-system-int32) | The cells of a row, in the order of the columns (a read-only view). |
| [`GetValue<T>(int, int)`](#eleris-xisfnet-xisftable-getvalue-1-system-int32-system-int32) | The cell at a row and a column as a `T`: the value itself, or a number converted to another number type when it fits (see [`XisfProperty.GetValue`](Eleris.XisfNet.XisfProperty.md#eleris-xisfnet-xisfproperty-getvalue-1)). |
| [`GetValue<T>(int, string)`](#eleris-xisfnet-xisftable-getvalue-1-system-int32-system-string) | The cell at a row, in the column of a field, as a `T` (see [`XisfTable.GetValue`](#eleris-xisfnet-xisftable-getvalue-1-system-int32-system-int32)). |
| [`InsertRow(int, object[])`](#eleris-xisfnet-xisftable-insertrow-system-int32-system-object) | Inserts a row before a row (or at the end, with an index of [`XisfTable.RowCount`](#eleris-xisfnet-xisftable-rowcount)). |
| [`RemoveRowAt(int)`](#eleris-xisfnet-xisftable-removerowat-system-int32) | Removes a row. |
| [`ToString()`](#eleris-xisfnet-xisftable-tostring) | A text for display: the caption, the number of rows and the fields. |

## Constructor details

<a id="eleris-xisfnet-xisftable-ctor-eleris-xisfnet-xisftablestructure"></a>
### `XisfTable(XisfTableStructure)`

Creates an empty table of a structure.

```csharp
public XisfTable(XisfTableStructure structure)
```

**Parameters**

- `structure` — The structure: the fields of the columns.

## Property details

<a id="eleris-xisfnet-xisftable-caption"></a>
### `Caption`

A title of the table for display (the `caption` attribute), or null.

```csharp
public string? Caption { get; set; }
```

<a id="eleris-xisfnet-xisftable-columncount"></a>
### `ColumnCount`

The number of columns: the number of fields of the structure.

```csharp
public int ColumnCount { get; }
```

<a id="eleris-xisfnet-xisftable-rowcount"></a>
### `RowCount`

The number of rows.

```csharp
public int RowCount { get; }
```

<a id="eleris-xisfnet-xisftable-structure"></a>
### `Structure`

The structure: the fields of the columns, in order.

```csharp
public XisfTableStructure Structure { get; }
```

<a id="eleris-xisfnet-xisftable-item-system-int32-system-int32"></a>
### `this[int, int]`

The cell at a row and a column. Setting it converts a number to the type of the column when it fits.

```csharp
public object this[int row, int column] { get; set; }
```

**Parameters**

- `row` — The zero-based index of the row.
- `column` — The zero-based index of the column.

**Exceptions**

- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — An index is out of range.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The value set does not fit the type of the column.

<a id="eleris-xisfnet-xisftable-item-system-int32-system-string"></a>
### `this[int, string]`

The cell at a row, in the column of a field. Setting it converts a number to the type of the column when it fits.

```csharp
public object this[int row, string field] { get; set; }
```

**Parameters**

- `row` — The zero-based index of the row.
- `field` — The identifier of the field of the column.

**Exceptions**

- [`KeyNotFoundException`](https://learn.microsoft.com/dotnet/api/system.collections.generic.keynotfoundexception) — No field has the identifier.

## Method details

<a id="eleris-xisfnet-xisftable-addrow-system-object"></a>
### `AddRow(object[])`

Adds a row at the end. Each cell is converted to the type of its column when it is a number that fits.

```csharp
public void AddRow(params object[] cells)
```

**Parameters**

- `cells` — One value per column, in order.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The number of cells is not the number of columns, or a cell does not fit its column.

<a id="eleris-xisfnet-xisftable-clearrows"></a>
### `ClearRows()`

Removes every row.

```csharp
public void ClearRows()
```

<a id="eleris-xisfnet-xisftable-getrow-system-int32"></a>
### `GetRow(int)`

The cells of a row, in the order of the columns (a read-only view).

```csharp
public IReadOnlyList<object> GetRow(int row)
```

**Parameters**

- `row` — The zero-based index of the row.

<a id="eleris-xisfnet-xisftable-getvalue-1-system-int32-system-int32"></a>
### `GetValue<T>(int, int)`

The cell at a row and a column as a `T`: the value itself, or a number converted to another number type when it fits (see [`XisfProperty.GetValue`](Eleris.XisfNet.XisfProperty.md#eleris-xisfnet-xisfproperty-getvalue-1)).

```csharp
public T? GetValue<T>(int row, int column)
```

**Type parameters**

- `T` — The type asked for.

**Parameters**

- `row` — The zero-based index of the row.
- `column` — The zero-based index of the column.

**Exceptions**

- [`InvalidCastException`](https://learn.microsoft.com/dotnet/api/system.invalidcastexception) — The value cannot be given as a `T`.

<a id="eleris-xisfnet-xisftable-getvalue-1-system-int32-system-string"></a>
### `GetValue<T>(int, string)`

The cell at a row, in the column of a field, as a `T` (see [`XisfTable.GetValue`](#eleris-xisfnet-xisftable-getvalue-1-system-int32-system-int32)).

```csharp
public T? GetValue<T>(int row, string field)
```

**Type parameters**

- `T` — The type asked for.

**Parameters**

- `row` — The zero-based index of the row.
- `field` — The identifier of the field of the column.

<a id="eleris-xisfnet-xisftable-insertrow-system-int32-system-object"></a>
### `InsertRow(int, object[])`

Inserts a row before a row (or at the end, with an index of [`XisfTable.RowCount`](#eleris-xisfnet-xisftable-rowcount)).

```csharp
public void InsertRow(int index, params object[] cells)
```

**Parameters**

- `index` — The zero-based index of the new row.
- `cells` — One value per column, in order.

<a id="eleris-xisfnet-xisftable-removerowat-system-int32"></a>
### `RemoveRowAt(int)`

Removes a row.

```csharp
public void RemoveRowAt(int index)
```

**Parameters**

- `index` — The zero-based index of the row.

<a id="eleris-xisfnet-xisftable-tostring"></a>
### `ToString()`

A text for display: the caption, the number of rows and the fields.

```csharp
public override string ToString()
```
