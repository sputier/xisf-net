using System.Xml.Linq;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>
/// The forms of the optional elements as PixInsight writes them, checked on 43 files saved by PixInsight (1.8.9 to 1.9.6): the
/// attributes are copied from those files, the data are synthetic. The files themselves are not part of the repository.
/// </summary>
public class PixInsightFormTests
{
    private const string Display =
        "<DisplayFunction m=\"0.003027269849553704:0.002903277054429054:0.0026797940954566:0.5\" " +
        "s=\"0.003533444367349148:0.005070896353572607:0.002828458324074745:0\" h=\"1:1:1:1\" l=\"0:0:0:0\" r=\"1:1:1:1\"/>";

    /// <summary>An ICC profile as PixInsight embeds it: a 128-byte header with the signature acsp, the embedded flag clear.</summary>
    private static byte[] Profile()
    {
        var profile = new byte[300];
        profile[2] = 1; profile[3] = 44; // size 300, big-endian (not checked by the library)
        "acsp"u8.CopyTo(profile.AsSpan(36));
        for (int i = 128; i < profile.Length; i++) profile[i] = (byte)i;
        return profile;
    }

    private static string Image(string children) =>
        "<Image id=\"x\" geometry=\"2:2:1\" sampleFormat=\"UInt8\" bounds=\"0:1\" imageType=\"MasterLight\" colorSpace=\"Gray\" location=\"inline:base64\">AQIDBA==" +
        children + "</Image>";

    [Fact]
    public void The_elements_written_by_PixInsight_are_all_understood()
    {
        byte[] profile = Profile();
        byte[] thumbnail = [1, 2, 3, 4, 5, 6];
        string body =
            "<Metadata><Property id=\"XISF:CreationTime\" type=\"String\">2026-03-15T15:58:38Z</Property>" +
            "<Property id=\"XISF:CreatorApplication\" type=\"String\">PixInsight 1.9.3</Property>" +
            "<Property id=\"XISF:BlockAlignmentSize\" type=\"UInt16\" value=\"4096\"/>" +
            "<Property id=\"XISF:MaxInlineBlockSize\" type=\"UInt16\" value=\"3072\"/></Metadata>" +
            Image("<FITSKeyword name=\"EXPTIME\" value=\"300\" comment=\"\"/>" + Display +
                  "<Resolution horizontal=\"72\" vertical=\"72\" unit=\"inch\"/>" +
                  "<Thumbnail geometry=\"3:2:1\" sampleFormat=\"UInt8\" colorSpace=\"Gray\" location=\"attachment:4096:6\"/>" +
                  $"<ICCProfile location=\"inline:base64\">{Convert.ToBase64String(profile)}</ICCProfile>");
        using var file = Raw.Read(Raw.File(body, (4096, thumbnail)));
        var image = file.Images[0];

        Assert.Empty(image.UnknownElements);
        Assert.Empty(file.UnknownElements);

        var resolution = image.Resolution!;
        Assert.Equal((72.0, 72.0, XisfResolutionUnit.Inch), (resolution.Horizontal, resolution.Vertical, resolution.Unit));

        var display = image.DisplayFunction!;
        Assert.Equal(new XisfChannelValues(0.003027269849553704, 0.002903277054429054, 0.0026797940954566, 0.5), display.Midtones);
        Assert.Equal(new XisfChannelValues(0.003533444367349148, 0.005070896353572607, 0.002828458324074745, 0), display.Shadows);
        Assert.Equal(new XisfChannelValues(1), display.Highlights);
        Assert.Equal(new XisfChannelValues(0), display.LowRange);
        Assert.Equal(new XisfChannelValues(1), display.HighRange);
        Assert.Null(display.Name);

        var thumb = image.Thumbnail!;
        Assert.Equal((3, 2, 1), (thumb.Width, thumb.Height, thumb.ChannelCount));
        Assert.Equal((XisfSampleFormat.UInt8, XisfColorSpace.Gray, XisfPixelStorage.Planar), (thumb.SampleFormat, thumb.ColorSpace, thumb.PixelStorage));
        Assert.Equal(thumbnail, thumb.ReadPixels<byte>());

        Assert.Equal(profile, image.IccProfile!.ToArray());
        Assert.Equal("2026-03-15T15:58:38Z", file.Metadata.GetValue<string>("XISF:CreationTime"));
    }

    [Fact]
    public void An_RGB_thumbnail_without_pixel_storage_is_planar()
    {
        byte[] data = new byte[12];
        using var file = Raw.Read(Raw.File(Image("<Thumbnail geometry=\"2:2:3\" sampleFormat=\"UInt8\" colorSpace=\"RGB\" location=\"attachment:4096:12\"/>"), (4096, data)));
        var thumb = file.Images[0].Thumbnail!;
        Assert.Equal((XisfColorSpace.Rgb, XisfPixelStorage.Planar, 3), (thumb.ColorSpace, thumb.PixelStorage, thumb.ChannelCount));
        Assert.Empty(file.Images[0].UnknownElements);
    }

    [Fact]
    public void A_profile_in_an_attached_block_keeps_its_bytes_and_a_save_only_sets_the_embedded_flag()
    {
        byte[] profile = Profile();
        using var file = Raw.Read(Raw.File(Image("<ICCProfile location=\"attachment:4096:300\"/>"), (4096, profile)));
        Assert.Equal(profile, file.Images[0].IccProfile!.ToArray());
        Assert.Equal(0, file.Images[0].IccProfile!.Data.Span[47] & 1);

        using var saved = Raw.RoundTrip(file);
        byte[] back = saved.Images[0].IccProfile!.ToArray();
        Assert.Equal(1, back[47] & 1);
        back[47] &= 0xFE;
        Assert.Equal(profile, back);
    }

    [Fact]
    public void The_elements_written_by_PixInsight_survive_a_save()
    {
        string body = Image(Display + "<Resolution horizontal=\"72\" vertical=\"72\" unit=\"inch\"/>" +
                            "<Thumbnail geometry=\"2:2:1\" sampleFormat=\"UInt8\" colorSpace=\"Gray\" location=\"attachment:4096:4\"/>");
        using var file = Raw.Read(Raw.File(body, (4096, new byte[] { 9, 8, 7, 6 })));
        using var saved = Raw.RoundTrip(file);
        var a = file.Images[0];
        var b = saved.Images[0];
        var header = XDocument.Parse(Raw.HeaderOf(Seeds.Save(file))).Root!.Elements().Single(e => e.Name.LocalName == "Image");
        var display = header.Elements().Single(e => e.Name.LocalName == "DisplayFunction");
        Assert.Equal("0.003027269849553704:0.002903277054429054:0.0026797940954566:0.5", (string)display.Attribute("m")!);
        Assert.Equal("inch", (string)header.Elements().Single(e => e.Name.LocalName == "Resolution").Attribute("unit")!);
        Assert.Null(header.Elements().Single(e => e.Name.LocalName == "Thumbnail").Attribute("bounds"));
        Assert.Equal(a.Resolution, b.Resolution);
        Assert.Equal(a.DisplayFunction, b.DisplayFunction);
        Assert.Equal(a.Thumbnail!.ReadPixels<byte>(), b.Thumbnail!.ReadPixels<byte>());
        Assert.Empty(b.UnknownElements);
    }
}
