using System.Numerics;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #35: the 128-bit types of sections 8.1, 8.4.4.1, 8.4.4.2, 8.4.4.5 and 8.4.4.6.</summary>
public class WideTypeTests
{
    private static UInt128 Bits(ulong high, ulong low) => new(high, low);

    // Reference values of the binary128 format (IEEE 754-2008; the examples of the quadruple precision format).
    [Theory]
    [InlineData("1", 0x3FFF000000000000UL, 0UL)]
    [InlineData("-2", 0xC000000000000000UL, 0UL)]
    [InlineData("0.1", 0x3FFB999999999999UL, 0x999999999999999AUL)]
    [InlineData("1e-1", 0x3FFB999999999999UL, 0x999999999999999AUL)]
    [InlineData("3.14159265358979323846264338327950288", 0x4000921FB54442D1UL, 0x8469898CC51701B8UL)]
    [InlineData("1.18973149535723176508575932662800702e4932", 0x7FFEFFFFFFFFFFFFUL, 0xFFFFFFFFFFFFFFFFUL)]
    [InlineData("3.36210314311209350626267781732175260e-4932", 0x0001000000000000UL, 0UL)]
    [InlineData("6.475175119438025110924438958227646552e-4966", 0UL, 1UL)]
    [InlineData("0.33333333333333333333333333333333333333", 0x3FFD555555555555UL, 0x5555555555555555UL)]
    [InlineData("1e5000", 0x7FFF000000000000UL, 0UL)]
    [InlineData("-1e-5000", 0x8000000000000000UL, 0UL)]
    [InlineData("1e-999999999999999999999", 0UL, 0UL)]
    [InlineData("-0", 0x8000000000000000UL, 0UL)]
    [InlineData("0.000", 0UL, 0UL)]
    [InlineData("+Inf", 0x7FFF000000000000UL, 0UL)]
    [InlineData("-inf", 0xFFFF000000000000UL, 0UL)]
    [InlineData(" 1.5E+1 ", 0x4002E00000000000UL, 0UL)]
    [InlineData(".5", 0x3FFE000000000000UL, 0UL)]
    public void Float128_text_is_read_to_the_nearest_binary128_number(string text, ulong high, ulong low)
    {
        Assert.Equal(Bits(high, low), XisfFloat128.Parse(text).Bits);
    }

    [Fact]
    public void Float128_text_ties_round_to_even()
    {
        // 1 + 2^-113 is halfway between 1 and the next number: it rounds to 1 (even); 1 + 3 * 2^-113 rounds up to 1 + 2^-111.
        var half = BigInteger.Pow(5, 113);
        string Exact(BigInteger numerator) => "1." + (numerator * BigInteger.One).ToString().PadLeft(113, '0');
        Assert.Equal(XisfFloat128.Parse("1").Bits, XisfFloat128.Parse(Exact(half)).Bits);
        Assert.Equal(Bits(0x3FFF000000000000UL, 2), XisfFloat128.Parse(Exact(3 * half)).Bits);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1.2.3")]
    [InlineData("1e")]
    [InlineData("--1")]
    [InlineData("1e+")]
    [InlineData("0x10")]
    [InlineData(".")]
    public void Float128_text_that_is_not_a_number_is_refused(string text)
    {
        Assert.False(XisfFloat128.TryParse(text, out _));
        Assert.Throws<FormatException>(() => XisfFloat128.Parse(text));
    }

    [Fact]
    public void Float128_text_of_any_length_is_read()
    {
        Assert.Equal(XisfFloat128.Parse("1"), XisfFloat128.Parse("1." + new string('0', 20000)));
        Assert.Equal(XisfFloat128.Parse("1e20000"), XisfFloat128.Parse("1" + new string('0', 20000)));
        Assert.Equal(XisfFloat128.Parse("0." + new string('1', 60)), XisfFloat128.Parse("0." + new string('1', 12001)));
        // Beyond the digits read exactly, a non-zero digit still breaks a tie: 1 + 2^-113, then 1000 zeros and a 1, rounds up.
        string tie = "1." + BigInteger.Pow(5, 113).ToString().PadLeft(113, '0');
        Assert.Equal(XisfFloat128.Parse("1"), XisfFloat128.Parse(tie + new string('0', 1000)));
        Assert.Equal(Bits(0x3FFF000000000000UL, 1), XisfFloat128.Parse(tie + new string('0', 1000) + "1").Bits);
    }

    [Fact]
    public void Float128_text_of_extreme_numbers_costs_about_what_ordinary_numbers_cost()
    {
        // Powers of ten are computed once and kept: a header full of numbers near the limits of the range must not cost seconds per
        // thousand. Without the cache, an exponent of 4900 costs hundreds of times an exponent of 300.
        string[] extreme = ["1e4900", "-1e-4900", "1.18973149535723176508575932662800702e4932", "6.5e-4966", "1.5"];
        string[] ordinary = ["1.5e300", "-2.5e-300", "3.14159265358979e10", "6.5e-20", "1.5"];
        static void Run(string[] texts)
        {
            for (int i = 0; i < 100; i++)
                foreach (string text in texts)
                    _ = XisfFloat128.Parse(text).ToString();
        }
        Timing.AssertNoMoreThan(() => Run(extreme), () => Run(ordinary), maxRatio: 40);
    }

    [Fact]
    public void Wide_integers_round_to_the_nearest_floating_point_number()
    {
        var value = (Int128)(1L << 62) + 513; // between two doubles, nearer the upper one
        Assert.Equal((double)value, new XisfProperty("A:B", value).GetValue<double>());
        Assert.Equal((float)value, new XisfProperty("A:B", value).GetValue<float>());
        Assert.Equal((double)UInt128.MaxValue, new XisfProperty("A:B", UInt128.MaxValue).GetValue<double>());
        Assert.Throws<InvalidCastException>(() => new XisfProperty("A:B", UInt128.MaxValue).GetValue<float>());
        // Integer conversions are exact.
        var big = (XisfFloat128)(long.MaxValue - 1);
        Assert.Equal(long.MaxValue - 1, (long)big.ToDecimal());
        Assert.Equal(XisfFloat128.Parse("18446744073709551615"), (XisfFloat128)ulong.MaxValue);
        Assert.Equal(XisfFloat128.Parse("1e38"), (XisfFloat128)(Int128)BigInteger.Pow(10, 38));
    }

    [Fact]
    public void Float128_beyond_the_range_of_a_double_does_not_convert_to_it()
    {
        var huge = new XisfProperty("A:B", XisfFloat128.Parse("1e400"));
        Assert.Throws<InvalidCastException>(() => huge.GetValue<double>());
        Assert.Throws<InvalidCastException>(() => huge.GetValue<float>());
        Assert.Equal(double.PositiveInfinity, new XisfProperty("A:B", XisfFloat128.PositiveInfinity).GetValue<double>());
        Assert.Equal(double.PositiveInfinity, XisfFloat128.Parse("1e400").ToDouble());
        Assert.Equal(float.MaxValue, XisfFloat128.Parse("3.4028235e38").ToSingle());
        // Rounded once: 1 + 2^-24 + 2^-60 is nearer 1 + 2^-23 than 1, although its double is the midpoint 1 + 2^-24.
        var once = XisfFloat128.FromBits(Bits(0x3FFF000000000000UL, 0) | (UInt128.One << 88) | (UInt128.One << 52));
        Assert.Equal(1f + MathF.Pow(2, -23), once.ToSingle());
        Assert.Equal(0, decimal.GetBits(XisfFloat128.Parse("-1e-40").ToDecimal())[3]);
    }

    [Theory]
    [InlineData("0.1")]
    [InlineData("1.5")]
    [InlineData("-12345678901234567890.25")]
    [InlineData("3.141592653589793238462643383279503")]
    [InlineData("1E+100")]
    [InlineData("2.5E-300")]
    [InlineData("6E-4966")]
    [InlineData("0.00001")]
    [InlineData("1E-6")]
    [InlineData("0")]
    [InlineData("-0")]
    [InlineData("NaN")]
    [InlineData("+Inf")]
    [InlineData("-Inf")]
    public void Float128_is_written_as_the_shortest_text_that_reads_back_the_same(string text)
    {
        var value = XisfFloat128.Parse(text);
        Assert.Equal(text, value.ToString());
        Assert.Equal(value, XisfFloat128.Parse(value.ToString()));
    }

    [Theory]
    [InlineData(0x4000921FB54442D1UL, 0x8469898CC51701B8UL)] // pi
    [InlineData(0x7FFEFFFFFFFFFFFFUL, 0xFFFFFFFFFFFFFFFFUL)] // the largest number
    [InlineData(0x0000FFFFFFFFFFFFUL, 0xFFFFFFFFFFFFFFFFUL)] // the largest subnormal
    [InlineData(0xBFFB999999999999UL, 0x999999999999999AUL)] // -0.1
    [InlineData(0x3FFF000000000000UL, 0x0000000000000001UL)] // 1 + 2^-112
    public void Float128_text_reads_back_the_same_bits(ulong high, ulong low)
    {
        var value = XisfFloat128.FromBits(Bits(high, low));
        string text = value.ToString();
        Assert.Equal(value, XisfFloat128.Parse(text));
        Assert.True(text.Replace("-", "").Replace(".", "").Split('E')[0].TrimStart('0').Length <= 36, text);
    }

    [Fact]
    public void Doubles_convert_to_Float128_exactly_and_back()
    {
        double[] values = [0.0, -0.0, 1.0, -1.5, 0.1, Math.PI, double.MaxValue, double.Epsilon, -double.Epsilon * 3, 2.2250738585072014E-308,
            1e-310, double.PositiveInfinity, double.NegativeInfinity, 123456789.123456789];
        foreach (double d in values)
        {
            XisfFloat128 q = d;
            Assert.Equal(BitConverter.DoubleToInt64Bits(d), BitConverter.DoubleToInt64Bits(q.ToDouble()));
            Assert.Equal(BitConverter.DoubleToInt64Bits(d), BitConverter.DoubleToInt64Bits((double)XisfFloat128.Parse(q.ToString())));
        }
        var random = new Random(35);
        for (int i = 0; i < 2000; i++)
        {
            double d = BitConverter.Int64BitsToDouble(random.NextInt64());
            if (double.IsNaN(d)) continue;
            Assert.Equal(BitConverter.DoubleToInt64Bits(d), BitConverter.DoubleToInt64Bits(XisfFloat128.FromDouble(d).ToDouble()));
            // The shortest text of the double, read as binary128 then rounded to a double, is the double.
            if (double.IsFinite(d))
                Assert.Equal(d, XisfFloat128.Parse(d.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).ToDouble());
        }
        Assert.True(((XisfFloat128)double.NaN).IsNaN);
        Assert.True(double.IsNaN(XisfFloat128.NaN.ToDouble()));
    }

    [Fact]
    public void Float128_rounds_to_the_nearest_double()
    {
        // 1 + 2^-53 is halfway between two doubles: ties to even gives 1; slightly more gives the next double.
        Assert.Equal(1.0, XisfFloat128.FromBits(Bits(0x3FFF000000000000UL, 0) | (UInt128.One << 59)).ToDouble());
        Assert.Equal(1.0 + Math.Pow(2, -52), XisfFloat128.FromBits(Bits(0x3FFF000000000000UL, 0) | (UInt128.One << 59) | 1).ToDouble());
        // Beyond the range of a double: infinity; below: zero, or the smallest subnormal by rounding.
        Assert.Equal(double.PositiveInfinity, XisfFloat128.Parse("1e400").ToDouble());
        Assert.Equal(-0.0, XisfFloat128.Parse("-1e-400").ToDouble());
        Assert.Equal(double.Epsilon, XisfFloat128.Parse("3e-324").ToDouble());
        Assert.Equal(0.0, XisfFloat128.Parse("2e-324").ToDouble());
        Assert.Equal(double.MaxValue, XisfFloat128.Parse("1.7976931348623158e308").ToDouble());
    }

    [Fact]
    public void Float128_converts_to_and_from_decimal()
    {
        Assert.Equal(0.375m, XisfFloat128.Parse("0.375").ToDecimal());
        Assert.Equal(-12345678901234567890123456789m, ((XisfFloat128)(-12345678901234567890123456789m)).ToDecimal());
        Assert.Equal(0.1m, XisfFloat128.Parse("0.1").ToDecimal()); // rounded to 28 places
        Assert.Equal(decimal.MaxValue, ((XisfFloat128)decimal.MaxValue).ToDecimal());
        Assert.Equal(0m, XisfFloat128.Parse("1e-40").ToDecimal());
        Assert.Equal(XisfFloat128.Parse("0.1"), (XisfFloat128)0.1m);
        Assert.Throws<OverflowException>(() => XisfFloat128.Parse("1e30").ToDecimal());
        Assert.Throws<OverflowException>(() => XisfFloat128.NaN.ToDecimal());
        Assert.Throws<OverflowException>(() => (decimal)XisfFloat128.PositiveInfinity);
    }

    [Fact]
    public void Float128_bytes_are_little_endian()
    {
        var one = XisfFloat128.Parse("1");
        byte[] bytes = one.GetBytes();
        Assert.Equal(0x3F, bytes[15]);
        Assert.Equal(0xFF, bytes[14]);
        Assert.Equal(one, XisfFloat128.FromBytes(bytes));
        Assert.Throws<ArgumentException>(() => XisfFloat128.FromBytes(new byte[15]));
        Assert.True(XisfFloat128.Parse("-0").IsNegative);
        Assert.NotEqual(XisfFloat128.Parse("-0"), XisfFloat128.Zero);
        Assert.True(XisfFloat128.PositiveInfinity.IsInfinity);
        Assert.False(XisfFloat128.PositiveInfinity.IsFinite);
    }

    [Fact]
    public void Wide_scalars_are_read_in_every_text_form()
    {
        string body = "<Property id=\"A\" type=\"Int128\" value=\"-170141183460469231731687303715884105728\"/>"
            + "<Property id=\"B\" type=\"UInt128\" value=\"0xFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF\"/>"
            + "<Property id=\"C\" type=\"Int128\" value=\"0b101\"/><Property id=\"D\" type=\"UInt128\" value=\"0o17\"/>"
            + "<Property id=\"E\" type=\"Float128\" value=\"nan\"/><Property id=\"F\" type=\"Quad\" value=\"2.5\"/>"
            + "<Property id=\"G\" type=\"Complex128\" value=\"( 1e-4000 , -Inf )\"/>"
            + "<Property id=\"H\" type=\"I128Vector\" length=\"1\" byteOrder=\"big\" location=\"inline:hex\">0000000000000000000000000000ff01</Property>"
            + "<Property id=\"I\" type=\"F128Vector\" length=\"1\" byteOrder=\"big\" location=\"inline:hex\">3fff0000000000000000000000000000</Property>"
            + "<Property id=\"J\" type=\"C128Matrix\" rows=\"1\" columns=\"1\" byteOrder=\"big\" location=\"inline:hex\">"
            + "3fff0000000000000000000000000000c0000000000000000000000000000000</Property>";
        using var file = Raw.Read(Raw.File(body));
        var p = file.Properties;
        Assert.Equal(Int128.MinValue, p.GetValue<Int128>("A"));
        Assert.Equal(UInt128.MaxValue, p.GetValue<UInt128>("B"));
        Assert.Equal((Int128)5, p.GetValue<Int128>("C"));
        Assert.Equal((UInt128)15, p.GetValue<UInt128>("D"));
        Assert.True(p.GetValue<XisfFloat128>("E").IsNaN);
        Assert.Equal(XisfPropertyType.Float128, p.Find("F")!.Type);
        Assert.Equal("Quad", p.Find("F")!.TypeName);
        Assert.Equal(2.5, p.GetValue<double>("F"));
        Assert.Equal(new XisfComplex128(XisfFloat128.Parse("1e-4000"), XisfFloat128.NegativeInfinity), p.GetValue<XisfComplex128>("G"));
        Assert.Equal(new Int128[] { 0xff01 }, p.GetValue<Int128[]>("H"));
        Assert.Equal(new XisfFloat128[] { 1.0 }, p.GetValue<XisfFloat128[]>("I"));
        Assert.Equal(new XisfComplex128[,] { { new(1.0, -2.0) } }, p.GetValue<XisfComplex128[,]>("J"));

        // Written back little-endian, the alternate name kept.
        using var read = Raw.RoundTrip(file);
        Assert.Equal("Quad", read.Properties.Find("F")!.TypeName);
        Assert.Equal(new Int128[] { 0xff01 }, read.Properties.GetValue<Int128[]>("H"));
        Assert.Equal(new XisfComplex128[,] { { new(1.0, -2.0) } }, read.Properties.GetValue<XisfComplex128[,]>("J"));
    }

    [Theory]
    [InlineData("Int128", "170141183460469231731687303715884105728")]
    [InlineData("Int128", "0x80000000000000000000000000000000")]
    [InlineData("UInt128", "-1")]
    [InlineData("UInt128", "340282366920938463463374607431768211456")]
    [InlineData("UInt128", "0x100000000000000000000000000000000")]
    [InlineData("Float128", "1.5.2")]
    [InlineData("Complex128", "(1;2)")]
    public void Wide_scalars_out_of_their_type_or_form_are_refused(string type, string value)
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File($"<Property id=\"A\" type=\"{type}\" value=\"{value}\"/>")));
        Assert.Contains($"not a valid {type}", e.Message);
    }

    [Fact]
    public void Wide_values_convert_between_number_types_when_they_fit()
    {
        var big = new XisfProperty("A:Big", XisfPropertyType.Int128, 42);
        Assert.Equal((Int128)42, big.Value);
        Assert.Equal(42L, big.GetValue<long>());
        Assert.Equal(42.0, big.GetValue<double>());
        Assert.Equal((UInt128)42, big.GetValue<UInt128>());
        Assert.Equal(XisfFloat128.Parse("42"), big.GetValue<XisfFloat128>());
        Assert.Throws<InvalidCastException>(() => new XisfProperty("A:B", Int128.MaxValue).GetValue<long>());
        Assert.Throws<InvalidCastException>(() => new XisfProperty("A:B", (Int128)(-1)).GetValue<UInt128>());
        Assert.Equal((UInt128)ulong.MaxValue, new XisfProperty("A:B", XisfPropertyType.UInt128, ulong.MaxValue).Value);
        Assert.Throws<ArgumentException>(() => new XisfProperty("A:B", XisfPropertyType.UInt128, -1));
        Assert.Throws<ArgumentException>(() => new XisfProperty("A:B", XisfPropertyType.Int128, 1.5));

        var quad = new XisfProperty("A:Quad", XisfPropertyType.Float128, 0.1);
        Assert.Equal(XisfFloat128.FromDouble(0.1), quad.Value);
        Assert.Equal(0.1, quad.GetValue<double>());
        Assert.Equal(0.1f, quad.GetValue<float>());
        Assert.Throws<InvalidCastException>(() => quad.GetValue<int>());
        Assert.Throws<InvalidCastException>(() => quad.GetValue<Int128>());
        Assert.Throws<InvalidCastException>(() => new XisfProperty("A:B", XisfFloat128.Parse("1e300")).GetValue<float>());
        Assert.Equal(XisfFloat128.Parse("7"), new XisfProperty("A:B", XisfPropertyType.Float128, 7).Value);
        Assert.Equal(XisfFloat128.Parse("0.5"), new XisfProperty("A:B", XisfPropertyType.Float128, 0.5m).Value);

        var complex = new XisfProperty("A:C", XisfPropertyType.Complex128, new Complex(1, -2));
        Assert.Equal(new XisfComplex128(1.0, -2.0), complex.Value);
        Assert.Equal(new Complex(1, -2), (Complex)complex.GetValue<XisfComplex128>());

        // The type follows from the .NET type.
        Assert.Equal(XisfPropertyType.UInt128, new XisfProperty("A:B", UInt128.One).Type);
        Assert.Equal(XisfPropertyType.F128Matrix, new XisfProperty("A:B", new XisfFloat128[1, 1]).Type);
        Assert.Equal(XisfPropertyType.C128Vector, new XisfProperty("A:B", new XisfComplex128[0]).Type);
    }

    [Fact]
    public void Wide_vectors_are_compressed_with_byte_shuffling()
    {
        var file = new XisfFile();
        var values = Enumerable.Range(0, 1000).Select(i => (XisfFloat128)(i * 0.5)).ToArray();
        file.Properties.Set("A:Values", values);
        file.Properties.Set("A:Complex", values.Select(v => new XisfComplex128(v, v)).ToArray());
        using var read = Raw.RoundTrip(file, new XisfWriteOptions { MaxInlineBlockSize = 0, Compression = new XisfCompression(XisfCompressionCodec.Zstd, Shuffle: true) });
        Assert.Equal(values, read.Properties.GetValue<XisfFloat128[]>("A:Values"));
        Assert.Equal(1000, read.Properties.GetValue<XisfComplex128[]>("A:Complex").Length);
        Assert.NotNull(read.Properties.Find("A:Values")!.DataBlock!.Compression);
    }
}
