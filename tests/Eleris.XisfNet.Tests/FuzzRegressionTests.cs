using System.Text;
using Eleris.XisfNet.Compression;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>
/// Issue #29: the bugs found by the fuzzer, each with the smallest file that showed it. The minimised inputs themselves are in
/// tests/Eleris.XisfNet.Fuzzing/Corpus/regressions and run with FuzzingTests.
/// </summary>
public class FuzzRegressionTests
{
    [Fact]
    public void An_invalid_byte_in_the_xml_declaration_is_an_XisfException()
    {
        // Found with the untrusted limits (issue #40): the XML reader of .NET threw an ArgumentOutOfRangeException from its encoding switch.
        byte[] header = [.. "<?xml version=\"1.0"u8, 0xA2, .. " encoding="u8, 0x83, .. "UTF-8\"?>"u8];
        Assert.Throws<XisfException>(() => XisfFile.Read(new MemoryStream(header)));
        Assert.Throws<XisfException>(() => XisfFile.Open(new MemoryStream(header)));
    }

    [Fact]
    public void A_message_that_quotes_a_huge_value_is_shortened_in_the_middle()
    {
        string format = "A" + new string('x', 100_000) + "Z";
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File($"<Image geometry=\"1:1\" sampleFormat=\"{format}\" location=\"inline:hex\">00</Image>")));
        Assert.True(e.Message.Length <= XisfException.MaxMessageLength, $"{e.Message.Length} characters");
        Assert.StartsWith("Image 0: the sample format 'Axxx", e.Message);
        Assert.EndsWith("xxZ' is not a format of XISF 1.0.", e.Message);
        Assert.Contains("characters ...]", e.Message);
    }

    [Fact]
    public void A_message_cannot_forge_lines_in_a_log()
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File(
            "<Image geometry=\"1:1\" sampleFormat=\"UInt8&#xA;ERROR forged line&#xD;\" location=\"inline:hex\">00</Image>")));
        Assert.DoesNotContain('\n', e.Message);
        Assert.DoesNotContain('\r', e.Message);
        Assert.Contains("UInt8\\u000aERROR forged line\\u000d", e.Message);
    }

    [Fact]
    public void A_message_escapes_separators_and_bidirectional_overrides_and_never_splits_a_surrogate_pair()
    {
        var e = new XisfException("a\u2028b\u2029c\u202Ed\u200Be");
        Assert.Equal("a\\u2028b\\u2029c\\u202ed\\u200be", e.Message);
        Assert.Equal("lone \\ud800 high", new XisfException("lone \ud800 high").Message);

        // A long message is cut after its first 640 characters: a pair that straddles the cut stays whole or goes whole.
        string pair = "\U0001F600";
        var cut = new XisfException(new string('a', 639) + pair + new string('b', 5000));
        Assert.True(cut.Message.Length <= XisfException.MaxMessageLength);
        for (int i = 0; i < cut.Message.Length; i++)
        {
            if (char.IsHighSurrogate(cut.Message[i])) Assert.True(i + 1 < cut.Message.Length && char.IsLowSurrogate(cut.Message[i + 1]));
            if (char.IsLowSurrogate(cut.Message[i])) Assert.True(i > 0 && char.IsHighSurrogate(cut.Message[i - 1]));
        }
    }

    [Fact]
    public void The_kinds_left_out_are_matched_with_or_without_namespace()
    {
        // The first Thumbnail has no namespace, the second the XISF one: the reader takes both for the same kind, so must the writer.
        byte[] bytes = Seeds.Monolithic(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><xisf version=\"1.0\"><Image geometry=\"2:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">0102"
            + "<Thumbnail><ICCProfile location=\"attachment:4096:1000000\"/></Thumbnail>"
            + $"<Thumbnail xmlns=\"{Raw.Ns}\"/></Image></xisf>");
        using var again = Raw.RoundTrip(Raw.Read(bytes));
        Assert.Null(again.Images[0].Thumbnail);
        Assert.Empty(again.Images[0].UnknownElements);
    }

    [Fact]
    public void The_subclasses_bound_their_messages_too()
    {
        var limit = new XisfLimitExceededException(new string('m', 5000), "MaxHeaderSize");
        Assert.True(limit.Message.Length <= XisfException.MaxMessageLength);
        Assert.Equal("MaxHeaderSize", limit.LimitName);
        var external = new XisfExternalBlockException("a\nb", "path(x)");
        Assert.Equal("a\\u000ab", external.Message);
        Assert.Equal("short message", new XisfException("short message").Message);
    }

    [Fact]
    public void A_stray_Data_element_does_not_hide_the_block_written_for_an_embedded_image()
    {
        // The pixels are attached; the Data child means nothing there and is kept as an unknown element. Saved with the pixels small enough
        // to be embedded, the writer adds the Data element of the block: the stray one must not be read in its place.
        byte[] pixels = Enumerable.Range(0, 25).Select(i => (byte)i).ToArray();
        byte[] bytes = Raw.File("<Image geometry=\"5:5:1\" sampleFormat=\"UInt8\" location=\"attachment:4096:25\"><Data encoding=\"Base64\"/></Image>", (4096, pixels));
        using var file = Raw.Read(bytes);
        Assert.Single(file.Images[0].UnknownElements);

        byte[] saved = Seeds.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 256 });
        Assert.Contains("location=\"embedded\"", Raw.HeaderOf(saved));
        using var again = Raw.Read(saved);
        Assert.Equal(pixels, again.Images[0].ReadPixels<byte>());
    }

    [Fact]
    public void An_unknown_element_whose_block_cannot_be_read_is_left_out_whole()
    {
        // The Thumbnail is unknown because of its child, whose block is beyond the end of the file. Leaving out only the child would write
        // a Thumbnail that the reader then validates, and refuses (its sample format is not one of a thumbnail).
        byte[] bytes = Raw.File(
            "<Image geometry=\"2:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">0102"
            + "<Thumbnail geometry=\"2:1:1\" sampleFormat=\"Int16\"><ICCProfile location=\"attachment:4096:1000000\"/></Thumbnail></Image>");
        using var file = Raw.Read(bytes);
        Assert.Equal("Thumbnail", Assert.Single(file.Images[0].UnknownElements).Name.LocalName);

        using var again = Raw.RoundTrip(file);
        Assert.Empty(again.Images[0].UnknownElements);
        Assert.Null(again.Images[0].Thumbnail);
        Assert.Equal(new byte[] { 1, 2 }, again.Images[0].ReadPixels<byte>());
    }

    [Fact]
    public void A_second_optional_element_is_not_typed_when_the_first_cannot_be()
    {
        // Saved as a distributed unit, the typed profile goes to the data blocks file, and is not interpreted when read back: the second
        // profile, which the first reading kept unknown, must not take its place (here it would be refused, its encoding is wrong).
        using var folder = new TempFolder();
        byte[] bytes = Raw.File(
            "<Image geometry=\"1:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">07"
            + "<ICCProfile location=\"inline:base64\">AAECAwQFBgc=</ICCProfile><ICCProfile location=\"inline:base6\">AAECAw==</ICCProfile></Image>");
        using var file = Raw.Read(bytes);
        Assert.Equal(8, file.Images[0].IccProfile!.Length);
        Assert.Single(file.Images[0].UnknownElements);

        file.SaveDistributed(folder.File("unit.xish"), new XisfWriteOptions { MaxInlineBlockSize = 0 });
        using var again = XisfFile.Read(folder.File("unit.xish"));
        Assert.Null(again.Images[0].IccProfile);
        Assert.Equal(2, again.Images[0].UnknownElements.Count);

        // The same rule in a single file: a first profile with a codec this version cannot decode keeps the second one unknown too.
        using var unknownCodec = Raw.Read(Raw.File(
            "<Image geometry=\"1:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">07"
            + "<ICCProfile location=\"attachment:4096:4\" compression=\"lzma:9\"/><ICCProfile location=\"inline:base64\">AAECAw==</ICCProfile></Image>",
            (4096, new byte[4])));
        Assert.Null(unknownCodec.Images[0].IccProfile);
        Assert.Equal(2, unknownCodec.Images[0].UnknownElements.Count);
    }

    [Fact]
    public void A_stray_Data_element_without_namespace_is_removed_too()
    {
        // The reader takes elements without namespace for XISF ones: so must the writer when it removes a stray Data element.
        byte[] bytes = Seeds.Monolithic(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><xisf version=\"1.0\"><Image geometry=\"5:5:1\" sampleFormat=\"UInt8\" location=\"attachment:512:25\"><Data/></Image></xisf>",
            (512, new byte[25]));
        using var again = Raw.RoundTrip(Raw.Read(bytes), new XisfWriteOptions { MaxInlineBlockSize = 256 });
        Assert.Equal(new byte[25], again.Images[0].ReadPixels<byte>());
    }

    [Fact]
    public void The_unknown_elements_of_a_kind_that_follow_one_left_out_are_left_out_too()
    {
        // The first Thumbnail is unknown (it has a child) and its block cannot be read: it is left out. The second one, unknown because it
        // is not the first, would become the first, be validated, and be refused (it has no geometry).
        byte[] bytes = Raw.File(
            "<Image geometry=\"2:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">0102"
            + "<Thumbnail><ICCProfile location=\"attachment:4096:1000000\"/></Thumbnail><Thumbnail/><Resolution horizontal=\"1\" vertical=\"1\" x=\"\"/></Image>");
        using var file = Raw.Read(bytes);
        Assert.Equal(3, file.Images[0].UnknownElements.Count);
        using var again = Raw.RoundTrip(file);
        Assert.Null(again.Images[0].Thumbnail);
        Assert.Equal("Resolution", Assert.Single(again.Images[0].UnknownElements).Name.LocalName);
    }

    [Fact]
    public void A_compressed_block_that_cannot_hold_the_image_is_refused_before_the_pixels_are_allocated()
    {
        // 10 bytes of zlib cannot make 2 GB: the reads find it out before they allocate their result.
        using var output = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.Optimal)) zlib.Write(new byte[10]);
        byte[] compressed = output.ToArray();
        byte[] bytes = Raw.File($"<Image geometry=\"536870000:1:2\" sampleFormat=\"UInt16\" location=\"attachment:2048:{compressed.Length}\" compression=\"zlib:2147480000\"/>",
            (2048, compressed));
        using var file = XisfFile.Open(new MemoryStream(bytes));
        var image = file.Images[0];
        foreach (var read in new Action[]
        {
            () => image.ReadPixels<ushort>(), () => image.ReadChannel<ushort>(1), () => image.ReadRows<ushort>(0, 0, 1),
            () => image.ReadPixelsAsync<ushort>().GetAwaiter().GetResult(), () => image.ReadChannelAsync<ushort>(0).GetAwaiter().GetResult(),
            () => image.ReadRowsAsync<ushort>(0, 0, 1).GetAwaiter().GetResult(),
        })
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Throws<XisfCompressionException>(read);
            Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64 << 20);
        }
    }

    [Fact]
    public void An_external_block_too_small_for_the_image_is_refused_before_the_pixels_are_allocated()
    {
        // The unit announces 5.5 GB of pixels in a data blocks file of a few bytes: the block is found and measured first.
        using var folder = new TempFolder();
        using var file = new XisfFile();
        file.Images.Add(XisfImage.Create<float>(new float[4], 2, 2));
        file.SaveDistributed(folder.File("unit.xish"), new XisfWriteOptions { MaxInlineBlockSize = 0 });
        string header = File.ReadAllText(folder.File("unit.xish")).Replace("geometry=\"2:2:1\"", "geometry=\"65536:4:1316:4\"");
        File.WriteAllText(folder.File("unit.xish"), header);
        using var opened = XisfFile.Open(folder.File("unit.xish"));
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Throws<XisfException>(() => opened.Images[0].ReadPixels<float>());
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64 << 20);
    }

    [Fact]
    public void Zlib_data_that_the_system_library_rejects_with_an_error_code_is_a_compression_exception()
    {
        // These bytes make the zlib of the system fail with a ZLibException (an IOException), not an InvalidDataException.
        byte[] block = [.. Convert.FromHexString("787d7f7f7c776f65594a3a2713fcce00"), .. new byte[48]];
        byte[] bytes = Raw.File("<Image geometry=\"6:4:1\" sampleFormat=\"UInt16\" location=\"attachment:512:64\" compression=\"zlib:48\"/>", (512, block));
        using var file = XisfFile.Open(new MemoryStream(bytes));
        Assert.Throws<XisfCompressionException>(() => file.Images[0].ReadPixels<ushort>());
        Assert.Throws<XisfCompressionException>(() => Raw.Read(bytes));
    }

    [Fact]
    public void An_unknown_element_whose_blocks_can_be_read_is_written_back_with_them()
    {
        byte[] block = Encoding.ASCII.GetBytes("unknown block");
        byte[] bytes = Raw.File(
            "<Image geometry=\"1:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">07"
            + $"<x:Extra xmlns:x=\"urn:x\"><x:Part location=\"attachment:4096:{block.Length}\"/></x:Extra></Image>", (4096, block));
        using var again = Raw.RoundTrip(Raw.Read(bytes), new XisfWriteOptions { MaxInlineBlockSize = 0 });
        var part = Assert.Single(again.Images[0].UnknownElements).Elements().Single();
        string[] location = ((string)part.Attribute("location")!).Split(':');
        Assert.Equal("attachment", location[0]);
    }
}
