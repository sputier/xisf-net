using System.Numerics;
using System.Xml.Linq;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #35: table properties and their structures (sections 8.4.4.7, 11.2 and 11.3).</summary>
public class TableTests
{
    private static readonly XNamespace Ns = Raw.Ns;

    private static XisfTable Sample()
    {
        var table = new XisfTable(new XisfTableStructure(
            new XisfTableField("number", XisfPropertyType.UInt8, "Messier Number"),
            new XisfTableField("name", XisfPropertyType.String, "Common Name"),
            new XisfTableField("distance", XisfPropertyType.Float32, "Distance", "float:fixed;precision:2;unit:kly"),
            new XisfTableField("seen", XisfPropertyType.TimePoint),
            new XisfTableField("flux", XisfPropertyType.F64Vector),
            new XisfTableField("psf", XisfPropertyType.I16Matrix),
            new XisfTableField("z", XisfPropertyType.Complex64),
            new XisfTableField("quad", XisfPropertyType.Float128),
            new XisfTableField("ok", XisfPropertyType.Boolean)))
        { Caption = "The Messier Catalog" };
        var time = new DateTimeOffset(2016, 3, 1, 22, 0, 0, TimeSpan.Zero);
        table.AddRow(1, "Crab Nebula", 6.5, time, new double[] { 1, 2, 3 }, new short[,] { { 1, 2 }, { 3, 4 } }, new Complex(1, -1), XisfFloat128.Parse("0.1"), true);
        table.AddRow(2, "", 37.5f, time.AddDays(1), new double[0], new short[0, 0], Complex.Zero, (XisfFloat128)2.0, false);
        table.AddRow(3, "a \u0001 control <character> & \"quotes\"", 0, time, new double[2000], new short[,] { { -1 } }, new Complex(0, 1), XisfFloat128.NaN, true);
        return table;
    }

    private static void AssertSame(XisfTable expected, XisfTable actual)
    {
        Assert.Equal(expected.Caption, actual.Caption);
        Assert.Equal(expected.RowCount, actual.RowCount);
        Assert.Equal(expected.ColumnCount, actual.ColumnCount);
        for (int j = 0; j < expected.ColumnCount; j++)
        {
            Assert.Equal(expected.Structure[j].Id, actual.Structure[j].Id);
            Assert.Equal(expected.Structure[j].Type, actual.Structure[j].Type);
            Assert.Equal(expected.Structure[j].Header, actual.Structure[j].Header);
            Assert.Equal(expected.Structure[j].Format, actual.Structure[j].Format);
        }
        for (int i = 0; i < expected.RowCount; i++)
            for (int j = 0; j < expected.ColumnCount; j++)
                Assert.Equal(expected[i, j], actual[i, j]);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(3072, false)]
    [InlineData(0, true)]
    public void A_table_is_written_and_read_back_on_the_file_and_an_image(int inline, bool compress)
    {
        var file = new XisfFile();
        var image = XisfImage.Create<byte>(new byte[1], 1, 1);
        file.Images.Add(image);
        var table = Sample();
        file.Properties.Set(new XisfProperty("Catalog", table, "a comment"));
        image.Properties.Set("Before", 1).Set("Catalog", table).Set("After", "x");

        var options = new XisfWriteOptions { MaxInlineBlockSize = inline, ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256, Compression = compress ? new XisfCompression(XisfCompressionCodec.Lz4Hc, Shuffle: true) : null };
        using var read = Raw.RoundTrip(file, options);
        var property = read.Properties.Find("Catalog")!;
        Assert.Equal(XisfPropertyType.Table, property.Type);
        Assert.Equal("Table", property.TypeName);
        Assert.Equal("a comment", property.Comment);
        AssertSame(table, property.GetValue<XisfTable>());
        Assert.Equal(["Before", "Catalog", "After"], read.Images[0].Properties.Select(p => p.Id));
        AssertSame(table, read.Images[0].Properties.GetValue<XisfTable>("Catalog"));
        Assert.Empty(read.UnknownElements);
        Assert.Empty(read.Images[0].UnknownElements);

        // Written back again, the table is the same: the round trip is exact.
        using var again = Raw.RoundTrip(read, options);
        AssertSame(table, again.Properties.GetValue<XisfTable>("Catalog"));
    }

    [Fact]
    public void A_table_is_written_as_section_11_3_shows()
    {
        var file = new XisfFile();
        var table = new XisfTable(new XisfTableStructure(
            new XisfTableField("number", XisfPropertyType.UInt8, "Messier Number"),
            new XisfTableField("name", XisfPropertyType.String)))
        { Caption = "The Messier Catalog" };
        table.AddRow(1, "NGC 1952");
        table.AddRow(2, "");
        file.Properties.Set("MessierCatalog", table);
        var root = XDocument.Parse(Raw.HeaderOf(Seeds.Save(file))).Root!;
        var element = root.Element(Ns + "Table")!;
        Assert.Equal("MessierCatalog", (string?)element.Attribute("id"));
        Assert.Equal("The Messier Catalog", (string?)element.Attribute("caption"));
        Assert.Equal("2", (string?)element.Attribute("rows"));
        Assert.Equal("2", (string?)element.Attribute("columns"));
        // The structure comes first, then the rows; scalars in a value attribute, strings as text, never in a value attribute.
        Assert.Equal(["Structure", "Row", "Row"], element.Elements().Select(e => e.Name.LocalName));
        var fields = element.Element(Ns + "Structure")!.Elements(Ns + "Field").ToList();
        Assert.Equal("number", (string?)fields[0].Attribute("id"));
        Assert.Equal("UInt8", (string?)fields[0].Attribute("type"));
        Assert.Equal("Messier Number", (string?)fields[0].Attribute("header"));
        Assert.Null(fields[1].Attribute("header"));
        var cells = element.Elements(Ns + "Row").First().Elements(Ns + "Cell").ToList();
        Assert.Equal("1", (string?)cells[0].Attribute("value"));
        Assert.Equal("NGC 1952", cells[1].Value);
        Assert.Null(cells[1].Attribute("value"));
        Assert.All(cells, c => Assert.DoesNotContain(c.Attributes(), a => a.Name.LocalName is "id" or "type" or "format"));
        Assert.Null(root.Element(Ns + "Property"));
    }

    [Fact]
    public void The_examples_of_section_11_3_are_read()
    {
        // A table whose structure is a root element reached by a Reference, and a table with its own structure and blocks.
        string flux = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5 });
        string body = "<Table id=\"MessierCatalog\" caption=\"The Messier Catalog\" rows=\"2\" columns=\"7\">"
            + "<Reference ref=\"MessierCatalogStructure\" />"
            + "<Row><Cell value=\"1\" /><Cell>NGC 1952</Cell><Cell>Crab Nebula</Cell><Cell>Supernova remnant</Cell><Cell value=\"6.5\" /><Cell>Taurus</Cell><Cell value=\"8.4\" /></Row>"
            + "<Row>\n  <Cell value=\"2\" />\n  <Cell>NGC 7089</Cell><Cell/><Cell>Globular cluster</Cell><Cell value=\"37.5\" /><Cell>Aquarius</Cell><Cell value=\"6.3\" />\n</Row>"
            + "</Table>"
            + "<Structure uid=\"MessierCatalogStructure\">"
            + "<Field id=\"number\" type=\"UInt8\" header=\"Messier Number\" /><Field id=\"ngc_ic\" type=\"String\" header=\"NGC/IC\" />"
            + "<Field id=\"commonName\" type=\"String\" header=\"Common Name\" /><Field id=\"objectType\" type=\"String\" header=\"Object Type\" />"
            + "<Field id=\"distance\" type=\"Float32\" header=\"Distance\" format=\"float:fixed;precision:2;unit:kly\" />"
            + "<Field id=\"constellation\" type=\"String\" header=\"Constellation\" />"
            + "<Field id=\"magnitude\" type=\"Float32\" header=\"Apparent Magnitude\" format=\"float:fixed;precision:1\" />"
            + "</Structure>"
            + "<Table id=\"obsvar_2016\" caption=\"Observations of Selected Variable Stars in 2016\">"
            + "<Structure><Field id=\"starName\" type=\"String\" header=\"Star\" /><Field id=\"numObs\" type=\"UInt32\" header=\"Number of Observations\" />"
            + "<Field id=\"data\" type=\"ByteArray\" /></Structure>"
            + $"<Row><Cell>R Leo</Cell><Cell value=\"5\" /><Cell length=\"5\" location=\"inline:base64\">{flux}</Cell></Row>"
            + "</Table>";
        using var file = Raw.Read(Raw.File(body));
        var messier = file.Properties.GetValue<XisfTable>("MessierCatalog");
        Assert.Equal("The Messier Catalog", messier.Caption);
        Assert.Equal(2, messier.RowCount);
        Assert.Equal(7, messier.ColumnCount);
        Assert.Equal((byte)1, messier[0, 0]);
        Assert.Equal("Crab Nebula", messier[0, "commonName"]);
        Assert.Equal("", messier[1, "commonName"]);
        Assert.Equal(37.5f, messier.GetValue<float>(1, "distance"));
        Assert.Equal(6.3, messier.GetValue<double>(1, 6), 6);
        Assert.Equal("float:fixed;precision:1", messier.Structure[6].Format);
        Assert.Equal("Apparent Magnitude", messier.Structure[messier.Structure.IndexOf("magnitude")].Header);

        var stars = file.Properties.GetValue<XisfTable>("obsvar_2016");
        Assert.Equal(XisfPropertyType.UI8Vector, stars.Structure[2].Type);
        Assert.Equal("ByteArray", stars.Structure[2].TypeName);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, stars[0, "data"]);
        Assert.Equal(5u, stars[0, 1]);

        // The root structure stays as an element; the tables are written with their structure in them, the alternate name kept.
        using var read = Raw.RoundTrip(file);
        AssertSame(messier, read.Properties.GetValue<XisfTable>("MessierCatalog"));
        AssertSame(stars, read.Properties.GetValue<XisfTable>("obsvar_2016"));
        Assert.Equal("ByteArray", read.Properties.GetValue<XisfTable>("obsvar_2016").Structure[2].TypeName);
    }

    [Fact]
    public void Cells_in_attached_compressed_blocks_with_checksums_are_read()
    {
        // As the variable stars example of section 11.3: ByteArray cells with location, compression and checksum.
        var file = new XisfFile();
        var table = new XisfTable(new XisfTableStructure(
            new XisfTableField("starName", XisfPropertyType.String, "Star"),
            new XisfTableField("data", XisfPropertyType.UI8Vector)));
        for (int i = 0; i < 3; i++) table.AddRow($"star {i}", Enumerable.Repeat((byte)i, 5000).ToArray());
        var image = XisfImage.Create<byte>(new byte[1], 1, 1);
        image.Properties.Set("obsvar_2016", table);
        file.Images.Add(image);
        byte[] bytes = Seeds.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0, ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1, Compression = new XisfCompression(XisfCompressionCodec.Lz4Hc) });
        var cell = XDocument.Parse(Raw.HeaderOf(bytes)).Descendants(Ns + "Cell").First(c => c.Attribute("length") is not null);
        Assert.StartsWith("attachment:", (string?)cell.Attribute("location"));
        Assert.StartsWith("lz4hc:5000", (string?)cell.Attribute("compression"));
        Assert.StartsWith("sha-1:", (string?)cell.Attribute("checksum"));

        using var read = Raw.Read(bytes);
        AssertSame(table, read.Images[0].Properties.GetValue<XisfTable>("obsvar_2016"));

        // A damaged block is detected.
        int position = int.Parse(((string)cell.Attribute("location")!).Split(':')[1]);
        bytes[position] ^= 0xFF;
        Assert.Throws<XisfChecksumException>(() => Raw.Read(bytes));
    }

    [Fact]
    public void An_empty_table_has_no_rows()
    {
        var file = new XisfFile();
        file.Properties.Set("Empty", new XisfTable(new XisfTableStructure(new XisfTableField("a", XisfPropertyType.Int32))));
        using var read = Raw.RoundTrip(file);
        var table = read.Properties.GetValue<XisfTable>("Empty");
        Assert.Equal(0, table.RowCount);
        Assert.Equal(1, table.ColumnCount);
        Assert.Contains("rows=\"0\"", Raw.HeaderOf(Seeds.Save(read)));
    }

    [Fact]
    public void A_table_with_a_field_of_an_unknown_type_is_kept_and_written_back()
    {
        string body = "<Table id=\"T\"><Structure><Field id=\"a\" type=\"Int32\"/><Field id=\"b\" type=\"Float256\"/></Structure>"
            + "<Row><Cell value=\"1\"/><Cell value=\"2.5\"/></Row></Table>";
        using var file = Raw.Read(Raw.File(body));
        Assert.Empty(file.Properties);
        Assert.Equal("Table", file.UnknownElements.Single().Name.LocalName);
        string header = Raw.HeaderOf(Seeds.Save(file));
        Assert.Contains("type=\"Float256\"", header);
        Assert.Contains("value=\"2.5\"", header);
    }

    [Theory]
    [InlineData("<Table><Structure><Field id=\"a\" type=\"Int32\"/></Structure></Table>", "no id attribute")]
    [InlineData("<Table id=\"T\"><Row><Cell value=\"1\"/></Row></Table>", "no Structure element")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"Int32\"/></Structure><Structure><Field id=\"a\" type=\"Int32\"/></Structure></Table>", "2 Structure elements")]
    [InlineData("<Table id=\"T\"><Structure/></Table>", "no Field element")]
    [InlineData("<Table id=\"T\"><Structure><Field type=\"Int32\"/></Structure></Table>", "field 0 has no id")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\"/></Structure></Table>", "field 'a': the type attribute is missing")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"Int32\"/><Field id=\"a\" type=\"String\"/></Structure></Table>", "two fields have the identifier 'a'")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"Table\"/></Structure></Table>", "cannot be nested")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"Int32\"/><Property id=\"x\" type=\"Int32\" value=\"1\"/></Structure></Table>", "only Field elements")]
    [InlineData("<Table id=\"T\"><Structure>text<Field id=\"a\" type=\"Int32\"/></Structure></Table>", "Structure element holds text")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"Int32\"/></Structure><Property id=\"x\" type=\"Int32\" value=\"1\"/></Table>", "holds a 'Property' element")]
    [InlineData("<Table id=\"T\">text<Structure><Field id=\"a\" type=\"Int32\"/></Structure></Table>", "Table element holds text")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"Int32\"/><Field id=\"b\" type=\"Int32\"/></Structure><Row><Cell value=\"1\"/></Row></Table>", "row 0: the row has 1 cells, but the structure has 2 fields")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"Int32\"/></Structure><Row>text<Cell value=\"1\"/></Row></Table>", "Row element holds text")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"Int32\"/></Structure><Row><Value value=\"1\"/></Row></Table>", "only Cell elements")]
    [InlineData("<Table id=\"T\" rows=\"2\"><Structure><Field id=\"a\" type=\"Int32\"/></Structure><Row><Cell value=\"1\"/></Row></Table>", "the rows attribute says 2")]
    [InlineData("<Table id=\"T\" columns=\"3\"><Structure><Field id=\"a\" type=\"Int32\"/></Structure></Table>", "the columns attribute says 3")]
    [InlineData("<Table id=\"T\" rows=\"-1\"><Structure><Field id=\"a\" type=\"Int32\"/></Structure></Table>", "not an unsigned integer")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"Int32\"/></Structure><Row><Cell value=\"abc\"/></Row></Table>", "row 0, cell 'a': 'abc' is not a valid Int32 value")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"Int8\"/></Structure><Row><Cell value=\"200\"/></Row></Table>", "not a valid Int8")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"I32Vector\"/></Structure><Row><Cell length=\"2\" location=\"inline:hex\">01000000</Cell></Row></Table>", "holds 4 bytes")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"I32Vector\"/></Structure><Row><Cell length=\"1\"/></Row></Table>", "no data block")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"F64Matrix\"/></Structure><Row><Cell rows=\"1\" location=\"inline:hex\"></Cell></Row></Table>", "columns attribute is missing")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"String\"/></Structure><Row><Cell location=\"inline:hex\">ff</Cell></Row></Table>", "UTF-8")]
    [InlineData("<Table id=\"T\"><Structure><Field id=\"a\" type=\"String\"/></Structure><Row><Cell location=\"attachment:100000:4\"/></Row></Table>", "beyond the end of the file")]
    public void Malformed_tables_are_refused(string element, string message)
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File(element)));
        Assert.Contains(message, e.Message);
        if (!message.Contains("no id")) Assert.Contains("table 'T'", e.Message);
    }

    [Fact]
    public void A_Property_element_of_type_Table_is_kept_as_read_and_refused_at_save()
    {
        // Section 11.1: a Property element is of any type but Table; one is kept as a property of an unknown type, not interpreted, and a
        // save refuses it.
        string body = "<Property id=\"A\" type=\"Table\" rows=\"0\" columns=\"0\"/>"
            + "<Image geometry=\"1:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">00<Property id=\"B\" type=\"Table\" value=\"x\"/></Image>"
            + "<Metadata><Property id=\"C\" type=\"Table\"/></Metadata>";
        using var file = Raw.Read(Raw.File(body));
        Assert.Equal(XisfPropertyType.Unknown, file.Properties.Find("A")!.Type);
        Assert.Equal(XisfPropertyType.Unknown, file.Images[0].Properties.Find("B")!.Type);
        Assert.Equal(XisfPropertyType.Unknown, file.Metadata.Find("C")!.Type);
        Assert.Contains("11.1", Assert.Throws<InvalidOperationException>(() => Seeds.Save(file)).Message);
        file.Properties.Remove("A");
        file.Images[0].Properties.Remove("B");
        Assert.Contains("11.1", Assert.Throws<InvalidOperationException>(() => Seeds.Save(file)).Message);
        file.Metadata.Remove("C");
        Assert.DoesNotContain("type=\"Table\"", Raw.HeaderOf(Seeds.Save(file)));
    }

    [Fact]
    public void A_big_endian_cell_is_read()
    {
        string body = "<Table id=\"T\"><Structure><Field id=\"a\" type=\"F128Vector\"/><Field id=\"b\" type=\"UI16Matrix\"/></Structure>"
            + "<Row><Cell length=\"1\" byteOrder=\"big\" location=\"inline:hex\">3fff0000000000000000000000000000</Cell>"
            + "<Cell rows=\"1\" columns=\"1\" byteOrder=\"big\" location=\"inline:hex\">0102</Cell></Row></Table>";
        using var file = Raw.Read(Raw.File(body));
        var table = file.Properties.GetValue<XisfTable>("T");
        Assert.Equal(new XisfFloat128[] { 1.0 }, table[0, 0]);
        Assert.Equal(new ushort[,] { { 0x0102 } }, table[0, 1]);
    }

    [Fact]
    public void An_empty_matrix_cannot_announce_dimensions_beyond_an_array()
    {
        string cell = "<Table id=\"T\"><Structure><Field id=\"a\" type=\"F64Matrix\"/></Structure><Row><Cell rows=\"0\" columns=\"2147483647\" location=\"inline:hex\"></Cell></Row></Table>";
        Assert.Contains("too large", Assert.Throws<XisfException>(() => Raw.Read(Raw.File(cell))).Message);
        string property = "<Property id=\"A\" type=\"F64Matrix\" rows=\"2147483647\" columns=\"0\" location=\"inline:hex\"></Property>";
        Assert.Contains("too large", Assert.Throws<XisfException>(() => Raw.Read(Raw.File(property))).Message);
    }

    [Fact]
    public void A_table_in_an_image_names_the_image_in_its_messages()
    {
        string body = "<Image geometry=\"1:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">00"
            + "<Table id=\"T\"><Structure><Field id=\"a\" type=\"Int32\"/></Structure><Row><Cell value=\"x\"/></Row></Table></Image>";
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File(body)));
        Assert.StartsWith("Image 0, table 'T', row 0, cell 'a'", e.Message);
    }

    [Fact]
    public void A_reference_to_a_missing_structure_is_refused()
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File("<Table id=\"T\"><Reference ref=\"S\"/></Table>")));
        Assert.Contains("'S'", e.Message);
    }

    [Fact]
    public void The_cells_of_the_tables_of_a_file_are_bounded()
    {
        string rows = string.Concat(Enumerable.Repeat("<Row><Cell value=\"1\"/><Cell value=\"2\"/></Row>", 6));
        string table(string id) => $"<Table id=\"{id}\"><Structure><Field id=\"a\" type=\"Int32\"/><Field id=\"b\" type=\"Int32\"/></Structure>{rows}</Table>";
        byte[] file = Raw.File(table("A") + table("B"));
        Assert.Equal(2, Raw.Read(file, new XisfReadOptions { MaxTableCells = 24 }).Properties.Count);
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(file, new XisfReadOptions { MaxTableCells = 23 }));
        Assert.Contains("MaxTableCells (23)", e.Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Read(file, new XisfReadOptions { MaxTableCells = -1 }));

        // References that copy a table many times count every copy.
        string copies = string.Concat(Enumerable.Range(0, 10).Select(i => $"<Image geometry=\"1:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">00<Reference ref=\"t\"/></Image>"));
        byte[] referenced = Raw.File(copies + table("A").Replace("<Table ", "<Table uid=\"t\" "));
        Assert.Throws<XisfLimitExceededException>(() => Raw.Read(referenced, new XisfReadOptions { MaxTableCells = 100 }));
        Assert.Equal(10, Raw.Read(referenced, new XisfReadOptions { MaxTableCells = 132 }).Images.Count);
    }

    [Fact]
    public void The_blocks_of_cells_count_in_the_bytes_held_in_memory()
    {
        var file = new XisfFile();
        var table = new XisfTable(new XisfTableStructure(new XisfTableField("v", XisfPropertyType.UI8Vector)));
        for (int i = 0; i < 4; i++) table.AddRow(new byte[10000]);
        file.Properties.Set("T", table);
        byte[] bytes = Seeds.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0 });
        Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bytes, new XisfReadOptions { MaxTotalDecodedBytes = 30000 }));
        Assert.Equal(4, Raw.Read(bytes, new XisfReadOptions { MaxTotalDecodedBytes = 50000 }).Properties.GetValue<XisfTable>("T").RowCount);
    }

    [Fact]
    public void A_table_cannot_be_written_in_the_metadata_nor_with_a_format()
    {
        var table = new XisfTable(new XisfTableStructure(new XisfTableField("a", XisfPropertyType.Int32)));
        var file = new XisfFile();
        file.Metadata.Set("T", table);
        var e = Assert.Throws<InvalidOperationException>(() => Seeds.Save(file));
        Assert.Contains("section 11.3", e.Message);

        file = new XisfFile();
        file.Properties.Set(new XisfProperty("T", table, format: "width:3"));
        e = Assert.Throws<InvalidOperationException>(() => Seeds.Save(file));
        Assert.Contains("has a format", e.Message);
    }

    [Fact]
    public void A_table_checks_its_cells()
    {
        var table = new XisfTable(new XisfTableStructure(
            new XisfTableField("a", XisfPropertyType.UInt16),
            new XisfTableField("b", XisfPropertyType.String)));
        table.AddRow(7, "seven");
        Assert.Equal((ushort)7, table[0, 0]);
        Assert.Equal(7L, table.GetValue<long>(0, "a"));
        Assert.Throws<InvalidCastException>(() => table.GetValue<byte[]>(0, "a"));
        Assert.Throws<ArgumentException>(() => table.AddRow(1));
        Assert.Throws<ArgumentException>(() => table.AddRow(70000, "x"));
        Assert.Throws<ArgumentException>(() => table.AddRow(1.5, "x"));
        Assert.Throws<ArgumentException>(() => table.AddRow(1, 2));
        Assert.Throws<ArgumentNullException>(() => table.AddRow(1, null!));
        Assert.Equal(1, table.RowCount);

        table[0, "a"] = 8;
        Assert.Equal((ushort)8, table[0, "a"]);
        Assert.Throws<ArgumentException>(() => table[0, 1] = 5);
        Assert.Throws<ArgumentOutOfRangeException>(() => table[1, 0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => table[0, 2]);
        Assert.Throws<KeyNotFoundException>(() => table[0, "c"]);

        table.InsertRow(0, 1, "one");
        table.InsertRow(2, 9, "nine");
        Assert.Equal(["one", "seven", "nine"], Enumerable.Range(0, 3).Select(i => (string)table[i, "b"]));
        Assert.Equal(new object[] { (ushort)1, "one" }, table.GetRow(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.InsertRow(4, 1, "x"));
        table.RemoveRowAt(1);
        Assert.Equal(2, table.RowCount);
        table.ClearRows();
        Assert.Equal(0, table.RowCount);
        Assert.Contains("a (UInt16)", table.ToString());
    }

    [Fact]
    public void A_structure_checks_its_fields()
    {
        Assert.Throws<ArgumentException>(() => new XisfTableStructure());
        Assert.Throws<ArgumentException>(() => new XisfTableStructure(new XisfTableField("a", XisfPropertyType.Int32), new XisfTableField("a", XisfPropertyType.String)));
        Assert.Throws<ArgumentException>(() => new XisfTableStructure(new XisfTableField("a", XisfPropertyType.Int32), null!));
        Assert.Throws<ArgumentException>(() => new XisfTableField("a", XisfPropertyType.Table));
        Assert.Throws<ArgumentOutOfRangeException>(() => new XisfTableField("a", XisfPropertyType.Unknown));
        Assert.Throws<ArgumentException>(() => new XisfTableField("1a", XisfPropertyType.Int32));
        var structure = new XisfTableStructure(new XisfTableField("x:y", XisfPropertyType.Int32), new XisfTableField("z", XisfPropertyType.F64Vector, "Zed", "width:3"));
        Assert.Equal(1, structure.IndexOf("z"));
        Assert.Equal(-1, structure.IndexOf("w"));
        Assert.Equal(["x:y", "z"], structure.Select(f => f.Id));
        Assert.Equal("Zed", structure[1].Header);
        Assert.Equal("F64Vector", structure[1].TypeName);

        // A table property gets its type from its value.
        var property = new XisfProperty("T", new XisfTable(structure));
        Assert.Equal(XisfPropertyType.Table, property.Type);
        Assert.Throws<ArgumentException>(() => new XisfProperty("T", XisfPropertyType.Table, 5));
    }

    [Fact]
    public void Astrometric_solution_identifiers_get_the_types_of_the_specification()
    {
        // Section 11.5.3.7.
        var p = new XisfPropertyCollection()
            .Set("AstrometricSolution:Version", "1.0")
            .Set("AstrometricSolution:ReferenceCelestialCoordinates", new double[] { 83.8, -5.4 })
            .Set("AstrometricSolution:LinearTransformationMatrix", new double[2, 2])
            .Set("AstrometricSolution:DistortionModel:ImageToProjection:Order", 3L)
            .Set("AstrometricSolution:DistortionModel:ProjectionToImage:Local:X:NodeOffsets", new int[] { 0, 4 })
            .Set("AstrometricSolution:DistortionModel:ImageToProjection:Global:Y:Nodes", new double[3, 2]);
        Assert.Equal(XisfPropertyType.Int32, p.Find("AstrometricSolution:DistortionModel:ImageToProjection:Order")!.Type);
        Assert.Equal(XisfPropertyType.F64Matrix, p.Find("AstrometricSolution:DistortionModel:ImageToProjection:Global:Y:Nodes")!.Type);
        Assert.Throws<ArgumentException>(() => new XisfProperty("AstrometricSolution:ReferenceImageCoordinates", new float[2]));
        Assert.Throws<ArgumentException>(() => new XisfProperty("AstrometricSolution:CreationTime", "2016"));
        Assert.Throws<ArgumentException>(() => new XisfProperty("AstrometricSolution:DistortionModel:ImageToProjection:Fallback:Threshold", XisfPropertyType.Float32, 1f));
    }
}
