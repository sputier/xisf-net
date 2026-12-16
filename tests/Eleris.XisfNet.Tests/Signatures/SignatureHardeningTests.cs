using System.Security.Cryptography;
using System.Text;
using static Eleris.XisfNet.Tests.Signatures.TestSigner;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests.Signatures;

/// <summary>
/// Issue #17: signatures the verifier must not accept. Each is correct cryptographically where it can be, so that only the rule under
/// test can refuse it: nothing unchecked is ever reported valid.
/// </summary>
public class SignatureHardeningTests
{
    private static readonly string Body = "<Property id=\"A\" type=\"String\">x</Property>";

    private static void AssertResult(XisfSignatureStatus status, XisfSignatureFailure failure, XisfSignatureVerificationResult result)
    {
        Assert.Equal(failure, result.Failure);
        Assert.Equal(status, result.Status);
        Assert.False(result.IsValid);
        Assert.False(string.IsNullOrEmpty(result.Message));
    }

    // ---- Algorithms ----

    [Theory]
    [InlineData("http://www.w3.org/2000/09/xmldsig#hmac-sha1")]
    [InlineData("http://www.w3.org/2001/04/xmldsig-more#hmac-sha256")]
    [InlineData("http://www.w3.org/2007/05/xmldsig-more#sha256-rsa-MGF1")]
    [InlineData("http://example.com/unknown")]
    public void An_unknown_signature_method_cannot_be_verified(string method) =>
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.UnsupportedAlgorithm,
            Verify(Header(Root(Body), new Spec { SignatureMethod = method })));

    [Theory]
    [InlineData("http://www.w3.org/2001/04/xmldsig-more#md5")]
    [InlineData("http://www.w3.org/2001/04/xmlenc#ripemd160")]
    [InlineData("http://www.w3.org/2007/05/xmldsig-more#sha3-256")]
    public void An_unknown_digest_method_cannot_be_verified(string method) =>
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.UnsupportedAlgorithm,
            Verify(Header(Root(Body), new Spec { DigestMethod = method })));

    [Fact]
    public void An_unknown_canonicalization_cannot_be_verified() =>
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.UnsupportedAlgorithm,
            Verify(Header(Root(Body), new Spec { Canonicalization = "http://www.w3.org/2010/xml-c14n2" })));

    [Fact]
    public void Each_canonicalization_of_SignedInfo_is_accepted()
    {
        foreach (string c in new[]
        {
            "http://www.w3.org/TR/2001/REC-xml-c14n-20010315", "http://www.w3.org/TR/2001/REC-xml-c14n-20010315#WithComments",
            "http://www.w3.org/2006/12/xml-c14n11", "http://www.w3.org/2006/12/xml-c14n11#WithComments",
            "http://www.w3.org/2001/10/xml-exc-c14n#", "http://www.w3.org/2001/10/xml-exc-c14n#WithComments",
        })
            Assert.Equal(XisfSignatureStatus.Valid, Verify(Header(Root(Body), new Spec { Canonicalization = c })).Status);
    }

    // ---- Transforms ----

    [Theory]
    [InlineData("<Transform Algorithm=\"http://www.w3.org/TR/1999/REC-xpath-19991116\"><XPath>not(ancestor-or-self::Property)</XPath></Transform>")]
    [InlineData("<Transform Algorithm=\"http://www.w3.org/TR/1999/REC-xslt-19991116\"><xsl:stylesheet xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" version=\"1.0\"/></Transform>")]
    [InlineData("<Transform Algorithm=\"http://www.w3.org/2002/06/xmldsig-filter2\"/>")]
    [InlineData("<Transform Algorithm=\"http://www.w3.org/2000/09/xmldsig#base64\"/>")]
    [InlineData("<Transform Algorithm=\"http://www.w3.org/2001/10/xml-exc-c14n#\"/><Transform Algorithm=\"http://www.w3.org/2000/09/xmldsig#enveloped-signature\"/>")]
    [InlineData("<Transform Algorithm=\"http://www.w3.org/2001/10/xml-exc-c14n#\"/><Transform Algorithm=\"http://www.w3.org/TR/2001/REC-xml-c14n-20010315\"/>")]
    public void A_transform_outside_the_allowed_list_is_never_run(string transforms) =>
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.UnsupportedTransform,
            Verify(Header(Root(Body), new Spec { Transforms = $"<Transforms>{transforms}</Transforms>" })));

    [Fact]
    public void Allowed_transforms_are_applied()
    {
        string root = Root("<p:Note xmlns:p=\"urn:p\" xmlns:unused=\"urn:u\">x</p:Note>");
        var exclusive = new Spec
        {
            Transforms = "<Transforms><Transform Algorithm=\"http://www.w3.org/2000/09/xmldsig#enveloped-signature\"/>"
                + "<Transform Algorithm=\"http://www.w3.org/2001/10/xml-exc-c14n#\"/></Transforms>",
            DigestCanonical = Eleris.XisfNet.Signatures.CanonicalMethod.Exclusive,
        };
        Assert.Equal(XisfSignatureStatus.Valid, Verify(Header(root, exclusive)).Status);

        // The same digest computed inclusively does not match an exclusive transform: the transform is really applied.
        var wrong = exclusive with { DigestCanonical = Eleris.XisfNet.Signatures.CanonicalMethod.Inclusive10 };
        Assert.Equal(XisfSignatureFailure.DigestMismatch, Verify(Header(root, wrong)).Failure);
    }

    // ---- References ----

    [Theory]
    [InlineData("#A")]                                   // an element inside the header: the rest would be unsigned
    [InlineData("#missing")]
    [InlineData("http://example.com/header.xml")]        // never fetched
    [InlineData("file:///etc/passwd")]
    [InlineData("#xpointer(/)")]
    [InlineData("#xpointer(id('XISFRootElement'))")]
    [InlineData("")]                                     // the whole header holds the detached signature itself
    public void A_reference_that_is_not_the_root_element_cannot_be_verified(string uri) =>
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.UnsupportedReference,
            Verify(Header(Root("<Property id=\"A\" type=\"String\" Id=\"A\">x</Property>"), new Spec { Uri = uri, DigestCanonical = null })));

    [Fact]
    public void A_duplicated_id_is_refused_to_prevent_wrapping()
    {
        string root = Root("<Property id=\"XISFRootElement\" type=\"String\">x</Property>");
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.MalformedSignature, Verify(Header(root)));
    }

    [Fact]
    public void A_reference_without_URI_is_refused()
    {
        string header = Header(Root(Body)).Replace(" URI=\"#XISFRootElement\"", "");
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.UnsupportedReference, Verify(header));
    }

    // ---- Keys ----

    [Fact]
    public void A_signature_without_a_key_cannot_be_verified()
    {
        string header = Header(Root(Body), new Spec { KeyInfo = "" });
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.NoKey, Verify(header, XisfSignatureVerificationOptions.Default));
        // Nor with keys the library does not read or follow.
        string other = Header(Root(Body), new Spec { KeyInfo = "<KeyInfo><KeyName>me</KeyName><RetrievalMethod URI=\"http://example.com/key\"/></KeyInfo>" });
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.NoKey, Verify(other, XisfSignatureVerificationOptions.Default));
        // The caller's key still works.
        Assert.Equal(XisfSignatureStatus.Valid, Verify(header).Status);
    }

    [Fact]
    public void A_key_of_the_file_that_did_not_sign_is_a_mismatch()
    {
        using var other = RSA.Create(2048);
        string header = Header(Root(Body), new Spec { KeyInfo = RsaKeyInfo(other) });
        AssertResult(XisfSignatureStatus.Invalid, XisfSignatureFailure.SignatureMismatch, Verify(header, new XisfSignatureVerificationOptions { TrustValidator = _ => true }));
    }

    [Fact]
    public void Several_keys_are_tried_and_the_one_that_signed_is_reported()
    {
        using var other = RSA.Create(2048);
        string keys = RsaKeyInfo(other).Replace("</KeyInfo>", "") + RsaKeyInfo(Key).Replace("<KeyInfo>", "");
        var result = Verify(Header(Root(Body), new Spec { KeyInfo = keys }), new XisfSignatureVerificationOptions
        {
            TrustValidator = signer => ((RSA)signer.PublicKey).ExportParameters(false).Modulus!.SequenceEqual(Key.ExportParameters(false).Modulus!),
        });
        Assert.Equal(XisfSignatureStatus.Valid, result.Status);
    }

    [Fact]
    public void An_RSA_key_with_a_huge_exponent_is_refused()
    {
        string keyInfo = $"<KeyInfo><KeyValue><RSAKeyValue><Modulus>{Convert.ToBase64String(Key.ExportParameters(false).Modulus!)}</Modulus>"
            + $"<Exponent>{Convert.ToBase64String(Enumerable.Repeat((byte)0xFF, 256).ToArray())}</Exponent></RSAKeyValue></KeyValue></KeyInfo>";
        using var file = Read(Header(Root(Body), new Spec { KeyInfo = keyInfo }));
        Assert.NotNull(file.Signature!.StructureError);
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.MalformedSignature, file.VerifySignature());
    }

    [Theory]
    [InlineData("<KeyInfo><KeyValue><dsig11:ECKeyValue xmlns:dsig11=\"http://www.w3.org/2009/xmldsig11#\"><dsig11:NamedCurve URI=\"urn:oid:1.2.840.10045.3.1.7\"/><dsig11:PublicKey>AAAA</dsig11:PublicKey></dsig11:ECKeyValue></KeyValue></KeyInfo>")]
    [InlineData("<KeyInfo><KeyValue><dsig11:ECKeyValue xmlns:dsig11=\"http://www.w3.org/2009/xmldsig11#\"><dsig11:NamedCurve URI=\"urn:oid:1.3.36.3.3.2.8.1.1.7\"/><dsig11:PublicKey>AAAA</dsig11:PublicKey></dsig11:ECKeyValue></KeyValue></KeyInfo>")]
    [InlineData("<KeyInfo><KeyValue><RSAKeyValue><Modulus>not base64!</Modulus><Exponent>AQAB</Exponent></RSAKeyValue></KeyValue></KeyInfo>")]
    [InlineData("<KeyInfo><X509Data><X509Certificate>AAAA</X509Certificate></X509Data></KeyInfo>")]
    public void A_malformed_key_cannot_be_verified(string keyInfo) =>
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.MalformedSignature,
            Verify(Header(Root(Body), new Spec { KeyInfo = keyInfo }), XisfSignatureVerificationOptions.Default));

    // ---- Structure ----

    [Theory]
    [InlineData("<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"/>")]
    [InlineData("<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><SignatureValue>AAAA</SignatureValue></Signature>")]
    [InlineData("<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><SignedInfo/><SignatureValue>AAAA</SignatureValue></Signature>")]
    [InlineData("<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><SignedInfo>text<CanonicalizationMethod Algorithm=\"a\"/></SignedInfo></Signature>")]
    [InlineData("<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><SignedInfo><CanonicalizationMethod/><SignatureMethod Algorithm=\"a\"/><Reference URI=\"\"><DigestMethod Algorithm=\"a\"/><DigestValue>AA==</DigestValue></Reference></SignedInfo><SignatureValue>AA==</SignatureValue></Signature>")]
    [InlineData("<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><SignedInfo><CanonicalizationMethod Algorithm=\"a\"/><SignatureMethod Algorithm=\"a\"/><Reference URI=\"\"><DigestValue>AA==</DigestValue></Reference></SignedInfo><SignatureValue>AA==</SignatureValue></Signature>")]
    [InlineData("<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><SignedInfo><CanonicalizationMethod Algorithm=\"a\"/><SignatureMethod Algorithm=\"a\"/><Reference URI=\"\"><DigestMethod Algorithm=\"a\"/><DigestValue>@@</DigestValue></Reference></SignedInfo><SignatureValue>AA==</SignatureValue></Signature>")]
    [InlineData("<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><SignedInfo><CanonicalizationMethod Algorithm=\"a\"/><SignatureMethod Algorithm=\"a\"/><Reference URI=\"\"><DigestMethod Algorithm=\"a\"/><DigestValue>AA==</DigestValue></Reference></SignedInfo><SignatureValue>AA==</SignatureValue><Unexpected/></Signature>")]
    public void A_malformed_signature_is_detected_and_never_verified(string signature)
    {
        using var file = Read("<?xml version=\"1.0\"?>" + Root(Body) + signature);
        Assert.NotNull(file.Signature);
        Assert.NotNull(file.Signature.StructureError);
        Assert.Single(file.Properties); // the file stays readable
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.MalformedSignature, file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = Key }));
    }

    [Fact]
    public void Too_many_references_are_refused()
    {
        string reference = "<Reference URI=\"#XISFRootElement\"><DigestMethod Algorithm=\"http://www.w3.org/2001/04/xmlenc#sha256\"/><DigestValue>AA==</DigestValue></Reference>";
        string signature = $"<Signature xmlns=\"{Ds}\"><SignedInfo><CanonicalizationMethod Algorithm=\"http://www.w3.org/2006/12/xml-c14n11\"/>"
            + $"<SignatureMethod Algorithm=\"http://www.w3.org/2001/04/xmldsig-more#rsa-sha256\"/>{string.Concat(Enumerable.Repeat(reference, 5))}</SignedInfo>"
            + "<SignatureValue>AA==</SignatureValue></Signature>";
        using var file = Read("<?xml version=\"1.0\"?>" + Root(Body) + signature);
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.MalformedSignature, file.VerifySignature());
    }

    [Fact]
    public void Two_signatures_are_refused()
    {
        string header = Header(Root(Body));
        int at = header.IndexOf("<Signature", StringComparison.Ordinal);
        using var file = Read(header + header[at..]);
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.MalformedSignature, file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = Key }));

        // One detached and one enveloped.
        string signature = header[at..];
        using var mixed = Read(header.Replace("</xisf>", signature + "</xisf>"));
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.MalformedSignature, mixed.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = Key }));
    }

    [Theory]
    [InlineData("<Other/>")]
    [InlineData("text")]
    [InlineData("<![CDATA[x]]>")]
    [InlineData("<Signature xmlns=\"urn:not-dsig\"/>")]
    public void Only_a_signature_may_follow_the_root_element(string after) =>
        Assert.Throws<XisfException>(() => Read("<?xml version=\"1.0\"?>" + Root(Body) + after));

    [Fact]
    public void A_signature_before_the_root_element_is_refused() =>
        Assert.Throws<XisfException>(() => Read($"<?xml version=\"1.0\"?><Signature xmlns=\"{Ds}\"/>" + Root(Body)));

    // ---- Data blocks ----

    [Fact]
    public void An_attached_block_without_checksum_leaves_the_data_unprotected()
    {
        string root = Root("<Image geometry=\"4:1:1\" sampleFormat=\"UInt8\" location=\"attachment:4096:4\"/>");
        string header = Header(root);
        using var file = Raw.Read(Seeds.Monolithic(header, (4096, new byte[4])));
        AssertResult(XisfSignatureStatus.Invalid, XisfSignatureFailure.UnprotectedDataBlock, file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = Key }));
    }

    [Fact]
    public void Inline_blocks_are_protected_by_the_header_itself()
    {
        string root = Root("<Image geometry=\"4:1:1\" sampleFormat=\"UInt8\" location=\"inline:base64\">AAAAAA==</Image>");
        Assert.Equal(XisfSignatureStatus.Valid, Verify(Header(root)).Status);
    }

    [Fact]
    public void A_SHA1_checksum_needs_AllowSha1()
    {
        byte[] data = [1, 2, 3, 4];
        string digest = Convert.ToHexStringLower(SHA1.HashData(data));
        string root = Root($"<Image geometry=\"4:1:1\" sampleFormat=\"UInt8\" location=\"attachment:4096:4\" checksum=\"sha-1:{digest}\"/>");
        using var file = Raw.Read(Seeds.Monolithic(Header(root), (4096, data)));
        AssertResult(XisfSignatureStatus.CannotVerify, XisfSignatureFailure.WeakAlgorithm, file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = Key }));
        Assert.Equal(XisfSignatureStatus.Valid, file.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = Key, AllowSha1 = true }).Status);
    }

    // ---- Hostile XML ----

    [Fact]
    public void A_signed_header_keeps_the_limits_of_the_reader()
    {
        var deep = new StringBuilder();
        for (int i = 0; i < 300; i++) deep.Append("<a>");
        for (int i = 0; i < 300; i++) deep.Append("</a>");
        string header = "<?xml version=\"1.0\"?>" + Root($"<Property id=\"A\" type=\"Foo\">{deep}</Property>") + $"<Signature xmlns=\"{Ds}\"/>";
        Assert.Equal("MaxXmlDepth", Assert.Throws<XisfLimitExceededException>(() => Read(header)).LimitName);

        string dtd = "<?xml version=\"1.0\"?><!DOCTYPE xisf [<!ENTITY a \"aaaa\">]>" + Root("&a;") + $"<Signature xmlns=\"{Ds}\"/>";
        Assert.Throws<XisfException>(() => Read(dtd));
    }

    [Fact]
    public void Many_namespace_declarations_are_canonicalized()
    {
        // Every element redeclares many prefixes: the canonical form renders only the changes, and the work stays bounded by the header.
        var body = new StringBuilder();
        string declarations = string.Concat(Enumerable.Range(0, 50).Select(i => $" xmlns:p{i}=\"urn:{i}\""));
        // 25 levels: within the default MaxXmlDepth (32) with the root and the property.
        for (int i = 0; i < 25; i++) body.Append($"<e{declarations}>");
        for (int i = 0; i < 25; i++) body.Append("</e>");
        string root = Root($"<Property id=\"A\" type=\"Foo\">{body}</Property>");
        Assert.Equal(XisfSignatureStatus.Valid, Verify(Header(root)).Status);
        Assert.Equal(XisfSignatureStatus.Valid, Verify(Header(root, new Spec
        {
            Transforms = "<Transforms><Transform Algorithm=\"http://www.w3.org/2001/10/xml-exc-c14n#\"/></Transforms>",
            DigestCanonical = Eleris.XisfNet.Signatures.CanonicalMethod.Exclusive,
        })).Status);
    }

    [Fact]
    public void Special_characters_and_CDATA_are_canonicalized()
    {
        string root = Root("<Property id=\"A\" type=\"String\" value=\"tab&#9;nl&#10;cr&#13;&amp;&lt;&quot;'\">"
            + "a&amp;b&lt;c&gt;d\"e'f &#13; é中文𝔸 <![CDATA[<x> & ]]]]><![CDATA[>]]><!-- c --><?pi data?></Property>");
        Assert.Equal(XisfSignatureStatus.Valid, Verify(Header(root)).Status);
    }
}

/// <summary>Issue #17: the cases found by the review of the signatures.</summary>
public class SignatureReviewTests
{
    private static readonly string Body = "<Property id=\"A\" type=\"String\">x</Property>";

    [Fact]
    public void Two_references_to_the_root_are_computed_once_and_more_are_refused()
    {
        Assert.Equal(XisfSignatureStatus.Valid, Verify(Header(Root(Body), new Spec { ReferenceCount = 2 })).Status);
        var result = Verify(Header(Root(Body), new Spec { ReferenceCount = 3 }));
        Assert.Equal(XisfSignatureFailure.MalformedSignature, result.Failure);
    }

    [Fact]
    public void The_enveloped_transform_of_a_detached_signature_changes_nothing()
    {
        var spec = new Spec { Transforms = "<Transforms><Transform Algorithm=\"http://www.w3.org/2000/09/xmldsig#enveloped-signature\"/></Transforms>" };
        Assert.Equal(XisfSignatureStatus.Valid, Verify(Header(Root(Body), spec)).Status);
    }

    [Fact]
    public void A_signature_deeper_than_a_child_of_the_root_is_not_a_signature_of_the_file()
    {
        string signature = Header(Root(Body))[(Header(Root(Body)).IndexOf("<Signature", StringComparison.Ordinal))..];
        string header = "<?xml version=\"1.0\"?>" + Root($"<Property id=\"B\" type=\"String\">{signature}</Property>");
        using var file = Read(header);
        Assert.Null(file.Signature);
        var e = Assert.Throws<XisfSignatureException>(() => Read(header, new XisfReadOptions
        {
            RequireValidSignature = true,
            SignatureVerification = new XisfSignatureVerificationOptions { PublicKey = Key },
        }));
        Assert.Equal(XisfSignatureStatus.NotSigned, e.Result.Status);
    }

    [Fact]
    public void A_trust_validator_that_throws_is_not_swallowed()
    {
        using var file = Read(Header(Root(Body)));
        Assert.Throws<InvalidOperationException>(() => file.VerifySignature(new XisfSignatureVerificationOptions
        {
            TrustValidator = _ => throw new InvalidOperationException("policy"),
        }));
    }

    [Fact]
    public void Small_RSA_keys_are_weak_unless_allowed()
    {
        using var small = RSA.Create(1024);
        string header = Header(Root(Body), new Spec { Signer = small });
        var trust = new XisfSignatureVerificationOptions { TrustValidator = _ => true };
        var weak = Verify(header, trust);
        Assert.Equal(XisfSignatureStatus.CannotVerify, weak.Status);
        Assert.Equal(XisfSignatureFailure.WeakAlgorithm, weak.Failure);
        Assert.Equal(XisfSignatureStatus.Valid, Verify(header, new XisfSignatureVerificationOptions { TrustValidator = _ => true, MinKeySize = 1024 }).Status);
        Assert.Equal(XisfSignatureFailure.WeakAlgorithm, Verify(header, new XisfSignatureVerificationOptions { PublicKey = small }).Failure);
        Assert.Throws<ArgumentOutOfRangeException>(() => Verify(header, new XisfSignatureVerificationOptions { MinKeySize = 512 }));
    }

    [Fact]
    public void A_minimum_key_size_below_1024_is_refused_with_the_reading_options_and_without_a_signature()
    {
        // Issue #41: MinKeySize used to be checked only when a signature was verified.
        byte[] bytes = Seeds.Save(new XisfFile());
        var options = new XisfReadOptions { SignatureVerification = new XisfSignatureVerificationOptions { MinKeySize = 512 } };
        Assert.Equal("options", Assert.Throws<ArgumentOutOfRangeException>(() => XisfFile.Read(new MemoryStream(bytes), options)).ParamName);
        using var file = XisfFile.Read(new MemoryStream(bytes));
        Assert.Null(file.Signature);
        Assert.Equal("options", Assert.Throws<ArgumentOutOfRangeException>(() => file.VerifySignature(new XisfSignatureVerificationOptions { MinKeySize = 512 })).ParamName);
    }

    [Fact]
    public void A_certificate_of_another_kind_than_the_method_is_no_key()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "TestData", "signatures", "library-certificate-rsa-sha256.xisf");
        // Same length: the attached image stays where it is.
        byte[] bytes = File.ReadAllBytes(path);
        byte[] from = Encoding.UTF8.GetBytes("#rsa-sha256\" />"), to = Encoding.UTF8.GetBytes("#ecdsa-sha1\" />");
        int at = bytes.AsSpan().IndexOf(from);
        to.CopyTo(bytes, at);
        using var file = Raw.Read(bytes);
        Assert.Equal(XisfSignatureFailure.NoKey, file.VerifySignature(new XisfSignatureVerificationOptions { TrustValidator = _ => true, AllowSha1 = true }).Failure);
    }

    [Fact]
    public void Padding_comments_and_instructions_around_the_signature_are_accepted()
    {
        string header = Header(Root(Body), new Spec { Between = "\n<!-- between -->\n<?pi x?>\n" });
        Assert.Equal(XisfSignatureStatus.Valid, Verify(header + "\n<!-- after -->").Status);
        using var padded = Raw.Read(Seeds.Monolithic(header + "\0\0\0\0"));
        Assert.Equal(XisfSignatureStatus.Valid, padded.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = Key }).Status);
        using var bom = Raw.Read([.. Seeds.Preamble(Encoding.UTF8.GetByteCount(header) + 3), 0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(header)]);
        Assert.Equal(XisfSignatureStatus.Valid, bom.VerifySignature(new XisfSignatureVerificationOptions { PublicKey = Key }).Status);
    }

    [Fact]
    public void An_unsigned_header_may_have_comments_and_instructions_after_its_root() =>
        Assert.Null(Read("<?xml version=\"1.0\"?>" + Root(Body) + "<!-- c --><?pi?>\n").Signature);

    /// <summary>Runs the work of each thread at the same moment: a barrier makes them overlap, as a parallel loop does not promise.</summary>
    private static void RunTogether(int threads, Action<int> work)
    {
        using var barrier = new Barrier(threads);
        var errors = new List<Exception>();
        var all = Enumerable.Range(0, threads).Select(i => new Thread(() =>
        {
            try
            {
                if (!barrier.SignalAndWait(TimeSpan.FromSeconds(30))) throw new TimeoutException("The threads did not meet.");
                work(i);
            }
            catch (Exception e)
            {
                lock (errors) errors.Add(e);
            }
        })).ToList();
        all.ForEach(t => t.Start());
        all.ForEach(t => t.Join());
        if (errors.Count > 0) throw new AggregateException(errors);
    }

    [Fact]
    public void A_file_is_verified_from_several_threads_at_once()
    {
        using var file = Read(Header(Root(Body)));
        var options = new XisfSignatureVerificationOptions { PublicKey = Key };
        for (int round = 0; round < 40; round++)
        {
            var results = new XisfSignatureVerificationResult[32];
            RunTogether(results.Length, i => results[i] = file.VerifySignature(options));
            Assert.All(results, r => Assert.True(r.IsValid, $"round {round}: {r.Status} {r.Failure}"));
        }
    }

    [Fact]
    public void Valid_and_altered_files_are_told_apart_from_several_threads_at_once()
    {
        using var valid = Read(Header(Root(Body)));
        // The header changed after the signature: the digest no longer matches.
        string unchanged = Header(Root(Body));
        string altered = unchanged.Replace(">x</Property>", ">y</Property>");
        Assert.NotEqual(unchanged, altered);
        using var changed = Read(altered);
        // Signed by another key than the one the caller trusts: the signature value no longer matches.
        using var other = RSA.Create(2048);
        using var forged = Read(Header(Root(Body), new Spec { Signer = other }));
        var files = new[] { valid, changed, forged };
        var expected = new[] { XisfSignatureFailure.None, XisfSignatureFailure.DigestMismatch, XisfSignatureFailure.SignatureMismatch };
        var options = new XisfSignatureVerificationOptions { PublicKey = Key };
        for (int round = 0; round < 40; round++)
        {
            var results = new XisfSignatureVerificationResult[48];
            RunTogether(results.Length, i => results[i] = files[i % 3].VerifySignature(options));
            for (int i = 0; i < results.Length; i++)
            {
                Assert.Equal(expected[i % 3], results[i].Failure);
                Assert.Equal(i % 3 == 0, results[i].IsValid);
            }
        }
    }

    [Fact]
    public void Verifying_leaves_the_key_of_the_caller_usable_and_undisposed()
    {
        using var key = RSA.Create(2048);
        using var file = Read(Header(Root(Body), new Spec { Signer = key }));
        var options = new XisfSignatureVerificationOptions { PublicKey = key };
        RunTogether(16, _ => Assert.True(file.VerifySignature(options).IsValid));
        Assert.True(file.VerifySignature(options).IsValid);
        Assert.NotEmpty(key.SignData([1, 2, 3], HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void The_element_of_a_signature_is_a_new_copy_each_time()
    {
        using var file = Read(Header(Root(Body)));
        var element = file.Signature!.GetElement();
        element.RemoveAll();
        Assert.True(file.Signature.GetElement().HasElements);
    }
}
