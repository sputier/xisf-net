using System.Text;
using Eleris.XisfNet.Signatures;

namespace Eleris.XisfNet.Tests.Signatures;

/// <summary>
/// Issue #17: the canonicalizer, on examples of the W3C recommendations. It was also compared byte for byte with
/// System.Security.Cryptography.Xml on a corpus of documents (see TestData/signatures/README.md).
/// </summary>
public class CanonicalizerTests
{
    private static string Canonical(string xml, CanonicalMethod method, bool comments = false, Func<SigDocument, SigElement>? apex = null,
        IEnumerable<string>? prefixes = null)
    {
        var document = SigDocument.Parse(Encoding.UTF8.GetBytes(xml), 100);
        using var output = new MemoryStream();
        if (apex is null) Canonicalizer.Document(document, method, comments, null, prefixes, chunk => output.Write(chunk));
        else Canonicalizer.Element(apex(document), method, comments, null, prefixes, chunk => output.Write(chunk));
        return Encoding.UTF8.GetString(output.ToArray());
    }

    [Fact]
    public void Start_and_end_tags_follow_example_3_3_of_Canonical_XML()
    {
        // The example without its DTD, which the library refuses (so e9 has no defaulted attribute).
        const string input = """
            <doc>
               <e1   />
               <e2   ></e2>
               <e3   name = "elem3"   id="elem3"   />
               <e4   name="elem4"   id="elem4"   ></e4>
               <e5 a:attr="out" b:attr="sorted" attr2="all" attr="I'm"
                  xmlns:b="http://www.ietf.org"
                  xmlns:a="http://www.w3.org"
                  xmlns="http://example.org"/>
               <e6 xmlns="" xmlns:a="http://www.w3.org">
                  <e7 xmlns="http://www.ietf.org">
                     <e8 xmlns="" xmlns:a="http://www.w3.org">
                        <e9 xmlns="" xmlns:a="http://www.ietf.org"/>
                     </e8>
                  </e7>
               </e6>
            </doc>
            """;
        const string expected = """
            <doc>
               <e1></e1>
               <e2></e2>
               <e3 id="elem3" name="elem3"></e3>
               <e4 id="elem4" name="elem4"></e4>
               <e5 xmlns="http://example.org" xmlns:a="http://www.w3.org" xmlns:b="http://www.ietf.org" attr="I'm" attr2="all" b:attr="sorted" a:attr="out"></e5>
               <e6 xmlns:a="http://www.w3.org">
                  <e7 xmlns="http://www.ietf.org">
                     <e8 xmlns="">
                        <e9 xmlns:a="http://www.ietf.org"></e9>
                     </e8>
                  </e7>
               </e6>
            </doc>
            """;
        Assert.Equal(expected.Replace("\r\n", "\n"), Canonical(input.Replace("\r\n", "\n"), CanonicalMethod.Inclusive10));
    }

    [Fact]
    public void Comments_and_processing_instructions_follow_example_3_1()
    {
        const string input = "<?xml version=\"1.0\"?>\n\n<?xml-stylesheet   href=\"doc.xsl\"\n   type=\"text/xsl\"   ?>\n\n<doc>Hello, world!<!-- Comment 1 --></doc>\n\n<?pi-without-data     ?>\n\n<!-- Comment 2 -->\n\n<!-- Comment 3 -->";
        Assert.Equal("<?xml-stylesheet href=\"doc.xsl\"\n   type=\"text/xsl\"   ?>\n<doc>Hello, world!</doc>\n<?pi-without-data?>",
            Canonical(input, CanonicalMethod.Inclusive10));
        Assert.Equal("<?xml-stylesheet href=\"doc.xsl\"\n   type=\"text/xsl\"   ?>\n<doc>Hello, world!<!-- Comment 1 --></doc>\n<?pi-without-data?>\n<!-- Comment 2 -->\n<!-- Comment 3 -->",
            Canonical(input, CanonicalMethod.Inclusive10, comments: true));
    }

    [Fact]
    public void Characters_are_escaped_as_the_recommendation_says()
    {
        const string input = "<doc a=\"&#9;&#10;&#13; &amp;&lt;&gt;&quot;'\">&#13;\r\n&amp;&lt;&gt;\"'<![CDATA[<cdata> & ]]>é𝔸</doc>";
        Assert.Equal("<doc a=\"&#x9;&#xA;&#xD; &amp;&lt;>&quot;'\">&#xD;\n&amp;&lt;&gt;\"'&lt;cdata&gt; &amp; é𝔸</doc>", Canonical(input, CanonicalMethod.Inclusive10));
    }

    private const string Section22 =
        "<n0:local xmlns:n0=\"foo:bar\" xmlns:n3=\"ftp://example.org\"><n1:elem2 xmlns:n1=\"http://example.net\" xml:lang=\"en\"><n3:stuff xmlns:n3=\"ftp://example.org\"/></n1:elem2></n0:local>";

    private static SigElement Elem2(SigDocument d) => d.Root.Elements().First();

    [Fact]
    public void A_subtree_takes_its_namespaces_from_its_ancestors_as_in_section_2_2_of_exclusive_canonicalization()
    {
        Assert.Equal("<n1:elem2 xmlns:n0=\"foo:bar\" xmlns:n1=\"http://example.net\" xmlns:n3=\"ftp://example.org\" xml:lang=\"en\"><n3:stuff></n3:stuff></n1:elem2>",
            Canonical(Section22, CanonicalMethod.Inclusive10, apex: Elem2));
        Assert.Equal("<n1:elem2 xmlns:n1=\"http://example.net\" xml:lang=\"en\"><n3:stuff xmlns:n3=\"ftp://example.org\"></n3:stuff></n1:elem2>",
            Canonical(Section22, CanonicalMethod.Exclusive, apex: Elem2));
        Assert.Equal("<n1:elem2 xmlns:n1=\"http://example.net\" xmlns:n3=\"ftp://example.org\" xml:lang=\"en\"><n3:stuff></n3:stuff></n1:elem2>",
            Canonical(Section22, CanonicalMethod.Exclusive, apex: Elem2, prefixes: ["n3"]));
    }

    [Fact]
    public void The_xml_attributes_of_the_ancestors_are_inherited_by_the_inclusive_methods_only()
    {
        const string input = "<a xml:lang=\"fr\" xml:space=\"preserve\" xml:id=\"i\" xml:foo=\"f\"><b xml:lang=\"en\"><c>t</c></b></a>";
        static SigElement C(SigDocument d) => d.Root.Elements().First().Elements().First();
        Assert.Equal("<c xml:foo=\"f\" xml:id=\"i\" xml:lang=\"en\" xml:space=\"preserve\">t</c>", Canonical(input, CanonicalMethod.Inclusive10, apex: C));
        Assert.Equal("<c xml:lang=\"en\" xml:space=\"preserve\">t</c>", Canonical(input, CanonicalMethod.Inclusive11, apex: C));
        Assert.Equal("<c>t</c>", Canonical(input, CanonicalMethod.Exclusive, apex: C));

        // An inherited xml:base would have to be joined by Canonical XML 1.1: refused rather than guessed.
        Assert.Throws<CanonicalizationNotSupportedException>(() =>
            Canonical("<a xml:base=\"http://e/\"><c/></a>", CanonicalMethod.Inclusive11, apex: d => d.Root.Elements().First()));
    }

    [Fact]
    public void Names_are_compared_by_code_point()
    {
        Assert.True(Canonicalizer.CompareCodePoints("�", "\U0001D538") < 0);
        Assert.True(Canonicalizer.CompareCodePoints("", "\U0001D538") < 0);
        Assert.True(Canonicalizer.CompareCodePoints("a", "b") < 0);
        Assert.True(Canonicalizer.CompareCodePoints("ab", "a") > 0);
        Assert.Equal(0, Canonicalizer.CompareCodePoints("é", "é"));
    }

    [Fact]
    public void A_large_header_is_canonicalized_in_chunks()
    {
        var text = new string('x', 100_000);
        int chunks = 0;
        long total = 0;
        var document = SigDocument.Parse(Encoding.UTF8.GetBytes($"<a>{text}</a>"), 10);
        Canonicalizer.Element(document.Root, CanonicalMethod.Inclusive10, false, null, null, chunk => { chunks++; total += chunk.Length; });
        Assert.True(chunks > 1);
        Assert.Equal(100_007, total);
    }

    [Fact]
    public void A_deep_tree_is_canonicalized_without_recursion()
    {
        var xml = new StringBuilder();
        for (int i = 0; i < 20_000; i++) xml.Append("<a>");
        for (int i = 0; i < 20_000; i++) xml.Append("</a>");
        var document = SigDocument.Parse(Encoding.UTF8.GetBytes(xml.ToString()), 30_000);
        long total = 0;
        Canonicalizer.Element(document.Root, CanonicalMethod.Inclusive10, false, null, null, chunk => total += chunk.Length);
        Assert.Equal(20_000 * 7, total);
    }
}

/// <summary>Issue #17: more canonicalization cases found by the review.</summary>
public class CanonicalizerReviewTests
{
    private static string Canonical(string xml, CanonicalMethod method, Func<SigDocument, SigElement> apex, IEnumerable<string>? prefixes = null)
    {
        var document = SigDocument.Parse(Encoding.UTF8.GetBytes(xml), 100);
        return Encoding.UTF8.GetString(Canonicalizer.ElementToArray(apex(document), method, false, prefixes));
    }

    [Fact]
    public void An_xml_base_to_join_is_refused_by_Canonical_XML_1_1_even_when_the_apex_has_its_own()
    {
        static SigElement Child(SigDocument d) => d.Root.Elements().First();
        Assert.Throws<CanonicalizationNotSupportedException>(() =>
            Canonical("<a xml:base=\"http://e/x/\"><c xml:base=\"y/\"/></a>", CanonicalMethod.Inclusive11, Child));
        // Canonical XML 1.0 simply inherits it, as the recommendation says; Exclusive does not inherit.
        Assert.Equal("<c xml:base=\"y/\"></c>", Canonical("<a xml:base=\"http://e/x/\"><c xml:base=\"y/\"/></a>", CanonicalMethod.Inclusive10, Child));
        Assert.Equal("<c xml:base=\"http://e/x/\"></c>", Canonical("<a xml:base=\"http://e/x/\"><c/></a>", CanonicalMethod.Inclusive10, Child));
    }

    [Fact]
    public void The_prefix_list_of_exclusive_canonicalization_renders_the_prefixes_in_scope_only()
    {
        const string xml = "<a xmlns=\"urn:d\" xmlns:p=\"urn:p\"><b><c/></b></a>";
        static SigElement B(SigDocument d) => d.Root.Elements().First();
        Assert.Equal("<b xmlns=\"urn:d\"><c></c></b>", Canonical(xml, CanonicalMethod.Exclusive, B));
        Assert.Equal("<b xmlns=\"urn:d\" xmlns:p=\"urn:p\"><c></c></b>", Canonical(xml, CanonicalMethod.Exclusive, B, ["", "p", "q"]));
        Assert.Equal("<b xmlns=\"urn:d\" xmlns:p=\"urn:p\"><c></c></b>", Canonical(xml, CanonicalMethod.Inclusive10, B));
    }
}
