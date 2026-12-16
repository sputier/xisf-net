using System.Xml.Linq;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #16: Reference elements, resolved on read and written expanded.</summary>
public class ReferenceTests
{
    private const string Pixel = "geometry=\"1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\"";

    private static string Image(string content = "", string extra = "") => $"<Image {Pixel} {extra}>2a{content}</Image>";

    [Fact]
    public void A_reference_to_a_property_of_another_image_behaves_as_the_property()
    {
        byte[] bytes = Raw.File(
            Image("<Property id=\"Observation:Object:Name\" type=\"String\" uid=\"object\">M42</Property>")
            + Image("<Reference ref=\"object\"/>"));
        using var file = Raw.Read(bytes);
        Assert.Equal("M42", file.Images[0].Properties.GetValue<string>("Observation:Object:Name"));
        Assert.Equal("M42", file.Images[1].Properties.GetValue<string>("Observation:Object:Name"));
        Assert.Empty(file.Images[1].UnknownElements);
    }

    [Fact]
    public void A_reference_at_the_root_and_one_to_a_keyword_are_resolved()
    {
        byte[] bytes = Raw.File(
            "<Property id=\"Shared\" type=\"UInt32\" value=\"7\" uid=\"p\"/><Reference ref=\"p\"/>"
            + Image("<FITSKeyword name=\"OBJECT\" value=\"M42\" comment=\"\" uid=\"k\"/>")
            + Image("<Reference ref=\"k\"/><Reference ref=\"p\"/>"));
        using var file = Raw.Read(bytes);
        Assert.Equal(2, file.Properties.Count);
        Assert.Equal("OBJECT", Assert.Single(file.Images[1].FitsKeywords).Name);
        Assert.Equal(7u, file.Images[1].Properties.GetValue<uint>("Shared"));
        Assert.Empty(file.UnknownElements);
    }

    [Fact]
    public void A_reference_to_a_reference_and_a_target_that_holds_references_are_followed()
    {
        byte[] bytes = Raw.File(
            "<Property id=\"A\" type=\"String\" value=\"x\" uid=\"a\"/>"
            + "<Reference ref=\"b\" uid=\"c\"/><Reference ref=\"a\" uid=\"b\"/>"
            + "<Future uid=\"f\"><Reference ref=\"a\"/></Future><Reference ref=\"f\"/>"
            + Image(extra: "uid=\"image\"") + "<Reference ref=\"c\"/>");
        using var file = Raw.Read(bytes);
        Assert.Equal(4, file.Properties.Count);
        Assert.Equal(2, file.UnknownElements.Count);
        Assert.Equal("A", (string?)file.UnknownElements[1].Elements().Single().Attribute("id"));
        Assert.Null(file.UnknownElements[1].Attribute("uid"));
    }

    [Fact]
    public void A_missing_target_is_refused_by_name()
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("<Reference ref=\"nowhere\"/>"))));
        Assert.Contains("'nowhere'", e.Message);
        Assert.Contains("uid", e.Message);
    }

    [Fact]
    public void A_reference_without_ref_and_an_ambiguous_target_are_refused()
    {
        Assert.Contains("no ref", Assert.Throws<XisfException>(() => Raw.Read(Raw.File(Image("<Reference/>")))).Message);
        string twice = "<Property id=\"A\" type=\"String\" value=\"x\" uid=\"u\"/><Property id=\"B\" type=\"String\" value=\"y\" uid=\"u\"/>";
        Assert.Contains("ambiguous", Assert.Throws<XisfException>(() => Raw.Read(Raw.File(twice + "<Reference ref=\"u\"/>"))).Message);
        // Two elements with the same uid that nothing points to are not a fault of the reader.
        using var file = Raw.Read(Raw.File(twice));
        Assert.Equal(2, file.Properties.Count);
    }

    [Theory]
    [InlineData("<Future uid=\"a\"><Reference ref=\"b\"/></Future><Future uid=\"b\"><Reference ref=\"a\"/></Future><Reference ref=\"a\"/>", "'b' -> 'a' -> 'b'")]
    [InlineData("<Future uid=\"s\"><Reference ref=\"s\"/></Future>", "'s' -> 's'")]
    [InlineData("<Reference ref=\"r\" uid=\"r\"/>", "'r' -> 'r'")]
    public void A_cycle_is_refused_with_its_path(string body, string path)
    {
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File(body)));
        Assert.Contains("cycle", e.Message);
        Assert.Contains(path, e.Message);
    }

    [Fact]
    public void The_work_of_the_references_is_bounded()
    {
        string big = "<Future uid=\"big\">" + new string('x', 10_000) + "</Future>";
        string many = string.Concat(Enumerable.Repeat("<Reference ref=\"big\"/>", 50));
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(Raw.File(big + many), new XisfReadOptions { MaxReferenceExpansion = 100_000 }));
        Assert.Equal("MaxReferenceExpansion", e.LimitName);
        using var allowed = Raw.Read(Raw.File(big + many), new XisfReadOptions { MaxReferenceExpansion = 1_000_000 });
        Assert.Equal(51, allowed.UnknownElements.Count);
    }

    [Fact]
    public void An_exponential_chain_of_references_is_stopped()
    {
        var body = new System.Text.StringBuilder("<Future uid=\"l0\"><A/></Future>");
        for (int i = 1; i <= 40; i++) body.Append($"<Future uid=\"l{i}\"><Reference ref=\"l{i - 1}\"/><Reference ref=\"l{i - 1}\"/></Future>");
        body.Append("<Reference ref=\"l40\"/>");
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(Raw.File(body.ToString())));
        Assert.Equal("MaxReferenceExpansion", e.LimitName);
    }

    [Fact]
    public void A_long_chain_of_references_is_bounded_by_the_depth()
    {
        var body = new System.Text.StringBuilder("<Property id=\"P\" type=\"String\" value=\"x\" uid=\"r0\"/>");
        for (int i = 1; i <= 2000; i++) body.Append($"<Reference ref=\"r{i - 1}\" uid=\"r{i}\"/>");
        body.Append("<Reference ref=\"r2000\"/>");
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(Raw.File(body.ToString())));
        Assert.Equal("MaxXmlDepth", e.LimitName);
    }

    [Fact]
    public void The_header_document_is_as_read_and_a_save_writes_the_references_expanded()
    {
        byte[] bytes = Raw.File(
            Image("<Property id=\"Obj\" type=\"String\" uid=\"o\">M42</Property><FITSKeyword name=\"A\" value=\"1\" comment=\"\"/>")
            + Image("<Reference ref=\"o\"/>"));
        using var file = Raw.Read(bytes);
        Assert.Equal(1, file.HeaderDocument!.Descendants().Count(e => e.Name.LocalName == "Reference"));

        string header = Raw.HeaderOf(Seeds.Save(file));
        Assert.DoesNotContain("Reference", header);
        Assert.DoesNotContain("uid=", header);
        using var back = Raw.RoundTrip(file);
        Assert.Equal("M42", back.Images[0].Properties.GetValue<string>("Obj"));
        Assert.Equal("M42", back.Images[1].Properties.GetValue<string>("Obj"));
    }

    [Fact]
    public void An_unknown_element_shared_by_reference_keeps_one_uid_on_save()
    {
        using var file = Raw.Read(Raw.File("<Future uid=\"f\"><Inner/></Future><Reference ref=\"f\"/>"));
        string header = Raw.HeaderOf(Seeds.Save(file));
        Assert.Equal(1, header.Split("uid=\"f\"").Length - 1);
        Assert.Equal(2, header.Split("<Inner").Length - 1);
    }

    [Fact]
    public void A_block_shared_by_reference_is_read_by_every_copy_and_saved_with_each()
    {
        byte[] data = [1, 2, 3, 4];
        byte[] bytes = Raw.File(
            Image("<Property id=\"V\" type=\"UI8Vector\" length=\"4\" location=\"attachment:2048:4\" uid=\"v\"/>")
            + Image("<Reference ref=\"v\"/>"), (2048, data));
        using var file = Raw.Read(bytes);
        Assert.Equal(data, file.Images[0].Properties.GetValue<byte[]>("V"));
        Assert.Equal(data, file.Images[1].Properties.GetValue<byte[]>("V"));
        using var back = Raw.RoundTrip(file);
        Assert.Equal(data, back.Images[1].Properties.GetValue<byte[]>("V"));
    }

    [Fact]
    public void Blocks_that_overlap_without_being_shared_are_still_refused_with_references()
    {
        byte[] bytes = Raw.File(
            "<Property id=\"V\" type=\"UI8Vector\" length=\"4\" location=\"attachment:2048:4\" uid=\"v\"/><Reference ref=\"v\"/>"
            + "<Property id=\"W\" type=\"UI8Vector\" length=\"4\" location=\"attachment:2050:4\"/>", (2048, new byte[8]));
        Assert.Contains("overlaps", Assert.Throws<XisfException>(() => Raw.Read(bytes)).Message);
    }

    [Fact]
    public async Task References_are_resolved_by_every_way_of_opening()
    {
        byte[] bytes = Raw.File(Image("<Property id=\"P\" type=\"String\" uid=\"p\">x</Property>") + Image("<Reference ref=\"p\"/>"));
        using (var opened = XisfFile.Open(new MemoryStream(bytes))) Assert.Equal("x", opened.Images[1].Properties.GetValue<string>("P"));
        using (var openedAsync = await XisfFile.OpenAsync(new MemoryStream(bytes))) Assert.Equal("x", openedAsync.Images[1].Properties.GetValue<string>("P"));
        using (var readAsync = await XisfFile.ReadAsync(new ForwardOnlyStream(new MemoryStream(bytes)))) Assert.Equal("x", readAsync.Images[1].Properties.GetValue<string>("P"));
    }

    [Fact]
    public void Elements_without_a_namespace_and_a_negative_limit_are_handled()
    {
        using var file = Raw.Read(Seeds.Monolithic(
            "<xisf version=\"1.0\"><Property id=\"P\" type=\"String\" value=\"x\" uid=\"p\"/><Reference ref=\" p \"/></xisf>"));
        Assert.Equal(2, file.Properties.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => Raw.Read(Raw.File(""), new XisfReadOptions { MaxReferenceExpansion = -1 }));
    }

    [Fact]
    public void A_property_referenced_twice_in_one_image_does_not_crash_the_reader()
    {
        byte[] bytes = Raw.File(Image("<Property id=\"P\" type=\"String\" value=\"x\" uid=\"p\"/><Reference ref=\"p\"/><Reference ref=\"p\"/>"));
        try
        {
            using var file = Raw.Read(bytes);
            Assert.NotEmpty(file.Images[0].Properties);
        }
        catch (XisfException)
        {
            // A refusal that names the problem is acceptable; anything else is not.
        }
    }

    [Fact]
    public void Unrelated_blocks_at_the_same_place_stay_refused_even_with_references()
    {
        byte[] bytes = Raw.File(
            "<Property id=\"A\" type=\"UI8Vector\" length=\"4\" location=\"attachment:2048:4\" uid=\"a\"/><Reference ref=\"a\"/>"
            + "<Property id=\"B\" type=\"UI8Vector\" length=\"4\" location=\"attachment:2048:4\" checksum=\"sha-1:da39a3ee5e6b4b0d3255bfef95601890afd80709\"/>",
            (2048, new byte[8]));
        Assert.Throws<XisfException>(() => Raw.Read(bytes));
    }
}
