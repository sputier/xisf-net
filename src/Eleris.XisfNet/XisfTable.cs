using System.Collections;
using System.Collections.ObjectModel;

namespace Eleris.XisfNet;

/// <summary>
/// A field of the structure of a table (section 8.4.4.7, the <c>Field</c> element of section 11.2): the identifier and the type of a
/// column, with an optional header (the title of the column) and an optional format specifier for the display of its cells.
/// </summary>
public sealed class XisfTableField
{
    /// <summary>Creates a field.</summary>
    /// <param name="id">The identifier: a property identifier (tokens separated by colons, see <see cref="XisfProperty.IsValidId"/>).</param>
    /// <param name="type">The type of the cells of the column; any known type except <see cref="XisfPropertyType.Table"/> (tables
    /// cannot be nested).</param>
    /// <param name="header">An optional title of the column.</param>
    /// <param name="format">An optional property format specifier (section 8.4.3), kept as text.</param>
    /// <exception cref="ArgumentException">The identifier is not valid, the type is <see cref="XisfPropertyType.Unknown"/> or
    /// <see cref="XisfPropertyType.Table"/>, or the format is not a format specifier of section 8.4.3 (or is given to a <c>TimePoint</c>).</exception>
    public XisfTableField(string id, XisfPropertyType type, string? header = null, string? format = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (!XisfProperty.IsValidId(id))
            throw new ArgumentException($"'{id}' is not a valid field identifier: tokens separated by colons, each starting with a letter or an underscore, followed by letters, digits or underscores.", nameof(id));
        if (type == XisfPropertyType.Unknown || !Enum.IsDefined(type))
            throw new ArgumentOutOfRangeException(nameof(type), "The type of a field must be a known type.");
        if (type == XisfPropertyType.Table)
            throw new ArgumentException("A field cannot be of type Table: tables cannot be nested (section 8.4.4.7).", nameof(type));
        PropertyFormat.CheckArgument(format, type, nameof(format));
        Id = id;
        Type = type;
        TypeName = type.ToString();
        Header = header;
        Format = format;
    }

    /// <summary>A field read from a file: its identifier is kept as written, its type name too (an alternate name such as <c>Double</c>).</summary>
    internal XisfTableField(string id, XisfPropertyType type, string typeName, string? header, string? format)
    {
        Id = id;
        Type = type;
        TypeName = typeName;
        Header = header;
        Format = format;
    }

    /// <summary>The identifier of the field, unique in its structure.</summary>
    public string Id { get; }

    /// <summary>The type of the cells of the column.</summary>
    public XisfPropertyType Type { get; }

    /// <summary>The name of the type as in the <c>type</c> attribute: the name read from the file (an alternate name is kept), or the
    /// name of <see cref="Type"/>.</summary>
    public string TypeName { get; }

    /// <summary>The title of the column, or null.</summary>
    public string? Header { get; }

    /// <summary>The format specifier of the cells of the column (section 8.4.3), as text, or null.</summary>
    public string? Format { get; }

    /// <summary>A text for display: the identifier and the type.</summary>
    public override string ToString() => $"{Id} ({TypeName})";
}

/// <summary>
/// The structure of a table (section 8.4.4.7, the <c>Structure</c> element of section 11.2): its fields, in the order of the columns. A
/// structure has at least one field, and the identifiers of its fields are unique. It cannot be changed once created; tables can share it.
/// </summary>
public sealed class XisfTableStructure : IReadOnlyList<XisfTableField>
{
    private readonly XisfTableField[] _fields;
    private readonly Dictionary<string, int> _indexes;

    /// <summary>Creates a structure of fields, in the order of the columns.</summary>
    /// <param name="fields">The fields: at least one, with distinct identifiers.</param>
    /// <exception cref="ArgumentException">There is no field, a field is null, or two fields have the same identifier.</exception>
    public XisfTableStructure(params IEnumerable<XisfTableField> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        _fields = fields.ToArray();
        if (_fields.Length == 0) throw new ArgumentException("A table structure needs at least one field (section 8.4.4.7).", nameof(fields));
        _indexes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < _fields.Length; i++)
        {
            if (_fields[i] is null) throw new ArgumentException($"The field {i} of the structure is null.", nameof(fields));
            if (!_indexes.TryAdd(_fields[i].Id, i))
                throw new ArgumentException($"Two fields have the identifier '{_fields[i].Id}': field identifiers are unique in a table (section 8.4.4.7).", nameof(fields));
        }
    }

    /// <summary>The number of fields, which is the number of columns.</summary>
    public int Count => _fields.Length;

    /// <summary>The field of a column.</summary>
    /// <param name="index">The zero-based index of the column.</param>
    public XisfTableField this[int index] => _fields[index];

    /// <summary>The index of the field with an identifier, or -1.</summary>
    /// <param name="id">The identifier, compared exactly.</param>
    public int IndexOf(string id) => _indexes.GetValueOrDefault(id, -1);

    /// <summary>Enumerates the fields, in the order of the columns.</summary>
    public IEnumerator<XisfTableField> GetEnumerator() => ((IEnumerable<XisfTableField>)_fields).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// The value of a <see cref="XisfPropertyType.Table"/> property (sections 8.4.4.7 and 11.3): rows of cells, each cell a value of the type
/// of the field of its column (an <see cref="int"/> in an <c>Int32</c> column, a <c>double[]</c> in an <c>F64Vector</c> column...). A cell
/// is set from a number of another type when it fits, as a property is. A table may have no rows; its structure is fixed when it is created.
/// Arrays (vectors and matrices) are kept, not copied. A table is not safe for use by several threads at once while it changes.
/// </summary>
/// <example>
/// <code>
/// var table = new XisfTable(new XisfTableStructure(
///     new XisfTableField("number", XisfPropertyType.UInt8, "Messier Number"),
///     new XisfTableField("name", XisfPropertyType.String, "Common Name"),
///     new XisfTableField("distance", XisfPropertyType.Float32, "Distance", "float:fixed;precision:2;unit:kly")))
/// { Caption = "The Messier Catalog" };
/// table.AddRow(1, "Crab Nebula", 6.5);
/// image.Properties.Set("MessierCatalog", table);
/// </code>
/// </example>
public sealed class XisfTable
{
    private readonly List<object[]> _rows = [];

    /// <summary>Creates an empty table of a structure.</summary>
    /// <param name="structure">The structure: the fields of the columns.</param>
    public XisfTable(XisfTableStructure structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        Structure = structure;
    }

    /// <summary>The structure: the fields of the columns, in order.</summary>
    public XisfTableStructure Structure { get; }

    /// <summary>A title of the table for display (the <c>caption</c> attribute), or null.</summary>
    public string? Caption { get; set; }

    /// <summary>The number of rows.</summary>
    public int RowCount => _rows.Count;

    /// <summary>The number of columns: the number of fields of the structure.</summary>
    public int ColumnCount => Structure.Count;

    /// <summary>The cell at a row and a column. Setting it converts a number to the type of the column when it fits.</summary>
    /// <param name="row">The zero-based index of the row.</param>
    /// <param name="column">The zero-based index of the column.</param>
    /// <exception cref="ArgumentOutOfRangeException">An index is out of range.</exception>
    /// <exception cref="ArgumentException">The value set does not fit the type of the column.</exception>
    public object this[int row, int column]
    {
        get => Row(row)[CheckColumn(column)];
        set => Row(row)[CheckColumn(column)] = Cell(column, value);
    }

    /// <summary>The cell at a row, in the column of a field. Setting it converts a number to the type of the column when it fits.</summary>
    /// <param name="row">The zero-based index of the row.</param>
    /// <param name="field">The identifier of the field of the column.</param>
    /// <exception cref="KeyNotFoundException">No field has the identifier.</exception>
    public object this[int row, string field]
    {
        get => this[row, Column(field)];
        set => this[row, Column(field)] = value;
    }

    /// <summary>
    /// The cell at a row and a column as a <typeparamref name="T"/>: the value itself, or a number converted to another number type when
    /// it fits (see <see cref="XisfProperty.GetValue{T}"/>).
    /// </summary>
    /// <typeparam name="T">The type asked for.</typeparam>
    /// <param name="row">The zero-based index of the row.</param>
    /// <param name="column">The zero-based index of the column.</param>
    /// <exception cref="InvalidCastException">The value cannot be given as a <typeparamref name="T"/>.</exception>
    public T GetValue<T>(int row, int column) =>
        XisfProperty.ConvertValue<T>(this[row, column], $"the cell ({row}, {column})", Structure[column].TypeName);

    /// <summary>The cell at a row, in the column of a field, as a <typeparamref name="T"/> (see <see cref="GetValue{T}(int, int)"/>).</summary>
    /// <typeparam name="T">The type asked for.</typeparam>
    /// <param name="row">The zero-based index of the row.</param>
    /// <param name="field">The identifier of the field of the column.</param>
    public T GetValue<T>(int row, string field) => GetValue<T>(row, Column(field));

    /// <summary>The cells of a row, in the order of the columns (a read-only view).</summary>
    /// <param name="row">The zero-based index of the row.</param>
    public IReadOnlyList<object> GetRow(int row) => new ReadOnlyCollection<object>(Row(row));

    /// <summary>Adds a row at the end. Each cell is converted to the type of its column when it is a number that fits.</summary>
    /// <param name="cells">One value per column, in order.</param>
    /// <exception cref="ArgumentException">The number of cells is not the number of columns, or a cell does not fit its column.</exception>
    public void AddRow(params object[] cells) => _rows.Add(NewRow(cells));

    /// <summary>Inserts a row before a row (or at the end, with an index of <see cref="RowCount"/>).</summary>
    /// <param name="index">The zero-based index of the new row.</param>
    /// <param name="cells">One value per column, in order.</param>
    public void InsertRow(int index, params object[] cells)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _rows.Count);
        _rows.Insert(index, NewRow(cells));
    }

    /// <summary>Removes a row.</summary>
    /// <param name="index">The zero-based index of the row.</param>
    public void RemoveRowAt(int index) => _rows.RemoveAt(index);

    /// <summary>Removes every row.</summary>
    public void ClearRows() => _rows.Clear();

    /// <summary>A text for display: the caption, the number of rows and the fields.</summary>
    public override string ToString() =>
        $"{(Caption is null ? "Table" : $"Table '{Caption}'")}: {RowCount} rows of {string.Join(", ", Structure)}";

    /// <summary>Adds a row read from a file, its cells already of the types of their columns.</summary>
    internal void AddRowRaw(object[] cells) => _rows.Add(cells);

    private object[] Row(int row)
    {
        if ((uint)row >= (uint)_rows.Count) throw new ArgumentOutOfRangeException(nameof(row), $"The table has {_rows.Count} rows; there is no row {row}.");
        return _rows[row];
    }

    private int CheckColumn(int column)
    {
        if ((uint)column >= (uint)Structure.Count)
            throw new ArgumentOutOfRangeException(nameof(column), $"The table has {Structure.Count} columns; there is no column {column}.");
        return column;
    }

    private int Column(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        int index = Structure.IndexOf(field);
        return index >= 0 ? index : throw new KeyNotFoundException($"The table has no field '{field}'.");
    }

    private object Cell(int column, object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var field = Structure[CheckColumn(column)];
        return XisfProperty.Coerce(field.Type, value, $"the column '{field.Id}'");
    }

    private object[] NewRow(object[] cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        if (cells.Length != Structure.Count)
            throw new ArgumentException($"A row of this table has {Structure.Count} cells, not {cells.Length}.", nameof(cells));
        var row = new object[cells.Length];
        for (int i = 0; i < cells.Length; i++) row[i] = Cell(i, cells[i]);
        return row;
    }
}
