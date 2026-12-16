namespace Eleris.XisfNet.Tests;

/// <summary>The examples of docs/properties.md and docs/tables.md (see <see cref="Guide"/>).</summary>
public class PropertiesExamples
{
    [Fact]
    public void Read_and_set_values()
    {
        var created = GuideFiles.InMemory();
        created.Images[0].Properties
            .Set("Observation:Object:Name", "IC1396")
            .Set("Observation:Time:Start", new DateTimeOffset(2026, 9, 12, 21, 30, 5, TimeSpan.Zero))
            .Set("PCL:Noise:Sigmas", new[] { 1e-4, 2e-4, 3e-4 })
            .Set("Instrument:Camera:XBinning", 2)
            .Set("Instrument:Filter:Name", "Ha");
        using var file = Raw.RoundTrip(created);
        var output = new List<string?>();

        // example: props-read-set
        XisfPropertyCollection properties = file.Images[0].Properties;

        string target = properties.GetValue<string>("Observation:Object:Name");
        DateTimeOffset start = properties.GetValue<DateTimeOffset>("Observation:Time:Start");
        double[] sigmas = properties.GetValue<double[]>("PCL:Noise:Sigmas");
        long binning = properties.GetValue<long>("Instrument:Camera:XBinning");   // an Int32 read as a long: numbers convert when they fit

        if (properties.TryGetValue("Instrument:Filter:Name", out string? filter))
            output.Add(filter);

        // Set replaces the property of the same identifier in place, or adds it at the end. The type follows from the .NET type.
        properties.Set("Observation:Object:Name", "M42")
                  .Set("Instrument:Sensor:Temperature", -10.0, "degrees Celsius")   // a reserved identifier: Float32, as XISF defines it
                  .Set("Processing:Weights", new float[] { 0.8f, 1.0f, 1.2f });

        // An explicit type, with a format for display.
        properties.Set(new XisfProperty("Processing:Rejected", XisfPropertyType.UInt16, 120, comment: "pixels", format: "width:6"));
        // /example

        Guide.Check("props-read-set");
        Assert.Equal("IC1396", target);
        Assert.Equal(new DateTimeOffset(2026, 9, 12, 21, 30, 5, TimeSpan.Zero), start);
        Assert.Equal([1e-4, 2e-4, 3e-4], sigmas);
        Assert.Equal(2, binning);
        Assert.Equal(["Ha"], output);
        Assert.Equal("M42", properties.GetValue<string>("Observation:Object:Name"));
        Assert.Equal(XisfPropertyType.Float32, properties.Find("Instrument:Sensor:Temperature")!.Type);
        Assert.Equal(XisfPropertyType.F32Vector, properties.Find("Processing:Weights")!.Type);
        var rejected = properties.Find("Processing:Rejected")!;
        Assert.Equal((ushort)120, rejected.Value);
        Assert.Equal("width:6", rejected.Format);

        var back = Raw.RoundTrip(file).Images[0].Properties;
        Assert.Equal(-10f, back.GetValue<float>("Instrument:Sensor:Temperature"));
        Assert.Equal("pixels", back.Find("Processing:Rejected")!.Comment);
    }

    [Fact]
    public void Numbers_of_128_bits()
    {
        var properties = new XisfPropertyCollection();

        // example: props-float128
        XisfFloat128 quad = XisfFloat128.Parse("3.14159265358979323846264338327950288");   // rounded to nearest, ties to even
        double d = quad.ToDouble();          // rounded to the nearest double
        decimal m = quad.ToDecimal();        // rounded to 28 decimal places; OverflowException beyond the range of decimal
        XisfFloat128 exact = 0.1;            // every double converts exactly; (XisfFloat128)someLong too, (XisfFloat128)someInt128 rounded
        string text = quad.ToString();       // "3.1415926535897932384626433832795028": the fewest digits that read back the same
        UInt128 bits = quad.Bits;            // or GetBytes() / FromBytes(), little-endian

        properties.Set("Lab:Constant", quad).Set("Lab:Counter", (Int128)1 << 100);
        double value = properties.GetValue<double>("Lab:Constant");   // numbers convert when they fit, as for the other types
        // /example

        Guide.Check("props-float128");
        Assert.Equal(Math.PI, d);
        Assert.Equal(3.1415926535897932384626433833m, m);
        Assert.Equal(0.1, exact.ToDouble());
        Assert.Equal("3.1415926535897932384626433832795028", text);
        Assert.Equal(quad, XisfFloat128.FromBits(bits));
        Assert.Equal(Math.PI, value);
        Assert.Equal(XisfPropertyType.Int128, properties.Find("Lab:Counter")!.Type);
        Assert.Equal(XisfPropertyType.Float128, properties.Find("Lab:Constant")!.Type);
    }

    [Fact]
    public void Metadata()
    {
        var file = GuideFiles.InMemory();

        // example: props-metadata
        file.Metadata.Set("XISF:Title", "The Orion Nebula")
                     .Set("XISF:Authors", "A. Astronomer")
                     .Set("XISF:Copyright", "CC BY 4.0");
        // /example

        Guide.Check("props-metadata");
        var back = Raw.RoundTrip(file);
        Assert.Equal("The Orion Nebula", back.Metadata.GetValue<string>("XISF:Title"));
        Assert.Equal("A. Astronomer", back.Metadata.GetValue<string>("XISF:Authors"));
        Assert.Equal("CC BY 4.0", back.Metadata.GetValue<string>("XISF:Copyright"));
    }

    [Fact]
    public void Create_and_read_a_table()
    {
        var image = XisfImage.Create<ushort>(new ushort[4], 2, 2);

        // example: tables-create
        var structure = new XisfTableStructure(
            new XisfTableField("number", XisfPropertyType.UInt8, header: "Messier Number"),
            new XisfTableField("name", XisfPropertyType.String, header: "Common Name"),
            new XisfTableField("distance", XisfPropertyType.Float32, header: "Distance", format: "float:fixed;precision:2;unit:kly"),
            new XisfTableField("profile", XisfPropertyType.F64Vector));

        var table = new XisfTable(structure) { Caption = "The Messier Catalog" };
        table.AddRow(1, "Crab Nebula", 6.5, new double[] { 0.1, 0.4, 0.2 });
        table.AddRow(2, "", 37.5, new double[0]);

        image.Properties.Set("MessierCatalog", table);
        // /example

        Guide.Check("tables-create");
        var created = new XisfFile();
        created.Images.Add(image);
        var file = Raw.RoundTrip(created);
        var output = new List<string>();

        // example: tables-read
        XisfTable catalog = file.Images[0].Properties.GetValue<XisfTable>("MessierCatalog");
        for (int row = 0; row < catalog.RowCount; row++)
        {
            string name = catalog.GetValue<string>(row, "name");
            double distance = catalog.GetValue<double>(row, "distance");   // a Float32 read as a double
            output.Add($"M{catalog[row, 0]} {name}: {distance} kly");
        }
        // /example

        Guide.Check("tables-read");
        Assert.Equal([$"M1 Crab Nebula: {6.5} kly", $"M2 : {37.5} kly"], output);
        Assert.Equal("The Messier Catalog", catalog.Caption);
        Assert.Equal(new double[] { 0.1, 0.4, 0.2 }, catalog.GetValue<double[]>(0, "profile"));
    }
}
