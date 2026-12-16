using System.IO.Compression;
using System.Xml.Linq;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #14: the optional elements of an image: ColorFilterArray, Resolution, DisplayFunction, RGBWorkingSpace, ICCProfile, Thumbnail.</summary>
public class OptionalElementTests
{
    private const string ImageOpen = "<Image geometry=\"2:2:1\" sampleFormat=\"UInt8\" location=\"inline:base64\">AQIDBA==";
    private const string ImageClose = "</Image>";

    private static XisfFile ReadWith(string children, XisfReadOptions? options = null, params (long Position, byte[] Data)[] blocks) =>
        Raw.Read(Raw.File(ImageOpen + children + ImageClose, blocks), options);

    private static XisfException Refused(string children, XisfReadOptions? options = null, params (long Position, byte[] Data)[] blocks) =>
        Assert.Throws<XisfException>(() => ReadWith(children, options, blocks));

    private static XisfImage Saved(XisfImage image, XisfWriteOptions? options = null)
    {
        var file = new XisfFile();
        file.Images.Add(image);
        return Raw.RoundTrip(file, options).Images[0];
    }

    private static XisfImage Gray() => XisfImage.Create<byte>([1, 2, 3, 4], 2, 2);

    private static XElement HeaderOf(XisfImage image, XisfWriteOptions? options = null)
    {
        var file = new XisfFile();
        file.Images.Add(image);
        return XDocument.Parse(Raw.HeaderOf(Seeds.Save(file, options))).Root!.Elements().Single(e => e.Name.LocalName == "Image");
    }

    private static XElement Child(XElement image, string name) => image.Elements().Single(e => e.Name.LocalName == name);

    // ---- ColorFilterArray ----

    [Fact]
    public void A_color_filter_array_is_read()
    {
        using var file = ReadWith("<ColorFilterArray pattern=\"RGGB\" width=\"2\" height=\"2\" name=\"Bayer RGGB\"/>");
        var image = file.Images[0];
        var cfa = image.ColorFilterArray!;
        Assert.Equal("RGGB", cfa.Pattern);
        Assert.Equal((2, 2), (cfa.Width, cfa.Height));
        Assert.Equal("Bayer RGGB", cfa.Name);
        Assert.Equal('G', cfa.FilterAt(1, 0));
        Assert.Equal('B', cfa.FilterAt(1, 1));
        Assert.Empty(image.UnknownElements);
    }

    [Fact]
    public void A_color_filter_array_without_a_name_is_read()
    {
        using var file = ReadWith("<ColorFilterArray pattern=\"RGBWCMY0R\" width=\"3\" height=\"3\"/>");
        Assert.Null(file.Images[0].ColorFilterArray!.Name);
        Assert.Equal('0', file.Images[0].ColorFilterArray!.FilterAt(1, 2));
    }

    [Fact]
    public void A_color_filter_array_is_written_and_round_trips()
    {
        var image = Gray();
        image.ColorFilterArray = new XisfColorFilterArray("GBRG", 2, 2, "GBRG");
        var header = Child(HeaderOf(image), "ColorFilterArray");
        Assert.Equal("GBRG", (string)header.Attribute("pattern")!);
        Assert.Equal("2", (string)header.Attribute("width")!);
        Assert.Equal("GBRG", (string)header.Attribute("name")!);
        Assert.Equal(image.ColorFilterArray, Saved(image).ColorFilterArray);

        image.ColorFilterArray = new XisfColorFilterArray("RGGB", 4, 1);
        Assert.Null(Child(HeaderOf(image), "ColorFilterArray").Attribute("name"));
        Assert.Equal(image.ColorFilterArray, Saved(image).ColorFilterArray);
    }

    [Theory]
    [InlineData("pattern=\"RGG\" width=\"2\" height=\"2\"", "3 filters")]
    [InlineData("pattern=\"RGGBB\" width=\"2\" height=\"2\"", "5 filters")]
    [InlineData("pattern=\"RGXB\" width=\"2\" height=\"2\"", "'X'")]
    [InlineData("pattern=\"rggb\" width=\"2\" height=\"2\"", "'r'")]
    [InlineData("pattern=\"RGGB\" width=\"0\" height=\"2\"", "width")]
    [InlineData("pattern=\"RGGB\" width=\"2\" height=\"-2\"", "height")]
    [InlineData("pattern=\"RGGB\" width=\"two\" height=\"2\"", "width")]
    [InlineData("width=\"2\" height=\"2\"", "pattern attribute is missing")]
    [InlineData("pattern=\"RGGB\" height=\"2\"", "width attribute is missing")]
    [InlineData("pattern=\"RGGB\" width=\"2147483647\" height=\"2147483647\"", "filters")]
    public void A_malformed_color_filter_array_is_refused(string attributes, string expected)
    {
        var e = Refused($"<ColorFilterArray {attributes}/>");
        Assert.Contains(expected, e.Message);
        Assert.Contains("ColorFilterArray", e.Message);
    }

    [Fact]
    public void A_color_filter_array_cannot_be_created_with_a_wrong_pattern()
    {
        Assert.Throws<ArgumentException>(() => new XisfColorFilterArray("RGB", 2, 2));
        Assert.Throws<ArgumentException>(() => new XisfColorFilterArray("RGZB", 2, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new XisfColorFilterArray("", 0, 1));
        Assert.Throws<ArgumentNullException>(() => new XisfColorFilterArray(null!, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new XisfColorFilterArray("R", 1, 1).FilterAt(1, 0));
    }

    // ---- Resolution ----

    [Fact]
    public void A_resolution_is_read()
    {
        using var file = ReadWith("<Resolution horizontal=\"72\" vertical=\"72.5\" unit=\"cm\"/>");
        var resolution = file.Images[0].Resolution!;
        Assert.Equal(72, resolution.Horizontal);
        Assert.Equal(72.5, resolution.Vertical);
        Assert.Equal(XisfResolutionUnit.Centimeter, resolution.Unit);
        Assert.Empty(file.Images[0].UnknownElements);
    }

    [Fact]
    public void A_resolution_without_a_unit_is_in_inches()
    {
        using var file = ReadWith("<Resolution horizontal=\"300\" vertical=\"300\"/>");
        Assert.Equal(XisfResolutionUnit.Inch, file.Images[0].Resolution!.Unit);
    }

    [Fact]
    public void A_resolution_is_written_and_round_trips()
    {
        var image = Gray();
        image.Resolution = new XisfResolution(96.125, 100, XisfResolutionUnit.Centimeter);
        var header = Child(HeaderOf(image), "Resolution");
        Assert.Equal("96.125", (string)header.Attribute("horizontal")!);
        Assert.Equal("100", (string)header.Attribute("vertical")!);
        Assert.Equal("cm", (string)header.Attribute("unit")!);
        Assert.Equal(image.Resolution, Saved(image).Resolution);
        image.Resolution = new XisfResolution(72, 72);
        Assert.Equal("inch", (string)Child(HeaderOf(image), "Resolution").Attribute("unit")!);
    }

    [Theory]
    [InlineData("horizontal=\"-72\" vertical=\"72\"", "horizontal resolution")]
    [InlineData("horizontal=\"72\" vertical=\"0\"", "vertical resolution")]
    [InlineData("horizontal=\"abc\" vertical=\"72\"", "not a finite number")]
    [InlineData("horizontal=\"NaN\" vertical=\"72\"", "not a finite number")]
    [InlineData("horizontal=\"Infinity\" vertical=\"72\"", "not a finite number")]
    [InlineData("horizontal=\"72\" vertical=\"72\" unit=\"mm\"", "'mm'")]
    [InlineData("vertical=\"72\"", "horizontal attribute is missing")]
    [InlineData("horizontal=\"72\"", "vertical attribute is missing")]
    public void A_malformed_resolution_is_refused(string attributes, string expected)
    {
        var e = Refused($"<Resolution {attributes}/>");
        Assert.Contains(expected, e.Message);
        Assert.Contains("Resolution", e.Message);
    }

    [Fact]
    public void A_resolution_cannot_be_created_with_a_wrong_value()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new XisfResolution(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new XisfResolution(1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new XisfResolution(double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new XisfResolution(1, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new XisfResolution(1, 1, (XisfResolutionUnit)9));
    }

    // ---- DisplayFunction ----

    private const string Stf = "m=\"0.25:0.26:0.27:0.28\" s=\"0.01:0.02:0.03:0.04\" h=\"1:0.99:0.98:0.97\" l=\"0:0:0:0\" r=\"1:1:1:1\"";

    [Fact]
    public void A_display_function_is_read()
    {
        using var file = ReadWith($"<DisplayFunction {Stf} name=\"STF\"/>");
        var f = file.Images[0].DisplayFunction!;
        Assert.Equal(new XisfChannelValues(0.25, 0.26, 0.27, 0.28), f.Midtones);
        Assert.Equal(new XisfChannelValues(0.01, 0.02, 0.03, 0.04), f.Shadows);
        Assert.Equal(new XisfChannelValues(1, 0.99, 0.98, 0.97), f.Highlights);
        Assert.Equal(new XisfChannelValues(0), f.LowRange);
        Assert.Equal(new XisfChannelValues(1), f.HighRange);
        Assert.Equal("STF", f.Name);
        Assert.Empty(file.Images[0].UnknownElements);
    }

    [Fact]
    public void A_display_function_is_written_and_round_trips()
    {
        var image = Gray();
        image.DisplayFunction = new XisfDisplayFunction(new XisfChannelValues(0.1, 0.2, 0.3, 0.4), new XisfChannelValues(0.001),
            new XisfChannelValues(0.9), new XisfChannelValues(-0.5), new XisfChannelValues(1.5), "mine");
        var header = Child(HeaderOf(image), "DisplayFunction");
        Assert.Equal("0.1:0.2:0.3:0.4", (string)header.Attribute("m")!);
        Assert.Equal("-0.5:-0.5:-0.5:-0.5", (string)header.Attribute("l")!);
        Assert.Equal("mine", (string)header.Attribute("name")!);
        Assert.Equal(image.DisplayFunction, Saved(image).DisplayFunction);

        image.DisplayFunction = XisfDisplayFunction.Identity;
        Assert.Null(Child(HeaderOf(image), "DisplayFunction").Attribute("name"));
        Assert.Equal(XisfDisplayFunction.Identity, Saved(image).DisplayFunction);
    }

    [Theory]
    [InlineData("m=\"0.5:0.5:0.5\" s=\"0:0:0:0\" h=\"1:1:1:1\" l=\"0:0:0:0\" r=\"1:1:1:1\"", "must hold 4 numbers")]
    [InlineData("m=\"1.5:0.5:0.5:0.5\" s=\"0:0:0:0\" h=\"1:1:1:1\" l=\"0:0:0:0\" r=\"1:1:1:1\"", "'m' must be between 0 and 1")]
    [InlineData("m=\"0.5:0.5:0.5:0.5\" s=\"0:0:0:-0.1\" h=\"1:1:1:1\" l=\"0:0:0:0\" r=\"1:1:1:1\"", "'s' must be between 0 and 1")]
    [InlineData("m=\"0.5:0.5:0.5:0.5\" s=\"0.8:0:0:0\" h=\"0.5:1:1:1\" l=\"0:0:0:0\" r=\"1:1:1:1\"", "cannot be above")]
    [InlineData("m=\"0.5:0.5:0.5:x\" s=\"0:0:0:0\" h=\"1:1:1:1\" l=\"0:0:0:0\" r=\"1:1:1:1\"", "'x'")]
    [InlineData("m=\"0.5:0.5:0.5:0.5\" s=\"0:0:0:0\" h=\"1:1:1:1\" l=\"NaN:0:0:0\" r=\"1:1:1:1\"", "not a finite number")]
    [InlineData("m=\"0.5:0.5:0.5:0.5\" s=\"0:0:0:0\" h=\"1:1:1:1\" l=\"0:0:0:0\"", "r attribute is missing")]
    public void A_malformed_display_function_is_refused(string attributes, string expected)
    {
        var e = Refused($"<DisplayFunction {attributes}/>");
        Assert.Contains(expected, e.Message);
        Assert.Contains("DisplayFunction", e.Message);
    }

    [Fact]
    public void A_display_function_cannot_be_created_with_a_wrong_value()
    {
        var zero = new XisfChannelValues(0);
        var one = new XisfChannelValues(1);
        Assert.Throws<ArgumentException>(() => new XisfDisplayFunction(new XisfChannelValues(2), zero, one, zero, one));
        Assert.Throws<ArgumentException>(() => new XisfDisplayFunction(new XisfChannelValues(0.5), one, zero, zero, one));
        Assert.Throws<ArgumentException>(() => new XisfDisplayFunction(new XisfChannelValues(double.NaN), zero, one, zero, one));
    }

    // ---- RGBWorkingSpace ----

    // The sRGB example of section 11.8: primaries adapted to D50, luminance coefficients relative to D50.
    private const string Srgb = "x=\"0.648431:0.321152:0.155886\" y=\"0.330856:0.597871:0.066044\" Y=\"0.222491:0.716888:0.060621\"";

    [Fact]
    public void A_working_space_with_the_srgb_gamma_is_read()
    {
        using var file = ReadWith($"<RGBWorkingSpace {Srgb} gamma=\"sRGB\" name=\"sRGB IEC61966-2.1\"/>");
        var space = file.Images[0].RgbWorkingSpace!;
        Assert.Equal(new XisfRgbValues(0.648431, 0.321152, 0.155886), space.X);
        Assert.Equal(new XisfRgbValues(0.330856, 0.597871, 0.066044), space.Y);
        Assert.Equal(new XisfRgbValues(0.222491, 0.716888, 0.060621), space.Luminance);
        Assert.True(space.Gamma.IsSrgb);
        Assert.Null(space.Gamma.Exponent);
        Assert.Equal("sRGB IEC61966-2.1", space.Name);
        Assert.Equal(XisfRgbWorkingSpace.Srgb, space);
        Assert.Empty(file.Images[0].UnknownElements);
    }

    [Fact]
    public void A_working_space_with_a_numeric_gamma_is_read()
    {
        using var file = ReadWith($"<RGBWorkingSpace {Srgb} gamma=\"2.2\"/>");
        var space = file.Images[0].RgbWorkingSpace!;
        Assert.False(space.Gamma.IsSrgb);
        Assert.Equal(2.2, space.Gamma.Exponent);
        Assert.Equal("2.2", space.Gamma.ToString());
        Assert.Null(space.Name);
    }

    [Fact]
    public void A_working_space_is_written_and_round_trips()
    {
        var image = Gray();
        image.RgbWorkingSpace = XisfRgbWorkingSpace.Srgb;
        var header = Child(HeaderOf(image), "RGBWorkingSpace");
        Assert.Equal("sRGB", (string)header.Attribute("gamma")!);
        Assert.Equal("0.648431:0.321152:0.155886", (string)header.Attribute("x")!);
        Assert.Equal("0.222491:0.716888:0.060621", (string)header.Attribute("Y")!);
        Assert.Equal(XisfRgbWorkingSpace.Srgb, Saved(image).RgbWorkingSpace);

        image.RgbWorkingSpace = XisfRgbWorkingSpace.FromPrimaries(new XisfRgbValues(0.7347, 0.1596, 0.0366), new XisfRgbValues(0.2653, 0.8404, 0.0001),
            XisfGamma.FromExponent(1.8));
        Assert.Equal("1.8", (string)Child(HeaderOf(image), "RGBWorkingSpace").Attribute("gamma")!);
        Assert.Null(Child(HeaderOf(image), "RGBWorkingSpace").Attribute("name"));
        Assert.Equal(image.RgbWorkingSpace, Saved(image).RgbWorkingSpace);
    }

    [Fact]
    public void The_luminance_coefficients_are_derived_from_the_primaries_and_d50()
    {
        // Section 8.5.4.1: Y is computed from the chromaticities and the D50 white; the Adobe RGB (1998) example of section 11.8.
        var adobe = XisfRgbWorkingSpace.FromPrimaries(new XisfRgbValues(0.648431, 0.230154, 0.155886), new XisfRgbValues(0.330856, 0.701572, 0.066044),
            XisfGamma.FromExponent(2.2), "Adobe RGB (1998)");
        Assert.Equal(new XisfRgbValues(0.311114, 0.625662, 0.063224), adobe.Luminance);
        var srgb = XisfRgbWorkingSpace.FromPrimaries(XisfRgbWorkingSpace.Srgb.X, XisfRgbWorkingSpace.Srgb.Y, XisfGamma.Srgb, "sRGB IEC61966-2.1");
        Assert.Equal(XisfRgbWorkingSpace.Srgb, srgb);

        // A space read with free coefficients (allowed before revision 1) is written with the derived ones.
        var image = Gray();
        image.RgbWorkingSpace = new XisfRgbWorkingSpace(XisfRgbWorkingSpace.Srgb.X, XisfRgbWorkingSpace.Srgb.Y, new XisfRgbValues(0.3, 0.6, 0.1), XisfGamma.Srgb);
        Assert.Equal("0.222491:0.716888:0.060621", (string)Child(HeaderOf(image), "RGBWorkingSpace").Attribute("Y")!);

        // Primaries in a line do not define a working space: refused on creation, and on save.
        var line = new XisfRgbValues(0.2, 0.3, 0.4);
        Assert.Throws<ArgumentException>(() => XisfRgbWorkingSpace.FromPrimaries(line, line, XisfGamma.Srgb));
        image.RgbWorkingSpace = new XisfRgbWorkingSpace(line, line, new XisfRgbValues(0.3, 0.3, 0.4), XisfGamma.Srgb);
        Assert.Throws<InvalidOperationException>(() => HeaderOf(image));
    }

    [Fact]
    public void The_embedded_profile_flag_is_set_on_save()
    {
        // Section 11.7: the embedded profile flag (bit 0 of the flags at byte 44, big-endian) must be 1; nothing else changes.
        byte[] profile = Enumerable.Range(0, 200).Select(i => (byte)(i * 2)).ToArray();
        var image = Gray();
        image.IccProfile = new XisfIccProfile(profile);
        byte[] back = Saved(image).IccProfile!.ToArray();
        Assert.Equal(1, back[47] & 1);
        back[47] &= 0xFE;
        Assert.Equal(profile, back);
        Assert.Equal(0, image.IccProfile.ToArray()[47] & 1); // the profile of the image is not changed

        image.IccProfile = new XisfIccProfile(profile.AsSpan(0, 100));
        Assert.Equal(profile[..100], Saved(image).IccProfile!.ToArray()); // shorter than an ICC header: written as it is
    }

    [Theory]
    [InlineData("gamma=\"0\"", "gamma '0'")]
    [InlineData("gamma=\"-2.2\"", "gamma '-2.2'")]
    [InlineData("gamma=\"NaN\"", "gamma 'NaN'")]
    [InlineData("gamma=\"Infinity\"", "gamma 'Infinity'")]
    [InlineData("gamma=\"adobe\"", "gamma 'adobe'")]
    [InlineData("", "gamma attribute is missing")]
    public void A_working_space_with_an_invalid_gamma_is_refused(string gamma, string expected)
    {
        var e = Refused($"<RGBWorkingSpace {Srgb} {gamma}/>");
        Assert.Contains(expected, e.Message);
        Assert.Contains("RGBWorkingSpace", e.Message);
    }

    [Theory]
    [InlineData("x=\"0.64:0.3\" y=\"0.33:0.6:0.06\" Y=\"0.2:0.7:0.07\"", "x '0.64:0.3' must hold 3 numbers")]
    [InlineData("x=\"0.64:0.3:1.5\" y=\"0.33:0.6:0.06\" Y=\"0.2:0.7:0.07\"", "'x' must be numbers from 0 to 1")]
    [InlineData("x=\"0.64:0.3:0.15\" y=\"0.33:-0.6:0.06\" Y=\"0.2:0.7:0.07\"", "'y' must be numbers from 0 to 1")]
    [InlineData("x=\"0.64:0.3:0.15\" y=\"0.33:0.6:0.06\" Y=\"0.2:0.7:a\"", "'a'")]
    [InlineData("x=\"0.64:0.3:0.15\" y=\"0.33:0.6:0.06\"", "Y attribute is missing")]
    public void A_working_space_with_invalid_chromaticities_is_refused(string attributes, string expected)
    {
        var e = Refused($"<RGBWorkingSpace {attributes} gamma=\"sRGB\"/>");
        Assert.Contains(expected, e.Message);
    }

    [Fact]
    public void A_working_space_cannot_be_created_with_a_wrong_value()
    {
        var ok = new XisfRgbValues(0.1, 0.2, 0.3);
        Assert.Throws<ArgumentException>(() => new XisfRgbWorkingSpace(new XisfRgbValues(2, 0, 0), ok, ok, XisfGamma.Srgb));
        Assert.Throws<ArgumentException>(() => new XisfRgbWorkingSpace(ok, new XisfRgbValues(0, double.NaN, 0), ok, XisfGamma.Srgb));
        Assert.Throws<ArgumentOutOfRangeException>(() => XisfGamma.FromExponent(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => XisfGamma.FromExponent(double.NaN));
        Assert.True(default(XisfGamma).IsSrgb);
    }

    // ---- ICCProfile ----

    /// <summary>Bytes of a profile, with the embedded profile flag (bit 0 of byte 47) set, as section 11.7 requires: a save keeps them as they are.</summary>
    private static byte[] Profile(int length) => Enumerable.Range(0, length).Select(i => (byte)(i == 47 ? 1 : i * 31 + 7)).ToArray();

    [Fact]
    public void An_inline_profile_is_read()
    {
        byte[] profile = Profile(300);
        using var file = ReadWith($"<ICCProfile location=\"inline:base64\">{Convert.ToBase64String(profile)}</ICCProfile>");
        Assert.Equal(profile, file.Images[0].IccProfile!.ToArray());
        Assert.Equal(300, file.Images[0].IccProfile!.Length);
        Assert.Empty(file.Images[0].UnknownElements);
    }

    [Fact]
    public void An_embedded_profile_is_read()
    {
        byte[] profile = Profile(64);
        using var file = ReadWith($"<ICCProfile location=\"embedded\"><Data encoding=\"hex\">{Convert.ToHexString(profile)}</Data></ICCProfile>");
        Assert.Equal(profile, file.Images[0].IccProfile!.Data.ToArray());
    }

    [Fact]
    public void An_attached_profile_is_read_and_its_checksum_verified()
    {
        byte[] profile = Profile(5000);
        string digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(profile)).ToLowerInvariant();
        using var file = ReadWith($"<ICCProfile location=\"attachment:4096:5000\" checksum=\"sha-256:{digest}\"/>", null, (4096, profile));
        Assert.Equal(profile, file.Images[0].IccProfile!.ToArray());

        byte[] damaged = (byte[])profile.Clone();
        damaged[10] ^= 1;
        var e = Assert.Throws<XisfChecksumException>(() =>
            ReadWith($"<ICCProfile location=\"attachment:4096:5000\" checksum=\"sha-256:{digest}\"/>", null, (4096, damaged)));
        Assert.Contains("ICCProfile", e.Message);
    }

    [Fact]
    public void A_compressed_profile_is_read()
    {
        byte[] profile = Profile(2000);
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true)) zlib.Write(profile);
        byte[] compressed = output.ToArray();
        using var file = ReadWith($"<ICCProfile location=\"attachment:4096:{compressed.Length}\" compression=\"zlib:2000\"/>", null, (4096, compressed));
        Assert.Equal(profile, file.Images[0].IccProfile!.ToArray());
    }

    [Fact]
    public async Task A_profile_is_read_by_the_asynchronous_methods_and_when_opened()
    {
        byte[] profile = Profile(5000);
        var image = Gray();
        image.IccProfile = new XisfIccProfile(profile);
        var file = new XisfFile();
        file.Images.Add(image);
        byte[] bytes = Seeds.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0, ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });

        using (var opened = await XisfFile.OpenAsync(new MemoryStream(bytes)))
            Assert.Equal(profile, opened.Images[0].IccProfile!.ToArray());
        using (var opened = XisfFile.Open(new MemoryStream(bytes)))
            Assert.Equal(profile, opened.Images[0].IccProfile!.ToArray());
        using (var read = await XisfFile.ReadAsync(new MemoryStream(bytes)))
            Assert.Equal(profile, read.Images[0].IccProfile!.ToArray());
    }

    [Fact]
    public void A_profile_is_written_inline_or_attached_and_round_trips()
    {
        var image = Gray();
        image.IccProfile = new XisfIccProfile(Profile(100));
        var small = Child(HeaderOf(image), "ICCProfile");
        Assert.StartsWith("inline:base64", (string)small.Attribute("location")!);
        Assert.Equal(image.IccProfile.ToArray(), Saved(image).IccProfile!.ToArray());

        image.IccProfile = new XisfIccProfile(Profile(10_000));
        Assert.StartsWith("attachment:", (string)Child(HeaderOf(image), "ICCProfile").Attribute("location")!);
        Assert.Equal(image.IccProfile.ToArray(), Saved(image, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1 }).IccProfile!.ToArray());
    }

    [Fact]
    public void A_profile_over_the_block_size_limit_is_refused_before_it_is_read()
    {
        byte[] profile = Profile(5000);
        var e = Assert.Throws<XisfLimitExceededException>(() =>
            ReadWith("<ICCProfile location=\"attachment:4096:5000\"/>", new XisfReadOptions { MaxBlockSize = 4999 }, (4096, profile)));
        Assert.Equal("MaxBlockSize", e.LimitName);
        Assert.Contains("ICCProfile", e.Message);

        var inline = Assert.Throws<XisfLimitExceededException>(() =>
            ReadWith($"<ICCProfile location=\"inline:base64\">{Convert.ToBase64String(profile)}</ICCProfile>", new XisfReadOptions { MaxBlockSize = 100 }));
        Assert.Equal("MaxBlockSize", inline.LimitName);
    }

    [Fact]
    public void A_profile_counts_against_the_memory_budget()
    {
        byte[] profile = Profile(5000);
        var e = Assert.Throws<XisfLimitExceededException>(() =>
            ReadWith("<ICCProfile location=\"attachment:4096:5000\"/>", new XisfReadOptions { MaxTotalDecodedBytes = 4000 }, (4096, profile)));
        Assert.Equal("MaxTotalDecodedBytes", e.LimitName);
    }

    [Fact]
    public void A_malformed_profile_is_refused()
    {
        Assert.Contains("no location", Refused("<ICCProfile/>").Message);
        Assert.Contains("no data", Refused("<ICCProfile location=\"inline:base64\"></ICCProfile>").Message);
        Assert.Contains("ICCProfile", Refused("<ICCProfile location=\"inline:base64\">!!!</ICCProfile>").Message);
        Assert.Contains("beyond the end", Refused("<ICCProfile location=\"attachment:4096:99999\"/>", null, (4096, new byte[10])).Message);
        Assert.Contains("ICCProfile", Refused("<ICCProfile location=\"nowhere\"/>").Message);
        Assert.Contains("digest", Refused("<ICCProfile location=\"attachment:4096:10\" checksum=\"sha-256:abc\"/>", null, (4096, new byte[10])).Message);
    }

    [Fact]
    public void A_profile_cannot_be_created_empty()
    {
        Assert.Throws<ArgumentException>(() => new XisfIccProfile(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void A_profile_does_not_share_its_bytes_with_the_array_it_was_made_from()
    {
        byte[] source = Profile(10);
        var profile = new XisfIccProfile((ReadOnlySpan<byte>)source);
        source[0] ^= 0xFF;
        Assert.NotEqual(source[0], profile.Data.Span[0]);
        profile.ToArray()[1] ^= 0xFF;
        Assert.Equal(Profile(10), profile.ToArray());
    }

    // ---- Thumbnail ----

    private const string ThumbnailBase64 = "AQIDBAUG";

    [Fact]
    public void A_thumbnail_is_read()
    {
        using var file = ReadWith(
            $"<Thumbnail geometry=\"2:1:3\" sampleFormat=\"UInt8\" colorSpace=\"RGB\" pixelStorage=\"Normal\" location=\"inline:base64\">{ThumbnailBase64}</Thumbnail>");
        var thumbnail = file.Images[0].Thumbnail!;
        Assert.Equal((2, 1, 3), (thumbnail.Width, thumbnail.Height, thumbnail.ChannelCount));
        Assert.Equal(XisfSampleFormat.UInt8, thumbnail.SampleFormat);
        Assert.Equal(XisfColorSpace.Rgb, thumbnail.ColorSpace);
        Assert.Equal(XisfPixelStorage.Normal, thumbnail.PixelStorage);
        Assert.Equal(6, thumbnail.SampleCount);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6 }, thumbnail.ReadPixels<byte>());
        Assert.Null(thumbnail.Bounds);
        Assert.Empty(file.Images[0].UnknownElements);
    }

    [Fact]
    public void A_thumbnail_defaults_to_a_planar_gray_image()
    {
        using var file = ReadWith("<Thumbnail geometry=\"2:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">0aff</Thumbnail>");
        var thumbnail = file.Images[0].Thumbnail!;
        Assert.Equal(XisfColorSpace.Gray, thumbnail.ColorSpace);
        Assert.Equal(XisfPixelStorage.Planar, thumbnail.PixelStorage);
    }

    [Fact]
    public void A_big_endian_16_bit_thumbnail_is_read_with_its_bounds()
    {
        using var file = ReadWith(
            "<Thumbnail geometry=\"2:1:1\" sampleFormat=\"UInt16\" bounds=\"0:65535\" byteOrder=\"big\" location=\"inline:hex\">01020304</Thumbnail>");
        var thumbnail = file.Images[0].Thumbnail!;
        Assert.Equal(new ushort[] { 0x0102, 0x0304 }, thumbnail.ReadPixels<ushort>());
        Assert.Equal(new XisfBounds(0, 65535), thumbnail.Bounds);
    }

    [Fact]
    public void An_attached_compressed_thumbnail_is_read()
    {
        byte[] pixels = Enumerable.Range(0, 30 * 20 * 3).Select(i => (byte)(i / 7)).ToArray();
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true)) zlib.Write(pixels);
        byte[] compressed = output.ToArray();
        using var file = ReadWith(
            $"<Thumbnail geometry=\"30:20:3\" sampleFormat=\"UInt8\" colorSpace=\"RGB\" location=\"attachment:4096:{compressed.Length}\" compression=\"zlib:{pixels.Length}\"/>",
            null, (4096, compressed));
        Assert.Equal(pixels, file.Images[0].Thumbnail!.ReadPixels<byte>());
    }

    [Fact]
    public void A_thumbnail_is_written_and_round_trips_for_each_format_and_layout()
    {
        foreach (var storage in new[] { XisfPixelStorage.Planar, XisfPixelStorage.Normal })
        {
            var image = Gray();
            byte[] bytes = [10, 20, 30, 40, 50, 60];
            image.Thumbnail = XisfThumbnail.Create<byte>(bytes, 2, 1, 3, layout: storage);
            var back = Saved(image).Thumbnail!;
            Assert.Equal(bytes, back.ReadPixels<byte>());
            Assert.Equal(storage, back.PixelStorage);
            Assert.Equal(XisfColorSpace.Rgb, back.ColorSpace);
            Assert.Equal(XisfSampleFormat.UInt8, back.SampleFormat);

            ushort[] words = [1000, 2000, 65535, 0];
            image.Thumbnail = XisfThumbnail.Create<ushort>(words, 2, 2, colorSpace: XisfColorSpace.Gray, layout: storage);
            image.Thumbnail.Bounds = new XisfBounds(0, 65535);
            var wordsBack = Saved(image).Thumbnail!;
            Assert.Equal(words, wordsBack.ReadPixels<ushort>());
            // Section 11.12: a thumbnail has no bounds attribute; bounds read from a file are not written back.
            Assert.Null(wordsBack.Bounds);
        }
    }

    [Fact]
    public void A_thumbnail_is_written_inline_attached_and_compressed()
    {
        var image = Gray();
        byte[] big = Enumerable.Range(0, 64 * 64).Select(i => (byte)(i / 64)).ToArray();
        image.Thumbnail = XisfThumbnail.Create<byte>(big, 64, 64);
        Assert.StartsWith("attachment:", (string)Child(HeaderOf(image), "Thumbnail").Attribute("location")!);
        Assert.Equal(big, Saved(image).Thumbnail!.ReadPixels<byte>());

        var compressed = Child(HeaderOf(image, new XisfWriteOptions { Compression = XisfCompression.Zlib }), "Thumbnail");
        // Compressed small enough to be in the header: embedded (a thumbnail cannot be inline), the compression on its Data element.
        Assert.Equal("embedded", (string)compressed.Attribute("location")!);
        Assert.StartsWith("zlib:", (string)compressed.Elements().Single(e => e.Name.LocalName == "Data").Attribute("compression")!);
        Assert.Equal(big, Saved(image, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256, Compression = XisfCompression.Zlib }).Thumbnail!.ReadPixels<byte>());

        image.Thumbnail = XisfThumbnail.Create<byte>([1, 2, 3, 4], 2, 2);
        Assert.Equal("embedded", (string)Child(HeaderOf(image), "Thumbnail").Attribute("location")!);
    }

    [Fact]
    public void A_thumbnail_keeps_its_attributes_in_the_header()
    {
        var image = Gray();
        image.Thumbnail = XisfThumbnail.Create<ushort>([1, 2, 3, 4, 5, 6], 2, 1, 3, layout: XisfPixelStorage.Normal);
        var header = Child(HeaderOf(image), "Thumbnail");
        Assert.Equal("2:1:3", (string)header.Attribute("geometry")!);
        Assert.Equal("UInt16", (string)header.Attribute("sampleFormat")!);
        Assert.Equal("RGB", (string)header.Attribute("colorSpace")!);
        Assert.Equal("Normal", (string)header.Attribute("pixelStorage")!);
    }

    [Theory]
    [InlineData("geometry=\"2:1\" sampleFormat=\"UInt8\"", "two dimensions")]
    [InlineData("geometry=\"2:2:1:1\" sampleFormat=\"UInt8\"", "two dimensions")]
    [InlineData("geometry=\"0:1:1\" sampleFormat=\"UInt8\"", "positive integer")]
    [InlineData("geometry=\"a:1:1\" sampleFormat=\"UInt8\"", "positive integer")]
    [InlineData("geometry=\"2:1:1\" sampleFormat=\"Float32\"", "UInt8 or UInt16")]
    [InlineData("geometry=\"2:1:1\" sampleFormat=\"UInt32\"", "UInt8 or UInt16")]
    [InlineData("geometry=\"2:1:1\" sampleFormat=\"nothing\"", "UInt8 or UInt16")]
    [InlineData("sampleFormat=\"UInt8\"", "geometry attribute is missing")]
    [InlineData("geometry=\"2:1:1\"", "sampleFormat attribute is missing")]
    [InlineData("geometry=\"2:1:2\" sampleFormat=\"UInt8\" colorSpace=\"RGB\"", "needs at least 3 channels")]
    [InlineData("geometry=\"2:1:1\" sampleFormat=\"UInt8\" colorSpace=\"HSV\"", "'HSV'")]
    [InlineData("geometry=\"2:1:1\" sampleFormat=\"UInt8\" pixelStorage=\"Zigzag\"", "'Zigzag'")]
    [InlineData("geometry=\"2:1:1\" sampleFormat=\"UInt8\" bounds=\"0\"", "lower:upper")]
    [InlineData("geometry=\"2:1:1\" sampleFormat=\"UInt8\" bounds=\"0:inf\"", "lower:upper")]
    public void A_malformed_thumbnail_is_refused(string attributes, string expected)
    {
        var e = Refused($"<Thumbnail {attributes} location=\"inline:hex\">0a0b</Thumbnail>");
        Assert.Contains(expected, e.Message);
        Assert.Contains("Thumbnail", e.Message);
    }

    [Fact]
    public void A_thumbnail_whose_block_does_not_match_its_geometry_is_refused()
    {
        var e = Refused("<Thumbnail geometry=\"2:2:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">0a0b</Thumbnail>");
        Assert.Contains("needs 4 bytes", e.Message);
        Assert.Contains("holds 2", e.Message);

        Assert.Contains("needs 8 bytes", Refused("<Thumbnail geometry=\"2:2:1\" sampleFormat=\"UInt16\" location=\"inline:hex\">0a0b0c0d</Thumbnail>").Message);
        Assert.Contains("no location", Refused("<Thumbnail geometry=\"2:2:1\" sampleFormat=\"UInt8\"/>").Message);
    }

    [Fact]
    public void A_thumbnail_too_large_for_the_limits_is_refused_before_its_data_is_read()
    {
        // A 100000 x 100000 thumbnail announces 10 GB: refused by the geometry alone.
        string huge = "<Thumbnail geometry=\"100000:100000:1\" sampleFormat=\"UInt16\" location=\"attachment:4096:10\"/>";
        var e = Assert.Throws<XisfLimitExceededException>(() => ReadWith(huge, null, (4096, new byte[10])));
        Assert.Contains("Thumbnail", e.Message);
        Assert.Equal("MaxBlockSize", Assert.Throws<XisfLimitExceededException>(() =>
            ReadWith("<Thumbnail geometry=\"40:40:1\" sampleFormat=\"UInt16\" location=\"attachment:4096:3200\"/>", new XisfReadOptions { MaxBlockSize = 3000 }, (4096, new byte[3200]))).LimitName);
        Assert.Equal("MaxPixelCount", Assert.Throws<XisfLimitExceededException>(() =>
            ReadWith("<Thumbnail geometry=\"40:40:1\" sampleFormat=\"UInt8\" location=\"attachment:4096:1600\"/>", new XisfReadOptions { MaxPixelCount = 1000 }, (4096, new byte[1600]))).LimitName);
        Assert.Equal("MaxPixelCount", Assert.Throws<XisfLimitExceededException>(() =>
            ReadWith("<Thumbnail geometry=\"2147483647:2147483647:2147483647\" sampleFormat=\"UInt8\" location=\"inline:hex\">00</Thumbnail>")).LimitName);
    }

    [Fact]
    public void A_thumbnail_cannot_be_created_with_a_wrong_geometry_or_type()
    {
        Assert.Throws<ArgumentException>(() => XisfThumbnail.Create<byte>([1, 2, 3], 2, 2));
        Assert.Throws<ArgumentException>(() => XisfThumbnail.Create<float>([1f, 2f, 3f, 4f], 2, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => XisfThumbnail.Create<byte>([1], 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => XisfThumbnail.Create<byte>([1], 1, 1, 0));
        Assert.Throws<ArgumentException>(() => XisfThumbnail.Create<byte>([1, 2], 1, 1, 2, XisfColorSpace.Rgb));
        Assert.Throws<InvalidOperationException>(() => XisfThumbnail.Create<byte>([1], 1, 1).ReadPixels<ushort>());
    }

    [Fact]
    public void A_thumbnail_larger_than_1024_pixels_is_read_but_not_created_or_saved()
    {
        // Section 11.12: "Its width and height should not be greater than 1024 pixels."
        Assert.Equal(1024, XisfThumbnail.Create<byte>(new byte[1024], 1024, 1).Width);
        Assert.Throws<ArgumentOutOfRangeException>(() => XisfThumbnail.Create<byte>(new byte[1025], 1025, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => XisfThumbnail.Create<byte>(new byte[1025], 1, 1025));

        using var file = ReadWith($"<Thumbnail geometry=\"1025:1:1\" sampleFormat=\"UInt8\" location=\"inline:base64\">{Convert.ToBase64String(new byte[1025])}</Thumbnail>");
        Assert.Equal(1025, file.Images[0].Thumbnail!.Width);
        var error = Assert.Throws<InvalidOperationException>(() => Seeds.Save(file));
        Assert.Contains("11.12", error.Message);
        file.Images[0].Thumbnail = null;
        Seeds.Save(file);
    }

    // ---- All together ----

    [Fact]
    public void Every_element_is_read_and_written_together_with_the_properties_and_unknown_elements()
    {
        byte[] profile = Profile(5000);
        string children = "<FITSKeyword name=\"OBJECT\" value=\"'M42'\" comment=\"\"/><Property id=\"A:B\" type=\"Int32\" value=\"5\"/>"
            + "<ColorFilterArray pattern=\"RGGB\" width=\"2\" height=\"2\"/><Resolution horizontal=\"72\" vertical=\"72\"/>"
            + $"<DisplayFunction {Stf}/><RGBWorkingSpace {Srgb} gamma=\"sRGB\"/>"
            + "<ICCProfile location=\"attachment:4096:5000\"/>"
            + "<Thumbnail geometry=\"2:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">0a0b</Thumbnail><Resolution horizontal=\"300\" vertical=\"300\"/>";
        using var file = ReadWith(children, null, (4096, profile));
        var image = file.Images[0];
        Assert.NotNull(image.ColorFilterArray);
        Assert.NotNull(image.Resolution);
        Assert.NotNull(image.DisplayFunction);
        Assert.NotNull(image.RgbWorkingSpace);
        Assert.NotNull(image.IccProfile);
        Assert.NotNull(image.Thumbnail);
        Assert.Equal("Resolution", Assert.Single(image.UnknownElements).Name.LocalName);

        using var saved = Raw.RoundTrip(file, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
        var back = saved.Images[0];
        Assert.Equal(image.ColorFilterArray, back.ColorFilterArray);
        Assert.Equal(image.Resolution, back.Resolution);
        Assert.Equal(image.DisplayFunction, back.DisplayFunction);
        Assert.Equal(image.RgbWorkingSpace, back.RgbWorkingSpace);
        Assert.Equal(profile, back.IccProfile!.ToArray());
        Assert.Equal(new byte[] { 10, 11 }, back.Thumbnail!.ReadPixels<byte>());
        Assert.Equal("Resolution", Assert.Single(back.UnknownElements).Name.LocalName);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, back.ReadPixels<byte>());
        Assert.Equal(5, back.Properties.GetValue<int>("A:B"));
        Assert.Single(back.FitsKeywords);
    }

    [Fact]
    public void An_opened_file_with_every_element_is_saved_over_itself()
    {
        using var folder = new TempFolder();
        var image = XisfImage.Create<ushort>(Enumerable.Range(0, 64 * 64).Select(i => (ushort)i).ToArray(), 64, 64);
        image.ColorFilterArray = new XisfColorFilterArray("RGGB", 2, 2);
        image.IccProfile = new XisfIccProfile(Profile(3000));
        image.Thumbnail = XisfThumbnail.Create<byte>(new byte[16 * 16], 16, 16);
        var created = new XisfFile();
        created.Images.Add(image);
        created.Save(folder.File("a.xisf"));

        using (var opened = XisfFile.Open(folder.File("a.xisf")))
            opened.Save(folder.File("a.xisf"));
        using var again = XisfFile.Read(folder.File("a.xisf"));
        Assert.Equal(image.ColorFilterArray, again.Images[0].ColorFilterArray);
        Assert.Equal(Profile(3000), again.Images[0].IccProfile!.ToArray());
        Assert.Equal(256, again.Images[0].Thumbnail!.SampleCount);
    }

    [Fact]
    public void A_second_element_of_the_same_kind_is_kept_as_an_unknown_element()
    {
        using var file = ReadWith("<Resolution horizontal=\"72\" vertical=\"72\"/><Resolution horizontal=\"96\" vertical=\"96\"/>");
        Assert.Equal(72, file.Images[0].Resolution!.Horizontal);
        Assert.Equal("96", (string)Assert.Single(file.Images[0].UnknownElements).Attribute("horizontal")!);
        var back = Raw.RoundTrip(file).Images[0];
        Assert.Equal(72, back.Resolution!.Horizontal);
        Assert.Single(back.UnknownElements);
    }

    [Fact]
    public void A_profile_or_thumbnail_with_a_codec_that_is_not_available_stays_unknown_with_its_block()
    {
        byte[] data = Profile(5000);
        using var file = ReadWith(
            "<ICCProfile location=\"attachment:4096:5000\" compression=\"lzma:9000\"/>"
            + "<Thumbnail geometry=\"2:2:1\" sampleFormat=\"UInt8\" location=\"attachment:12288:10\" compression=\"foo:4\"/>",
            null, (4096, data), (12288, new byte[10]));
        var image = file.Images[0];
        Assert.Null(image.IccProfile);
        Assert.Null(image.Thumbnail);
        Assert.Equal(2, image.UnknownElements.Count);
        var saved = Seeds.Save(file);
        var root = XDocument.Parse(Raw.HeaderOf(saved)).Root!.Elements().Single(e => e.Name.LocalName == "Image");
        string[] parts = ((string)Child(root, "ICCProfile").Attribute("location")!).Split(':');
        Assert.Equal(data, saved.AsSpan(int.Parse(parts[1]), int.Parse(parts[2])).ToArray());
    }

    [Fact]
    public void Inverted_thumbnail_bounds_are_refused_and_long_values_are_cut_in_messages()
    {
        Assert.Contains("below", Refused("<Thumbnail geometry=\"1:1:1\" sampleFormat=\"UInt8\" bounds=\"5:1\" location=\"inline:hex\">0a</Thumbnail>").Message);
        Assert.Throws<ArgumentException>(() => XisfThumbnail.Create<byte>([1], 1, 1).Bounds = new XisfBounds(2, 1));
        var e = Refused($"<Resolution horizontal=\"{new string('9', 100000)}x\" vertical=\"1\"/>");
        Assert.True(e.Message.Length < 500);
    }

    // ---- What this version does not interpret stays as it was ----

    [Theory]
    [InlineData("<ColorFilterArray pattern=\"RGGB\" width=\"2\" height=\"2\" future=\"1\"/>")]
    [InlineData("<Resolution horizontal=\"72\" vertical=\"72\" dpi=\"72\"/>")]
    [InlineData("<DisplayFunction m=\"1\" s=\"1\" h=\"1\" l=\"1\" r=\"1\" other=\"2\"/>")]
    [InlineData("<RGBWorkingSpace x=\"1\" y=\"1\" Y=\"1\" gamma=\"2\" other=\"2\"/>")]
    [InlineData("<ICCProfile location=\"inline:hex\" description=\"x\">0a0b</ICCProfile>")]
    [InlineData("<Thumbnail geometry=\"2:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\" id=\"t\">0a0b</Thumbnail>")]
    public void An_element_with_something_unknown_is_kept_as_an_unknown_element_and_written_back(string element)
    {
        using var file = ReadWith(element);
        var image = file.Images[0];
        Assert.Null(image.ColorFilterArray);
        Assert.Null(image.Resolution);
        Assert.Null(image.DisplayFunction);
        Assert.Null(image.RgbWorkingSpace);
        Assert.Null(image.IccProfile);
        Assert.Null(image.Thumbnail);
        var kept = Assert.Single(image.UnknownElements);

        var back = HeaderOf(Raw.RoundTrip(file).Images[0]);
        Assert.True(XNode.DeepEquals(Normalize(kept), Normalize(Child(back, kept.Name.LocalName))), "The unknown element is written back as it was.");
    }

    [Fact]
    public void An_element_with_a_child_that_XISF_does_not_define_is_read_but_not_saved()
    {
        // Section 9.5 (revision 1): "core elements shall not contain XML elements not defined by this specification".
        using var file = ReadWith("<Resolution horizontal=\"72\" vertical=\"72\"><Extra/></Resolution>");
        Assert.Null(file.Images[0].Resolution);
        var error = Assert.Throws<InvalidOperationException>(() => Seeds.Save(file));
        Assert.Contains("'Extra'", error.Message);
        Assert.Contains("9.5", error.Message);
        file.Images[0].UnknownElements.Clear();
        Seeds.Save(file);
    }

    [Theory]
    [InlineData("<ICCProfile location=\"path(@header_dir/profile.icc)\"/>")]
    [InlineData("<Thumbnail geometry=\"2:1:1\" sampleFormat=\"UInt8\" location=\"url(https://example.org/t.bin)\"/>")]
    public void An_element_with_an_external_block_is_kept_but_not_saved_in_a_monolithic_file(string element)
    {
        // Section 10.2: external blocks "shall not occur in a monolithic XISF file". A distributed unit writes the element back.
        using var file = ReadWith(element);
        var kept = Assert.Single(file.Images[0].UnknownElements);
        Assert.Contains("10.2", Assert.Throws<InvalidOperationException>(() => Seeds.Save(file)).Message);
        Assert.Contains("10.2", Assert.Throws<InvalidOperationException>(() => file.SaveAsync(new MemoryStream()).GetAwaiter().GetResult()).Message);

        using var folder = new TempFolder();
        string header = Path.Combine(folder.Path, "unit.xish");
        file.SaveDistributed(header);
        var back = XDocument.Parse(File.ReadAllText(header)).Root!.Descendants().Single(e => e.Name.LocalName == kept.Name.LocalName);
        Assert.Equal((string?)kept.Attribute("location"), (string?)back.Attribute("location"));
    }

    [Theory]
    [InlineData("<ColorFilterArray pattern=\"RGGB\" width=\"2\" height=\"2\"/>", "ColorFilterArray")]
    [InlineData("<Thumbnail geometry=\"1:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">0a</Thumbnail>", "Thumbnail")]
    public void A_thumbnail_with_a_child_that_section_11_12_forbids_is_read_but_not_saved(string child, string name)
    {
        using var file = ReadWith($"<Thumbnail geometry=\"2:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">0a0b{child}</Thumbnail>");
        Assert.Null(file.Images[0].Thumbnail);
        var error = Assert.Throws<InvalidOperationException>(() => Seeds.Save(file));
        Assert.Contains(name, error.Message);
        Assert.Contains("11.12", error.Message);
    }

    [Fact]
    public void The_hexadecimal_blocks_of_an_unknown_element_are_written_in_lowercase()
    {
        // Section 10.3: "a lowercase hexadecimal representation shall be used".
        using var file = ReadWith("<Thumbnail geometry=\"2:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\" id=\"t\">0A0B</Thumbnail>");
        Assert.Single(file.Images[0].UnknownElements);
        var back = HeaderOf(Raw.RoundTrip(file).Images[0]);
        Assert.Equal("0a0b", Child(back, "Thumbnail").Value);
    }

    private static XElement Normalize(XElement e)
    {
        var copy = new XElement(e);
        foreach (var x in copy.DescendantsAndSelf())
            x.Name = XNamespace.None + x.Name.LocalName;
        foreach (var x in copy.DescendantsAndSelf().ToList())
            if (x.Attribute("xmlns") is { } ns) ns.Remove();
        return copy;
    }

    [Fact]
    public void Elements_of_a_foreign_namespace_are_not_interpreted()
    {
        using var file = ReadWith("<Resolution xmlns=\"urn:other\" horizontal=\"72\" vertical=\"72\"/>");
        Assert.Null(file.Images[0].Resolution);
        Assert.Single(file.Images[0].UnknownElements);
    }

    [Fact]
    public void An_image_without_optional_elements_has_none()
    {
        using var file = ReadWith("");
        var image = file.Images[0];
        Assert.Null(image.ColorFilterArray);
        Assert.Null(image.Resolution);
        Assert.Null(image.DisplayFunction);
        Assert.Null(image.RgbWorkingSpace);
        Assert.Null(image.IccProfile);
        Assert.Null(image.Thumbnail);
        var header = HeaderOf(Raw.RoundTrip(file).Images[0]);
        foreach (string name in new[] { "ColorFilterArray", "Resolution", "DisplayFunction", "RGBWorkingSpace", "ICCProfile", "Thumbnail" })
            Assert.DoesNotContain(header.Elements(), e => e.Name.LocalName == name);
    }
}
