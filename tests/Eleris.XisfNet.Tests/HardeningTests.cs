using System.IO.Compression;
using System.Text;
using Eleris.XisfNet.Compression;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Hostile files found by the review: each must fail with a precise exception, never crash or exhaust the machine.</summary>
public class HardeningTests
{
    [Fact]
    public void Deeply_nested_XML_is_refused_as_soon_as_it_is_reached()
    {
        var body = new StringBuilder("<Property id=\"A\" type=\"Foo\">");
        for (int i = 0; i < 50_000; i++) body.Append("<a>");
        for (int i = 0; i < 50_000; i++) body.Append("</a>");
        body.Append("</Property>");
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(Raw.File(body.ToString())));
        Assert.Equal("MaxXmlDepth", e.LimitName);
    }

    [Fact]
    public void The_depth_limit_is_an_option_and_nesting_up_to_it_is_accepted()
    {
        // Image is at depth 1, A at 2, B at 3, C at 4.
        byte[] bytes = Raw.File("<Image geometry=\"1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">00<A><B><C/></B></A></Image>");
        Assert.Single(Raw.Read(bytes).Images);
        Assert.Single(Raw.Read(bytes, new XisfReadOptions { MaxXmlDepth = 4 }).Images);
        Assert.Equal("MaxXmlDepth", Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bytes, new XisfReadOptions { MaxXmlDepth = 3 })).LimitName);
    }

    [Fact]
    public void The_blocks_of_a_file_read_whole_share_one_memory_budget()
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal)) zlib.Write(new byte[100_000]);
        byte[] compressed = output.ToArray();
        string Image(int position) =>
            $"<Image geometry=\"100000:1\" sampleFormat=\"UInt8\" location=\"attachment:{position}:{compressed.Length}\" compression=\"zlib:100000\"/>";
        byte[] bytes = Raw.File(Image(4096) + Image(8192) + Image(12288), (4096, compressed), (8192, compressed), (12288, compressed));

        Assert.Equal(3, Raw.Read(bytes).Images.Count);
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bytes, new XisfReadOptions { MaxTotalDecodedBytes = 250_000 }));
        Assert.Equal("MaxTotalDecodedBytes", e.LimitName);

        // Opened lazily, each read is bound by MaxBlockSize only: reading the same image again does not use up a budget.
        using var opened = XisfFile.Open(new MemoryStream(bytes), new XisfReadOptions { MaxTotalDecodedBytes = 250_000 });
        for (int i = 0; i < 5; i++) Assert.Equal(100_000, opened.Images[i % 3].ReadPixels<byte>().Length);

        // Property values count when the file is opened.
        byte[] properties = Raw.File("<Property id=\"A\" type=\"UI8Vector\" length=\"3000\" location=\"attachment:4096:3000\"/>"
            + "<Property id=\"B\" type=\"UI8Vector\" length=\"3000\" location=\"attachment:8192:3000\"/>", (4096, new byte[3000]), (8192, new byte[3000]));
        Assert.Throws<XisfLimitExceededException>(() => XisfFile.Open(new MemoryStream(properties), new XisfReadOptions { MaxTotalDecodedBytes = 5000 }));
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
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Read(bytes, new XisfReadOptions { MaxPixelCount = long.MaxValue }));
    }

    [Fact]
    public void A_geometry_whose_sample_count_overflows_is_refused_at_the_highest_pixel_limit()
    {
        // 2^26 x 2^30 x 256 samples is 2^64, which wraps to 0 in a 64-bit product: checked after the multiplication, it passed the limit,
        // and an image of 0 bytes with huge dimensions was accepted. The product is now checked before each multiplication.
        byte[] bytes = Raw.File("<Image geometry=\"67108864:1073741824:256:1\" sampleFormat=\"UInt8\" location=\"inline:hex\"></Image>");
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bytes, new XisfReadOptions { MaxPixelCount = long.MaxValue / 64 }));
        Assert.Equal("MaxPixelCount", e.LimitName);
    }

    [Fact]
    public void The_dimensions_of_an_image_cannot_be_changed_through_a_cast()
    {
        var image = XisfImage.Create<byte>(new byte[4], 2, 2);
        Assert.IsNotType<int[]>(image.Dimensions);
        Assert.Throws<NotSupportedException>(() => ((IList<int>)image.Dimensions)[0] = 100);
    }

    [Fact]
    public void The_lists_of_the_model_refuse_a_null_where_it_is_added()
    {
        // Issue #43: a null used to be refused by the save only (images), or not at all.
        var file = new XisfFile();
        var image = XisfImage.Create<byte>(new byte[4], 2, 2);
        Assert.Throws<ArgumentNullException>(() => file.Images.Add(null!));
        Assert.Throws<ArgumentNullException>(() => file.Images.Insert(0, null!));
        file.Images.Add(image);
        Assert.Throws<ArgumentNullException>(() => file.Images[0] = null!);
        Assert.Same(image, Assert.Single(file.Images));
        Assert.Throws<ArgumentNullException>(() => file.UnknownElements.Add(null!));
        Assert.Throws<ArgumentNullException>(() => image.FitsKeywords.Add(null!));
        Assert.Throws<ArgumentNullException>(() => image.UnknownElements.Add(null!));
        Assert.Empty(file.UnknownElements);
        Assert.Empty(image.FitsKeywords);
        Assert.Empty(image.UnknownElements);
        Seeds.Save(file);
    }
}
