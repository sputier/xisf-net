# Tables

A table property (sections 8.4.4.7, 11.2 and 11.3 of XISF 1.0) is a property whose value is a table: rows of cells, each column typed by a field of the table's structure. Its type is `XisfPropertyType.Table`, its value an `XisfTable`. It lives in the same collections as the other properties: an image's (`XisfImage.Properties`), or the file's standalone properties (`XisfFile.Properties`). XISF does not allow tables in the `Metadata` element.

## Create a table

<!-- example: tables-create -->
```csharp
var structure = new XisfTableStructure(
    new XisfTableField("number", XisfPropertyType.UInt8, header: "Messier Number"),
    new XisfTableField("name", XisfPropertyType.String, header: "Common Name"),
    new XisfTableField("distance", XisfPropertyType.Float32, header: "Distance", format: "float:fixed;precision:2;unit:kly"),
    new XisfTableField("profile", XisfPropertyType.F64Vector));

var table = new XisfTable(structure) { Caption = "The Messier Catalog" };
table.AddRow(1, "Crab Nebula", 6.5, new double[] { 0.1, 0.4, 0.2 });
table.AddRow(2, "", 37.5, new double[0]);

image.Properties.Set("MessierCatalog", table);
```
<!-- /example -->

A field has an identifier (a property identifier, unique in the structure), a type (any type except `Table`: tables cannot be nested), and optionally a header (a column title) and a format specifier (kept as text and checked, as for properties). A structure has at least one field and cannot be changed once it is created.

Each cell must be a value of the type of its column. A number of another type is converted when it fits (`1` makes the `UInt8` of the first column, `6.5` the `Float32` of the third); anything else throws an `ArgumentException`, as a property does.

## Read a table

<!-- example: tables-read -->
```csharp
XisfTable catalog = file.Images[0].Properties.GetValue<XisfTable>("MessierCatalog");
for (int row = 0; row < catalog.RowCount; row++)
{
    string name = catalog.GetValue<string>(row, "name");
    double distance = catalog.GetValue<double>(row, "distance");   // a Float32 read as a double
    Console.WriteLine($"M{catalog[row, 0]} {name}: {distance} kly");
}
```
<!-- /example -->

`table[row, column]` and `table[row, "field"]` get and set a cell; `GetValue<T>` converts numbers as `XisfProperty.GetValue<T>` does. `GetRow` gives a read-only view of a row; `InsertRow`, `RemoveRowAt` and `ClearRows` change the rows. `Structure` gives the fields, with `IndexOf` to find a column by its identifier. An empty table has zero rows.

## How a table is written

```xml
<Table id="MessierCatalog" caption="The Messier Catalog" rows="2" columns="4">
  <Structure>
    <Field id="number" type="UInt8" header="Messier Number" />
    ...
  </Structure>
  <Row><Cell value="1" /><Cell>Crab Nebula</Cell><Cell value="6.5" /><Cell length="3" location="inline:base64">...</Cell></Row>
  ...
</Table>
```

- The structure is written in the table, before the rows, as section 11.3 recommends; `rows` and `columns` are always written.
- A cell is written as a property of its type would be: scalars, complex numbers and time points in a `value` attribute, strings as text (in a UTF-8 data block when XML cannot hold them), vectors and matrices with `length` or `rows` and `columns` and a data block. The blocks of cells follow the options of the save: inline when small, attached otherwise, compressed and with checksums when asked.
- The comment of the property is the `comment` attribute of the table. A table has no `format` attribute: saving a table property with a `Format` throws an `InvalidOperationException`, as does a table in the metadata.

## How a table is read

- The structure is a `Structure` child of the table, or a `Reference` to a `Structure` element of the root with a `uid` (section 11.2). The root element is kept among the unknown elements of the file; a save writes the structure into each table.
- A table that is the target of a `Reference` from an image is read in the image, as a referenced property is.
- `rows` and `columns`, when present, must match the rows and the fields. Each row must have one cell per field, and nothing but cells. Field identifiers must be unique; a field of type `Table` is refused. These errors throw an `XisfException` that names the table, the row and the cell.
- A field type name is read with its alternate names (`ByteArray` is `UI8Vector`); `XisfTableField.TypeName` keeps the name read, and a save writes it back.
- A table with a field of a type that this version does not know is not interpreted: it is kept as an unknown element, with its blocks, and written back as it was.
- `XisfReadOptions.MaxTableCells` (256 Ki by default) bounds the cells of all the tables of a file, copies made by references included; the data blocks of cells count in `MaxTotalDecodedBytes`, as those of properties do.
