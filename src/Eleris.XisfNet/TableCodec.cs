using System.Globalization;
using System.Xml.Linq;
using Eleris.XisfNet.Blocks;

namespace Eleris.XisfNet;

/// <summary>Reads and writes <c>Table</c> elements and their <c>Structure</c> (sections 8.4.4.7, 11.2 and 11.3).</summary>
internal static class TableCodec
{
    /// <summary>
    /// Reads a table element: its structure, its rows and the cells that are in the header; the cells whose value is in a data block are
    /// added to <see cref="HeaderParse.Pending"/>, then the table, stored by <paramref name="store"/> once they are read. Returns false, having
    /// read nothing, when a field has a type that this version does not know: the table is then kept as an unknown element.
    /// </summary>
    /// <exception cref="XisfException">The table breaks a rule of the specification.</exception>
    public static bool TryParse(XElement element, string owner, HeaderParse parse, Action<XisfProperty> store)
    {
        string id = (string?)element.Attribute("id") ?? throw new XisfException($"{owner}: a Table element has no id attribute.");
        string context = $"{owner}, table '{id}'";

        if (element.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)))
            throw new XisfException($"{context}: the Table element holds text; it holds a Structure and Row elements (section 11.3).");
        var structures = new List<XElement>();
        var rows = new List<XElement>();
        foreach (var child in element.Elements())
        {
            if (XisfNames.Is(child, "Structure")) structures.Add(child);
            else if (XisfNames.Is(child, "Row")) rows.Add(child);
            else throw new XisfException($"{context}: the Table element holds a '{child.Name.LocalName}' element; a table holds one Structure (or a Reference to one) and Row elements (section 11.3).");
        }
        if (structures.Count == 0)
            throw new XisfException($"{context}: the table has no Structure element, nor a Reference to one (section 11.3).");
        if (structures.Count > 1)
            throw new XisfException($"{context}: the table has {structures.Count} Structure elements; it must have exactly one (section 11.3).");
        var structure = ParseStructure(structures[0], context);
        if (structure is null) return false;

        long? announcedRows = Count(element, "rows", context), announcedColumns = Count(element, "columns", context);
        if (announcedColumns is { } columns && columns != structure.Count)
            throw new XisfException($"{context}: the columns attribute says {columns}, but the structure has {structure.Count} fields.");
        if (announcedRows is { } rowCount && rowCount != rows.Count)
            throw new XisfException($"{context}: the rows attribute says {rowCount}, but the table has {rows.Count} Row elements.");

        var table = new XisfTable(structure) { Caption = (string?)element.Attribute("caption") };
        for (int i = 0; i < rows.Count; i++)
        {
            string rowContext = $"{context}, row {i}";
            var row = rows[i];
            if (row.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)))
                throw new XisfException($"{rowContext}: the Row element holds text; it holds only Cell elements (section 11.3).");
            var cells = row.Elements().ToList();
            foreach (var cell in cells)
                if (!XisfNames.Is(cell, "Cell"))
                    throw new XisfException($"{rowContext}: the Row element holds a '{cell.Name.LocalName}' element; it holds only Cell elements (section 11.3).");
            if (cells.Count != structure.Count)
                throw new XisfException($"{rowContext}: the row has {cells.Count} cells, but the structure has {structure.Count} fields.");
            parse.Budget.CountCells(cells.Count, parse.Options.MaxTableCells, rowContext);

            var values = new object[cells.Count];
            for (int j = 0; j < cells.Count; j++)
            {
                var field = structure[j];
                var cell = cells[j];
                string cellContext = $"{rowContext}, cell '{field.Id}'";
                var block = parse.ParseBlock(cell, cellContext, mayBeExternal: true);
                if (block is null)
                {
                    values[j] = PropertyCodec.Value(cell, field.Type, null, null, cellContext);
                    continue;
                }
                parse.AddIfAttached(block);
                int column = j;
                parse.Pending.Add(new PropertyCodec.Pending(block, bytes => values[column] = PropertyCodec.Value(cell, field.Type, block, bytes, cellContext)));
            }
            table.AddRowRaw(values);
        }

        var property = new XisfProperty(id, XisfPropertyType.Table, "Table", table, (string?)element.Attribute("comment"), null, null, null);
        parse.Pending.Add(new PropertyCodec.Pending(null, _ => store(property)));
        return true;
    }

    /// <summary>The structure of a table, or null when a field has a type that this version does not know.</summary>
    private static XisfTableStructure? ParseStructure(XElement element, string context)
    {
        if (element.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)))
            throw new XisfException($"{context}: the Structure element holds text; it holds only Field elements (section 11.2).");
        var fields = new List<XisfTableField>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        bool unknown = false;
        foreach (var child in element.Elements())
        {
            if (!XisfNames.Is(child, "Field"))
                throw new XisfException($"{context}: the Structure element holds a '{child.Name.LocalName}' element; it holds only Field elements (section 11.2).");
            string id = (string?)child.Attribute("id") ?? throw new XisfException($"{context}: field {fields.Count} has no id attribute.");
            string fieldContext = $"{context}, field '{id}'";
            string typeName = (string?)child.Attribute("type") ?? throw new XisfException($"{fieldContext}: the type attribute is missing.");
            if (!ids.Add(id))
                throw new XisfException($"{context}: two fields have the identifier '{id}'; field identifiers are unique in a table (section 8.4.4.7).");
            var type = PropertyTypes.FromName(typeName.Trim());
            if (type == XisfPropertyType.Table)
                throw new XisfException($"{fieldContext}: a field cannot be of type Table; tables cannot be nested (section 8.4.4.7).");
            if (type == XisfPropertyType.Unknown)
            {
                // The other fields are still checked: a malformed structure is refused whatever its types.
                unknown = true;
                continue;
            }
            fields.Add(new XisfTableField(id, type, typeName, (string?)child.Attribute("header"), (string?)child.Attribute("format")));
        }
        if (ids.Count == 0)
            throw new XisfException($"{context}: the structure has no Field element; it needs at least one (section 8.4.4.7).");
        return unknown ? null : new XisfTableStructure(fields);
    }

    private static long? Count(XElement element, string name, string context)
    {
        string? text = (string?)element.Attribute(name);
        if (text is null) return null;
        if (!PropertyCodec.TryParseInteger(text.Trim(), 0, long.MaxValue, out Int128 value))
            throw new XisfException($"{context}: the {name} attribute '{text}' is not an unsigned integer.");
        return (long)value;
    }

    /// <summary>Builds the <c>Table</c> element of a table property; the values stored in data blocks are given to <paramref name="addBlock"/>.</summary>
    /// <exception cref="InvalidOperationException">The property has a format, which a table cannot have.</exception>
    public static XElement ToElement(XisfProperty property, Action<XElement, byte[], int> addBlock)
    {
        if (property.Format is not null)
            throw new InvalidOperationException($"The table property '{property.Id}' has a format; a Table element has none (section 11.3): set the formats on the fields of its structure.");
        var table = (XisfTable)property.Value;
        var invariant = CultureInfo.InvariantCulture;
        var element = new XElement(XisfNames.Ns + "Table", new XAttribute("id", property.Id));
        if (table.Caption is not null) element.SetAttributeValue("caption", table.Caption);
        element.SetAttributeValue("rows", table.RowCount.ToString(invariant));
        element.SetAttributeValue("columns", table.ColumnCount.ToString(invariant));
        if (property.Comment is not null) element.SetAttributeValue("comment", property.Comment);

        // Section 11.3: the structure comes before the rows, for sequential readers.
        var structure = new XElement(XisfNames.Ns + "Structure");
        foreach (var field in table.Structure)
        {
            // Section 8.4.4.7: a field identifier is a property identifier; one read from a file is kept as written until a save.
            if (!XisfProperty.IsValidId(field.Id))
                throw new InvalidOperationException(XisfException.Bounded(
                    $"The table '{XisfText.Shorten(property.Id)}' has the field identifier '{XisfText.Shorten(field.Id)}', which is not a valid property identifier (sections 8.4.1 and 8.4.4.7)."));
            var f =new XElement(XisfNames.Ns + "Field", new XAttribute("id", field.Id), new XAttribute("type", field.TypeName));
            if (field.Header is not null) f.SetAttributeValue("header", field.Header);
            if (field.Format is not null)
            {
                PropertyFormat.CheckSave(field.Format, field.Type, $"The field '{XisfText.Shorten(field.Id)}' of the table '{XisfText.Shorten(property.Id)}'");
                f.SetAttributeValue("format", field.Format);
            }
            structure.Add(f);
        }
        element.Add(structure);

        for (int i = 0; i < table.RowCount; i++)
        {
            var row = new XElement(XisfNames.Ns + "Row");
            for (int j = 0; j < table.ColumnCount; j++)
            {
                var cell = new XElement(XisfNames.Ns + "Cell");
                PropertyCodec.WriteValue(cell, table.Structure[j].Type, table[i, j], addBlock);
                row.Add(cell);
            }
            element.Add(row);
        }
        return element;
    }
}
