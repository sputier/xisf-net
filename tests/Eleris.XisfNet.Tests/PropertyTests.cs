using System.Numerics;
using System.Xml.Linq;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #4: every property type, on the file, its metadata and its images.</summary>
public class PropertyTests
{
    public static TheoryData<object, XisfPropertyType> Values => new()
    {
        { true, XisfPropertyType.Boolean },
        { (sbyte)-12, XisfPropertyType.Int8 },
        { (byte)250, XisfPropertyType.UInt8 },
        { (short)-32000, XisfPropertyType.Int16 },
        { (ushort)65000, XisfPropertyType.UInt16 },
        { int.MinValue, XisfPropertyType.Int32 },
        { uint.MaxValue, XisfPropertyType.UInt32 },
        { long.MinValue, XisfPropertyType.Int64 },
        { ulong.MaxValue, XisfPropertyType.UInt64 },
        { 0.1f, XisfPropertyType.Float32 },
        { Math.PI, XisfPropertyType.Float64 },
        { double.PositiveInfinity, XisfPropertyType.Float64 },
        { new XisfComplex32(1.5f, -0.1f), XisfPropertyType.Complex32 },
        { new Complex(1e300, -Math.E), XisfPropertyType.Complex64 },
        { "M42 \"Orion\" <nebula> & co", XisfPropertyType.String },
        { "", XisfPropertyType.String },
        { "  spaces and\r\nlines\t ", XisfPropertyType.String },
        { "control \u0001 characters", XisfPropertyType.String },
        { "é ü 星", XisfPropertyType.String },
        { new DateTimeOffset(2025, 8, 22, 11, 8, 7, 123, TimeSpan.Zero), XisfPropertyType.TimePoint },
        { new DateTimeOffset(2025, 8, 22, 11, 8, 7, TimeSpan.FromHours(2)).AddTicks(1234567), XisfPropertyType.TimePoint },
        { new sbyte[] { -1, 2 }, XisfPropertyType.I8Vector },
        { new byte[] { 1, 2, 255 }, XisfPropertyType.UI8Vector },
        { new short[] { -1, 2 }, XisfPropertyType.I16Vector },
        { new ushort[] { 1, 65535 }, XisfPropertyType.UI16Vector },
        { new int[] { -1, 2, 3 }, XisfPropertyType.I32Vector },
        { new uint[] { 1, uint.MaxValue }, XisfPropertyType.UI32Vector },
        { new long[] { long.MinValue }, XisfPropertyType.I64Vector },
        { new ulong[] { ulong.MaxValue, 0 }, XisfPropertyType.UI64Vector },
        { new float[] { 1.5f, float.NaN }, XisfPropertyType.F32Vector },
        { new double[] { 1.5, -0.0 }, XisfPropertyType.F64Vector },
        { new XisfComplex32[] { new(1, 2), new(3, 4) }, XisfPropertyType.C32Vector },
        { new Complex[] { new(1, 2) }, XisfPropertyType.C64Vector },
        { new double[0], XisfPropertyType.F64Vector },
        { new sbyte[,] { { 1, -2 } }, XisfPropertyType.I8Matrix },
        { new byte[,] { { 1 }, { 2 } }, XisfPropertyType.UI8Matrix },
        { new short[,] { { 1, 2 }, { 3, 4 } }, XisfPropertyType.I16Matrix },
        { new ushort[,] { { 1, 2, 3 } }, XisfPropertyType.UI16Matrix },
        { new int[,] { { 1, 2 }, { 3, 4 }, { 5, 6 } }, XisfPropertyType.I32Matrix },
        { new uint[,] { { 7 } }, XisfPropertyType.UI32Matrix },
        { new long[,] { { 1, 2 } }, XisfPropertyType.I64Matrix },
        { new ulong[,] { { 1 }, { 2 } }, XisfPropertyType.UI64Matrix },
        { new float[,] { { 1, 2 }, { 3, 4 } }, XisfPropertyType.F32Matrix },
        { new double[,] { { 1.25, 2 }, { 3, 4 } }, XisfPropertyType.F64Matrix },
        { new XisfComplex32[,] { { new(1, 2) } }, XisfPropertyType.C32Matrix },
        { new Complex[,] { { new(1, 2), new(3, 4) } }, XisfPropertyType.C64Matrix },
        { Int128.MinValue, XisfPropertyType.Int128 },
        { UInt128.MaxValue, XisfPropertyType.UInt128 },
        { XisfFloat128.Parse("0.1"), XisfPropertyType.Float128 },
        { XisfFloat128.NegativeInfinity, XisfPropertyType.Float128 },
        { new XisfComplex128(XisfFloat128.Parse("1e-4000"), -2.5), XisfPropertyType.Complex128 },
        { new Int128[] { Int128.MinValue, 1, Int128.MaxValue }, XisfPropertyType.I128Vector },
        { new UInt128[] { UInt128.MaxValue }, XisfPropertyType.UI128Vector },
        { new XisfFloat128[] { XisfFloat128.Parse("3.14159265358979323846264338327950288"), XisfFloat128.NaN }, XisfPropertyType.F128Vector },
        { new XisfComplex128[] { new(1.5, -1) }, XisfPropertyType.C128Vector },
        { new Int128[,] { { 1, -2 }, { 3, -4 } }, XisfPropertyType.I128Matrix },
        { new UInt128[,] { { 1 }, { 2 } }, XisfPropertyType.UI128Matrix },
        { new XisfFloat128[,] { { 1.25, 2 } }, XisfPropertyType.F128Matrix },
        { new XisfComplex128[,] { { new(1, 2) }, { new(3, 4) } }, XisfPropertyType.C128Matrix },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void Every_type_is_written_and_read_back_on_the_file_the_metadata_and_an_image(object value, XisfPropertyType type)
    {
        var file = new XisfFile();
        var image = XisfImage.Create<byte>(new byte[1], 1, 1);
        file.Images.Add(image);
        // Section 8.4.3.1: a time point has no format.
        string? format = type == XisfPropertyType.TimePoint ? null : "precision:3";
        file.Properties.Set(new XisfProperty("Test:Value", value, "a comment", format));
        file.Metadata.Set("Test:Value", value);
        image.Properties.Set("Test:Value", value);

        foreach (int inline in new[] { 0, 3072 })
        {
            using var read = Raw.RoundTrip(file, new XisfWriteOptions { MaxInlineBlockSize = inline, ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1 });
            foreach (var collection in new[] { read.Properties, read.Metadata, read.Images[0].Properties })
            {
                var property = collection.Find("Test:Value")!;
                Assert.Equal(type, property.Type);
                Assert.Equal(type.ToString(), property.TypeName);
                Assert.Equal(value, property.Value);
            }
            Assert.Equal("a comment", read.Properties[0].Comment);
            Assert.Equal(format, read.Properties[0].Format);
        }
    }

    [Fact]
    public void A_time_keeps_its_offset_and_its_fraction_of_second()
    {
        var time = new DateTimeOffset(2025, 8, 22, 11, 8, 7, TimeSpan.FromHours(-5)).AddTicks(1234567);
        var file = new XisfFile();
        file.Properties.Set("T:Time", time);
        string header = Raw.HeaderOf(Seeds.Save(file));
        Assert.Contains("value=\"2025-08-22T11:08:07.1234567-05:00\"", header);
        Assert.Contains("XISF:CreationTime\" type=\"TimePoint\"", header);
        var read = Raw.RoundTrip(file).Properties.GetValue<DateTimeOffset>("T:Time");
        Assert.Equal(time, read);
        Assert.Equal(time.Offset, read.Offset);
    }

    [Fact]
    public void Scalar_values_are_read_in_the_forms_other_writers_use()
    {
        string body = "<Property id=\"B:One\" type=\"Boolean\" value=\"1\"/><Property id=\"B:False\" type=\"Boolean\" value=\"FALSE\"/>"
            + "<Property id=\"F:Inf\" type=\"Float64\" value=\"-inf\"/><Property id=\"F:NaN\" type=\"Float32\" value=\"nan\"/>"
            + "<Property id=\"F:Exp\" type=\"Float64\" value=\" 1.5e3 \"/><Property id=\"C:C\" type=\"Complex64\" value=\"( 1.5 , -2 )\"/>"
            + "<Property id=\"T:T\" type=\"TimePoint\" value=\"2024-09-22T18:26:48.404Z\"/><Property id=\"S:S\" type=\"String\">text</Property>"
            + $"<Property id=\"S:Block\" type=\"String\" location=\"inline:base64\">{Convert.ToBase64String("from a block"u8.ToArray())}</Property>"
            + "<Property id=\"V:Big\" type=\"UI16Vector\" length=\"2\" byteOrder=\"big\" location=\"inline:hex\">00010200</Property>"
            + "<Property id=\"M:M\" type=\"I16Matrix\" rows=\"2\" columns=\"1\" location=\"embedded\"><Data encoding=\"hex\">0100feff</Data></Property>";
        using var file = Raw.Read(Raw.File(body));
        var p = file.Properties;
        Assert.True(p.GetValue<bool>("B:One"));
        Assert.False(p.GetValue<bool>("B:False"));
        Assert.Equal(double.NegativeInfinity, p.GetValue<double>("F:Inf"));
        Assert.True(float.IsNaN(p.GetValue<float>("F:NaN")));
        Assert.Equal(1500.0, p.GetValue<double>("F:Exp"));
        Assert.Equal(new Complex(1.5, -2), p.GetValue<Complex>("C:C"));
        Assert.Equal(new DateTimeOffset(2024, 9, 22, 18, 26, 48, 404, TimeSpan.Zero), p.GetValue<DateTimeOffset>("T:T"));
        Assert.Equal("text", p.GetValue<string>("S:S"));
        Assert.Equal("from a block", p.GetValue<string>("S:Block"));
        Assert.Equal(new ushort[] { 1, 512 }, p.GetValue<ushort[]>("V:Big"));
        Assert.Equal(new short[,] { { 1 }, { -2 } }, p.GetValue<short[,]>("M:M"));
    }

    [Fact]
    public void Integers_are_read_in_every_form_of_the_specification()
    {
        // Sections 8.3.1 and 8.3.2: decimal with a sign, and binary, octal and hexadecimal with their prefixes.
        string body = "<Property id=\"A\" type=\"UInt16\" value=\"0xff39\"/><Property id=\"B\" type=\"Int32\" value=\"0b101\"/>"
            + "<Property id=\"C\" type=\"UInt8\" value=\"0o17\"/><Property id=\"D\" type=\"Int64\" value=\" +45678 \"/>"
            + "<Property id=\"E\" type=\"UInt64\" value=\"0XFFFFFFFFFFFFFFFF\"/><Property id=\"F\" type=\"Int8\" value=\"-128\"/>"
            + "<Property id=\"G\" type=\"Complex\" value=\"(1,2)\"/>";
        using var file = Raw.Read(Raw.File(body));
        var p = file.Properties;
        Assert.Equal((ushort)0xff39, p.GetValue<ushort>("A"));
        Assert.Equal(5, p.GetValue<int>("B"));
        Assert.Equal((byte)15, p.GetValue<byte>("C"));
        Assert.Equal(45678L, p.GetValue<long>("D"));
        Assert.Equal(ulong.MaxValue, p.GetValue<ulong>("E"));
        Assert.Equal((sbyte)-128, p.GetValue<sbyte>("F"));
        // Section 8.4.4.2: Complex is the alternate name of Complex64.
        Assert.Equal(XisfPropertyType.Complex64, p.Find("G")!.Type);
        Assert.Equal(new Complex(1, 2), p.GetValue<Complex>("G"));
    }

    [Theory]
    [InlineData("Int8", "0xff")]
    [InlineData("UInt8", "0x100")]
    [InlineData("UInt32", "0b2")]
    [InlineData("UInt32", "0o8")]
    [InlineData("UInt32", "0x")]
    [InlineData("UInt32", "-0x1")]
    [InlineData("UInt64", "0x10000000000000000")]
    public void Integers_out_of_their_type_or_form_are_refused(string type, string value)
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File($"<Property id=\"A\" type=\"{type}\" value=\"{value}\"/>")));
        Assert.Contains($"not a valid {type}", e.Message);
    }

    [Fact]
    public void Non_finite_values_are_written_as_the_specification_recommends()
    {
        // Section 8.3.3: encoders should write NaN, +Inf and -Inf; decoders also accept nan, inf and -inf.
        var file = new XisfFile();
        file.Properties.Set("A:NaN", double.NaN);
        file.Properties.Set("A:Inf", float.PositiveInfinity);
        file.Properties.Set("A:MinusInf", double.NegativeInfinity);
        string header = Raw.HeaderOf(Seeds.Save(file));
        Assert.Contains("id=\"A:NaN\" type=\"Float64\" value=\"NaN\"", header);
        Assert.Contains("id=\"A:Inf\" type=\"Float32\" value=\"+Inf\"", header);
        Assert.Contains("id=\"A:MinusInf\" type=\"Float64\" value=\"-Inf\"", header);
        var read = Raw.Read(Seeds.Save(file)).Properties;
        Assert.True(double.IsNaN(read.GetValue<double>("A:NaN")));
        Assert.Equal(float.PositiveInfinity, read.GetValue<float>("A:Inf"));
        Assert.Equal(double.NegativeInfinity, read.GetValue<double>("A:MinusInf"));
    }

    [Fact]
    public void Reserved_identifiers_get_the_type_of_the_specification()
    {
        // Sections 11.4 and 11.5.3: the reserved identifiers have fixed types.
        var properties = new XisfPropertyCollection();
        properties.Set("Instrument:Sensor:Temperature", -10.0).Set("Instrument:Camera:XBinning", 2).Set("Image:FrameNumber", 7)
            .Set("XISF:CompressionLevel", 50).Set("Observation:Center:RA", 83.8f).Set("Custom:Value", -10.0);
        Assert.Equal(XisfPropertyType.Float32, properties.Find("Instrument:Sensor:Temperature")!.Type);
        Assert.Equal(-10f, properties.GetValue<float>("Instrument:Sensor:Temperature"));
        Assert.Equal(XisfPropertyType.Int32, properties.Find("Instrument:Camera:XBinning")!.Type);
        Assert.Equal(XisfPropertyType.UInt32, properties.Find("Image:FrameNumber")!.Type);
        Assert.Equal(XisfPropertyType.Int32, properties.Find("XISF:CompressionLevel")!.Type);
        Assert.Equal(XisfPropertyType.Float64, properties.Find("Observation:Center:RA")!.Type);
        Assert.Equal(XisfPropertyType.Float64, properties.Find("Custom:Value")!.Type);

        Assert.Throws<ArgumentException>(() => new XisfProperty("Instrument:ExposureTime", XisfPropertyType.Float64, 300.0));
        Assert.Throws<ArgumentException>(() => new XisfProperty("XISF:Title", 5));
        Assert.Throws<ArgumentException>(() => new XisfProperty("Image:FrameNumber", -1));
        Assert.Throws<ArgumentException>(() => new XisfProperty("Instrument:ExposureTime", 1e300)); // beyond Float32
        Assert.Equal(float.PositiveInfinity, new XisfProperty("Instrument:ExposureTime", double.PositiveInfinity).GetValue<float>());

        // Read from a file with another type: kept as written.
        using var file = Raw.Read(Raw.File("<Property id=\"Instrument:ExposureTime\" type=\"Float64\" value=\"300\"/>"));
        Assert.Equal(XisfPropertyType.Float64, file.Properties.Find("Instrument:ExposureTime")!.Type);
        Assert.Contains("type=\"Float64\"", Raw.HeaderOf(Seeds.Save(file)));
    }

    [Fact]
    public void A_string_in_a_value_attribute_is_read()
    {
        // Section 11.1.6 gives a String property no value attribute, but some writers use one: it is read when the element has no text.
        using var file = Raw.Read(Raw.File("<Property id=\"A\" type=\"String\" value=\"M42\"/><Property id=\"B\" type=\"String\" value=\"x\">text</Property>"));
        Assert.Equal("M42", file.Properties.GetValue<string>("A"));
        Assert.Equal("text", file.Properties.GetValue<string>("B"));
        Assert.DoesNotContain("value=", Raw.HeaderOf(Seeds.Save(file)).Split("<Metadata")[0]);
    }

    [Theory]
    [InlineData("<Property type=\"Int32\" value=\"1\"/>", "no id")]
    [InlineData("<Property id=\"A\" value=\"1\"/>", "type attribute")]
    [InlineData("<Property id=\"A\" type=\"Int8\" value=\"300\"/>", "not a valid Int8")]
    [InlineData("<Property id=\"A\" type=\"Boolean\" value=\"maybe\"/>", "not a valid Boolean")]
    [InlineData("<Property id=\"A\" type=\"Complex32\" value=\"1,2\"/>", "not a valid Complex32")]
    [InlineData("<Property id=\"A\" type=\"TimePoint\" value=\"yesterday\"/>", "not a valid TimePoint")]
    [InlineData("<Property id=\"A\" type=\"I32Vector\" location=\"inline:hex\">01000000</Property>", "length attribute")]
    [InlineData("<Property id=\"A\" type=\"I32Vector\" length=\"2\" location=\"inline:hex\">01000000</Property>", "holds 4 bytes")]
    [InlineData("<Property id=\"A\" type=\"I32Vector\" length=\"2\"/>", "no data block")]
    [InlineData("<Property id=\"A\" type=\"F64Matrix\" rows=\"9223372036854775807\" columns=\"9\" location=\"inline:hex\">00</Property>", "too large")]
    [InlineData("<Property id=\"A\" type=\"F64Matrix\" rows=\"-1\" columns=\"1\" location=\"inline:hex\">00</Property>", "not a valid count")]
    [InlineData("<Property id=\"A\" type=\"String\" location=\"inline:hex\">ff</Property>", "UTF-8")]
    public void Malformed_properties_are_refused(string element, string message)
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File(element)));
        Assert.Contains(message, e.Message);
    }

    [Fact]
    public void A_property_whose_value_is_in_a_URL_needs_a_resolver()
    {
        Assert.Throws<XisfExternalBlockException>(() => Raw.Read(Raw.HeaderFile("<Property id=\"A\" type=\"F64Vector\" length=\"1\" location=\"url(http://example.com/a)\"/>")));
    }

    [Fact]
    public void Properties_of_unknown_types_are_kept_and_written_back()
    {
        string body = "<Property id=\"Q:Quad\" type=\"Float256\" value=\"1.5\" comment=\"c\"/>"
            + "<Property id=\"Q:Bytes\" type=\"Int256\" location=\"inline:hex\" byteOrder=\"big\">0102030405</Property>"
            + "<Property id=\"Q:Text\" type=\"IsoString\">some text</Property>";
        using var file = Raw.Read(Raw.File(body));
        Assert.All(file.Properties, p => Assert.Equal(XisfPropertyType.Unknown, p.Type));
        Assert.Equal("1.5", file.Properties.GetValue<string>("Q:Quad"));
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, file.Properties.GetValue<byte[]>("Q:Bytes"));
        Assert.Equal("some text", file.Properties.GetValue<string>("Q:Text"));

        using var read = Raw.RoundTrip(file, new XisfWriteOptions { MaxInlineBlockSize = 0 });
        Assert.Equal("Float256", read.Properties.Find("Q:Quad")!.TypeName);
        Assert.Equal("c", read.Properties.Find("Q:Quad")!.Comment);
        Assert.Equal("1.5", read.Properties.GetValue<string>("Q:Quad"));
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, read.Properties.GetValue<byte[]>("Q:Bytes"));
        Assert.Equal(XisfByteOrder.BigEndian, read.Properties.Find("Q:Bytes")!.DataBlock!.ByteOrder);
        Assert.Equal(XisfBlockLocation.Attachment, read.Properties.Find("Q:Bytes")!.DataBlock!.Location);
        Assert.Equal("some text", read.Properties.GetValue<string>("Q:Text"));
    }

    [Fact]
    public void Alternate_type_names_are_read_and_kept()
    {
        string body = "<Property id=\"A\" type=\"ByteArray\" length=\"2\" location=\"inline:hex\">0102</Property>"
            + "<Property id=\"B\" type=\"Double\" value=\"1.5\"/><Property id=\"C\" type=\"Matrix\" rows=\"1\" columns=\"1\" location=\"inline:hex\">000000000000f03f</Property>"
            + "<Property id=\"D\" type=\"UIVector\" length=\"1\" location=\"inline:hex\">07000000</Property>";
        using var file = Raw.RoundTrip(Raw.Read(Raw.File(body)));
        Assert.Equal(XisfPropertyType.UI8Vector, file.Properties.Find("A")!.Type);
        Assert.Equal("ByteArray", file.Properties.Find("A")!.TypeName);
        Assert.Equal(new byte[] { 1, 2 }, file.Properties.GetValue<byte[]>("A"));
        Assert.Equal(1.5, file.Properties.GetValue<double>("B"));
        Assert.Equal(new double[,] { { 1 } }, file.Properties.GetValue<double[,]>("C"));
        Assert.Equal(new uint[] { 7 }, file.Properties.GetValue<uint[]>("D"));
    }

    [Fact]
    public void A_string_that_XML_cannot_hold_is_written_in_a_data_block()
    {
        // U+0001 is a character of XISF strings (section 8.4.4.3) that XML 1.0 cannot hold.
        var file = new XisfFile();
        file.Properties.Set("S:Control", "a\u0001b");
        byte[] bytes = Seeds.Save(file);
        var element = XDocument.Parse(Raw.HeaderOf(bytes)).Root!.Elements().First(e => (string?)e.Attribute("id") == "S:Control");
        Assert.Equal("inline:base64", (string?)element.Attribute("location"));
        Assert.Equal("a\u0001b", Raw.Read(bytes).Properties.GetValue<string>("S:Control"));
    }

    [Fact]
    public void A_string_with_U0000_is_refused_at_save_and_read_from_a_file()
    {
        // Section 8.4.4.3: U+0000 shall not occur in a string property.
        var file = new XisfFile();
        file.Properties.Set("S:Null", "a\u0000b");
        var error = Assert.Throws<InvalidOperationException>(() => Seeds.Save(file));
        Assert.Contains("U+0000", error.Message);
        Assert.Contains("8.4.4.3", error.Message);

        var table = new XisfTable(new XisfTableStructure(new XisfTableField("Name", XisfPropertyType.String)));
        table.AddRow("\u0000");
        var withTable = new XisfFile();
        withTable.Properties.Set(new XisfProperty("T:Table", table));
        Assert.Contains("U+0000", Assert.Throws<InvalidOperationException>(() => Seeds.Save(withTable)).Message);

        // A file that holds one is read: the value is kept, and must be corrected before the file is saved.
        string body = "<Property id=\"S:Null\" type=\"String\" location=\"inline:base64\">" + Convert.ToBase64String("a\0b"u8.ToArray()) + "</Property>";
        var read = Raw.Read(Raw.File(body));
        Assert.Equal("a\u0000b", read.Properties.GetValue<string>("S:Null"));
        Assert.Throws<InvalidOperationException>(() => Seeds.Save(read));
    }

    [Theory]
    [InlineData("float:fixed;precision:2;unit:kly")]
    [InlineData(" width : 8 ; fill : 0 ; align : center ")]
    [InlineData("sign:force;bool:numeric;base:hex;precision:0x10")]
    [InlineData("unit:erg*s^-1*cm^2*Hz^-1")]
    public void Format_specifiers_of_section_8_4_3_are_kept(string format)
    {
        var file = new XisfFile();
        file.Properties.Set(new XisfProperty("A:B", 1.5, format: format));
        Assert.Equal(format, Raw.RoundTrip(file).Properties.Find("A:B")!.Format);
    }

    [Theory]
    [InlineData("")]
    [InlineData("precision")]
    [InlineData("precision:-1")]
    [InlineData("precision:2;")]
    [InlineData("colour:red")]
    [InlineData("align:middle")]
    [InlineData("fill:ab")]
    [InlineData("unit:")]
    public void A_format_that_is_not_a_specifier_is_refused_when_set_and_at_save(string format)
    {
        Assert.Throws<ArgumentException>(() => new XisfProperty("A:B", 1.5, format: format));
        Assert.Throws<ArgumentException>(() => new XisfProperty("A:B", 1.5).Format = format);
        Assert.Throws<ArgumentException>(() => new XisfTableField("f", XisfPropertyType.Float64, format: format));

        string body = $"<Property id=\"A:B\" type=\"Float64\" value=\"1.5\" format=\"{format}\"/>";
        using var read = Raw.Read(Raw.File(body));
        Assert.Equal(format, read.Properties.Find("A:B")!.Format);
        Assert.Contains("8.4.3", Assert.Throws<InvalidOperationException>(() => Seeds.Save(read)).Message);
    }

    [Fact]
    public void A_time_point_has_no_format()
    {
        // Section 8.4.3.1: "Property format specifiers are not applicable to TimePoint XISF properties."
        Assert.Throws<ArgumentException>(() => new XisfProperty("A:T", DateTimeOffset.UnixEpoch, format: "width:30"));
        Assert.Throws<ArgumentException>(() => new XisfProperty("A:T", DateTimeOffset.UnixEpoch).Format = "width:30");
        using var read = Raw.Read(Raw.File("<Property id=\"A:T\" type=\"TimePoint\" value=\"2014-12-01T18:07:54Z\" format=\"width:30\"/>"));
        Assert.Contains("8.4.3.1", Assert.Throws<InvalidOperationException>(() => Seeds.Save(read)).Message);
        read.Properties.Find("A:T")!.Format = null;
        Seeds.Save(read);
    }

    [Fact]
    public void A_property_identifier_read_from_a_file_that_breaks_the_rules_is_refused_at_save()
    {
        var read = Raw.Read(Raw.File("<Property id=\"1bad id\" type=\"Int32\" value=\"1\"/>"));
        Assert.Equal(1, read.Properties.GetValue<int>("1bad id"));
        var error = Assert.Throws<InvalidOperationException>(() => Seeds.Save(read));
        Assert.Contains("8.4.1", error.Message);
        read.Properties.Remove("1bad id");
        Seeds.Save(read);
    }

    [Fact]
    public void Two_properties_with_one_identifier_read_from_a_file_are_refused_at_save()
    {
        string body = "<Property id=\"A:B\" type=\"Int32\" value=\"1\"/><Property id=\"A:B\" type=\"Int32\" value=\"2\"/>";
        var read = Raw.Read(Raw.File(body));
        Assert.Equal(2, read.Properties.Count(p => p.Id == "A:B"));
        Assert.Contains("8.4.1", Assert.Throws<InvalidOperationException>(() => Seeds.Save(read)).Message);
        read.Properties.Set("A:B", 3);
        Assert.Contains("8.4.1", Assert.Throws<InvalidOperationException>(() => Seeds.Save(read)).Message);
        read.Properties.Remove("A:B");
        Seeds.Save(read);
    }

    [Fact]
    public void Values_convert_between_number_types_when_they_fit()
    {
        var p = new XisfProperty("A:B", XisfPropertyType.UInt16, 4096);
        Assert.Equal((ushort)4096, p.Value);
        Assert.Equal(4096, p.GetValue<int>());
        Assert.Equal(4096.0, p.GetValue<double>());
        Assert.Throws<InvalidCastException>(() => p.GetValue<byte>());
        Assert.Throws<InvalidCastException>(() => p.GetValue<string>());
        Assert.Throws<InvalidCastException>(() => new XisfProperty("A:B", 1.5).GetValue<int>());
        Assert.Throws<ArgumentException>(() => new XisfProperty("A:B", XisfPropertyType.UInt8, 300));
        Assert.Throws<ArgumentException>(() => new XisfProperty("A:B", XisfPropertyType.Int32, 1.5));
        Assert.Throws<ArgumentException>(() => new XisfProperty("A:B", XisfPropertyType.F64Vector, new float[1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new XisfProperty("A:B", XisfPropertyType.Unknown, 1));
        Assert.Throws<ArgumentException>(() => new XisfProperty("A:B", new object()));
        Assert.Throws<ArgumentException>(() => new XisfProperty("A:B", decimal.One));
    }

    [Theory]
    [InlineData("Observation:Object:Name", true)]
    [InlineData("_a1:b_2", true)]
    [InlineData("A", true)]
    [InlineData("", false)]
    [InlineData("1abc", false)]
    [InlineData("a::b", false)]
    [InlineData("a:", false)]
    [InlineData("a b", false)]
    [InlineData("a-b", false)]
    public void Identifiers_follow_the_rules_of_XISF(string id, bool valid)
    {
        Assert.Equal(valid, XisfProperty.IsValidId(id));
        if (!valid) Assert.Throws<ArgumentException>(() => new XisfProperty(id, 1));
    }

    [Fact]
    public void A_collection_replaces_in_place_finds_and_removes()
    {
        var properties = new XisfPropertyCollection()
            .Set("A:One", 1)
            .Set("A:Two", "two")
            .Set("A:One", 1.5, "replaced");
        Assert.Equal(2, properties.Count);
        Assert.Equal("A:One", properties[0].Id);
        Assert.Equal(1.5, properties.GetValue<double>("A:One"));
        Assert.Equal("replaced", properties[0].Comment);
        Assert.True(properties.TryGetValue("A:Two", out string? two));
        Assert.Equal("two", two);
        Assert.False(properties.TryGetValue("A:Two", out int _));
        Assert.False(properties.TryGetValue("A:Three", out int _));
        Assert.Throws<KeyNotFoundException>(() => properties.GetValue<int>("A:Three"));
        Assert.True(properties.Contains("A:Two"));
        Assert.True(properties.Remove("A:Two"));
        Assert.False(properties.Remove("A:Two"));
        properties.Clear();
        Assert.Empty(properties);
    }

    [Fact]
    public void Duplicate_identifiers_of_a_file_are_all_kept()
    {
        using var file = Raw.Read(Raw.File("<Property id=\"A\" type=\"Int32\" value=\"1\"/><Property id=\"A\" type=\"Int32\" value=\"2\"/>"));
        Assert.Equal([1, 2], file.Properties.Select(p => p.GetValue<int>()));
        Assert.Equal(1, file.Properties.GetValue<int>("A"));
    }

    /// <summary>
    /// Section 8.4.4.3: an XISF string is UTF-8, which cannot hold half of a surrogate pair. A save refuses it rather than let the encoder
    /// replace it with U+FFFD. (The strings are built here: xUnit does not keep a lone surrogate in the data of a theory.)
    /// </summary>
    [Theory]
    [InlineData("a", 0xD800, "b")]
    [InlineData("a", 0xDC00, "")]
    [InlineData("end ", 0xD83D, "")]
    [InlineData("", 0xDFFF, "\uD83C\uDF1F")]
    public void A_save_refuses_half_of_a_surrogate_pair(string before, int surrogate, string after)
    {
        string text = before + (char)surrogate + after;
        var file = new XisfFile();
        file.Properties.Set("Lab:Note", text);
        var e = Assert.Throws<InvalidOperationException>(() => Seeds.Save(file));
        Assert.Contains("'Lab:Note'", e.Message);
        Assert.Contains("surrogate", e.Message);
        Assert.Contains("8.4.4.3", e.Message);

        var table = new XisfTable(new XisfTableStructure(new XisfTableField("note", XisfPropertyType.String)));
        table.AddRow(text);
        var withTable = new XisfFile();
        withTable.Properties.Set("Lab:Notes", table);
        Assert.Contains("string cell of a table", Assert.Throws<InvalidOperationException>(() => Seeds.Save(withTable)).Message);
    }

    [Fact]
    public void A_save_keeps_the_surrogate_pairs()
    {
        var file = new XisfFile();
        file.Properties.Set("Lab:Emoji", "star \uD83C\uDF1F").Set("Lab:Control", "a \u0001 \uD83C\uDF1F");
        var back = Raw.RoundTrip(file);
        Assert.Equal("star \uD83C\uDF1F", back.Properties.GetValue<string>("Lab:Emoji"));
        Assert.Equal("a \u0001 \uD83C\uDF1F", back.Properties.GetValue<string>("Lab:Control"));
    }

    /// <summary>Half of a surrogate pair in text written in an attribute (a comment, a FITS keyword) is refused the same way.</summary>
    [Fact]
    public void A_save_refuses_half_of_a_surrogate_pair_in_an_attribute()
    {
        var file = new XisfFile();
        file.Properties.Set("Lab:Note", "text", comment: "a " + (char)0xD800);
        Assert.Throws<InvalidOperationException>(() => Seeds.Save(file));

        var image = XisfImage.Create<byte>(new byte[4], 2, 2);
        image.FitsKeywords.Add(new XisfFitsKeyword("OBSERVER", "'x'", "b " + (char)0xDC00));
        var withKeyword = new XisfFile();
        withKeyword.Images.Add(image);
        Assert.Throws<InvalidOperationException>(() => Seeds.Save(withKeyword));
    }
}
