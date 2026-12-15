using System.IO.Compression;
using System.Text;
using Eleris.XisfNet.Compression;

namespace Eleris.XisfNet.Tests;

/// <summary>Hostile files found by the review: each must fail with a precise exception, never crash or exhaust the machine.</summary>
public class HardeningTests
{
    [Fact]
    public void Deeply_nested_XML_is_refused_before_a_tree_is_built()
    {
        var body = new StringBuilder("<Property id=\"A\" type=\"Foo\">");
        for (int i = 0; i < 50_000; i++) body.Append("<a>");
        for (int i = 0; i < 50_000; i++) body.Append("</a>");
        body.Append("</Property>");
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(Raw.File(body.ToString())));
        Assert.Equal("MaxXmlDepth", e.LimitName);
    }

    [Fact]
    public void Empty_compressed_data_is_refused()
    {
        byte[] bytes = Raw.File("<Image geometry=\"16:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:0\" compression=\"zlib:16\"/>", (2048, Array.Empty<byte>()));
        using var file = XisfFile.Open(new MemoryStream(bytes.Concat(new byte[1]).ToArray()));
        Assert.Throws<XisfCompressionException>(() => file.Images[0].ReadPixels<byte>());
    }

    [Fact]
    public void Sub_block_sizes_that_overflow_are_refused()
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File(
            "<Image geometry=\"2:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:2\" compression=\"zlib:2\" subblocks=\"1,9223372036854775807:1,9223372036854775807\"/>",
            (2048, new byte[2]))));
        Assert.Contains("sub-blocks", e.Message);
    }

    [Theory]
    [InlineData("rows=\"0\" columns=\"3000000000\"")]
    [InlineData("rows=\"3000000000\" columns=\"0\"")]
    public void Matrix_sizes_beyond_an_array_are_refused(string size)
    {
        Assert.Throws<XisfException>(() => Raw.Read(Raw.File($"<Property id=\"A\" type=\"F64Matrix\" {size} location=\"inline:hex\"></Property>")));
    }

    [Fact]
    public void A_compressed_block_announcing_more_than_its_codec_can_produce_is_refused_before_allocation()
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal)) zlib.Write(new byte[10]);
        byte[] compressed = output.ToArray();
        byte[] bytes = Raw.File($"<Image geometry=\"2147483000:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:{compressed.Length}\" compression=\"zlib:2147483000\"/>",
            (2048, compressed));
        using var file = XisfFile.Open(new MemoryStream(bytes));
        var e = Assert.Throws<XisfCompressionException>(() => file.Images[0].ReadPixels<byte>());
        Assert.Contains("cannot decompress", e.Message);
    }

    [Fact]
    public void Names_are_matched_exactly()
    {
        Assert.False(XisfProperty.IsValidId("abc\n"));
        Assert.Throws<XisfException>(() => Raw.Read(Raw.File("<Image geometry=\"1:1\" sampleFormat=\"UInt8,UInt16\" location=\"inline:hex\">00</Image>")));
    }

    [Fact]
    public void The_pixel_limit_cannot_be_raised_to_where_sizes_overflow()
    {
        byte[] bytes = Raw.File("<Image geometry=\"1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">00</Image>");
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Read(bytes, new XisfReadOptions(MaxPixelCount: long.MaxValue)));
    }

    [Fact]
    public void The_dimensions_of_an_image_cannot_be_changed_through_a_cast()
    {
        var image = XisfImage.Create<byte>(new byte[4], 2, 2);
        Assert.IsNotType<int[]>(image.Dimensions);
        Assert.Throws<NotSupportedException>(() => ((IList<int>)image.Dimensions)[0] = 100);
    }

    [Fact]
    public void A_null_image_is_refused_when_saving()
    {
        var file = new XisfFile();
        file.Images.Add(null!);
        Assert.Throws<InvalidOperationException>(() => Raw.Save(file));
    }
}
