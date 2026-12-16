using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #28: the header parsed in one pass, and the checksum of a block copied from a file verified once and reused.</summary>
public class IoPerformanceTests
{
    [Fact]
    public void The_header_parsed_in_one_pass_is_the_document_of_the_file()
    {
        var body = new StringBuilder();
        body.Append("<!-- a comment --><Image geometry=\"2:1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">0102\n  ");
        body.Append("<FITSKeyword name=\"OBJECT\" value=\"'M 42 &amp; &lt;Orion&gt;'\" comment=\"&#x9;tab\"/>  \n");
        body.Append("<Property id=\"PixInsight:History\" type=\"String\">&lt;instance id=&quot;1&quot;/&gt;\r\n  two lines</Property>");
        body.Append("<Property id=\"A:B\" type=\"String\"><![CDATA[<raw> & text]]></Property>");
        body.Append("<x:Other xmlns:x=\"urn:other\" x:attr=\"1\"><x:Child/></x:Other></Image>");
        string xml = $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><!--first--><xisf version=\"1.0\" xmlns=\"{Raw.Ns}\">{body}</xisf>";

        using var file = Raw.Read(Raw.Header(xml));
        var expected = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
        Assert.Equal(expected.ToString(SaveOptions.DisableFormatting), file.HeaderDocument!.ToString(SaveOptions.DisableFormatting));
        Assert.Equal("<instance id=\"1\"/>\n  two lines", file.Images[0].Properties.Find("PixInsight:History")!.Value);
        Assert.Equal("<raw> & text", file.Images[0].Properties.Find("A:B")!.Value);
    }

    [Fact]
    public void Nesting_up_to_the_depth_limit_is_accepted()
    {
        // Image is at depth 1, A at 2, B at 3, C at 4.
        byte[] bytes = Raw.File("<Image geometry=\"1:1\" sampleFormat=\"UInt8\" location=\"inline:hex\">00<A><B><C/></B></A></Image>");
        Assert.Single(Raw.Read(bytes, new XisfReadOptions(MaxXmlDepth: 4)).Images);
        Assert.Throws<XisfLimitExceededException>(() => Raw.Read(bytes, new XisfReadOptions(MaxXmlDepth: 3)));
    }

    private static byte[] Pixels(int count)
    {
        var pixels = new byte[count * 2];
        new Random(5).NextBytes(pixels);
        return pixels;
    }

    private static byte[] FileWithChecksum(byte[] stored, string algorithm, string digest, bool big = false) =>
        Raw.File($"<Image geometry=\"{stored.Length / 2}:1:1\" sampleFormat=\"UInt16\" location=\"attachment:4096:{stored.Length}\" "
            + $"checksum=\"{algorithm}:{digest}\"{(big ? " byteOrder=\"big\"" : "")}/>", (4096, stored));

    private static string ChecksumOf(byte[] saved)
    {
        var image = XDocument.Parse(Raw.HeaderOf(saved)).Root!.Elements().First(e => e.Name.LocalName == "Image");
        return (string)image.Attribute("checksum")!;
    }

    [Fact]
    public void A_block_copied_with_the_same_checksum_keeps_its_verified_digest()
    {
        byte[] pixels = Pixels(5000);
        string digest = Convert.ToHexStringLower(SHA1.HashData(pixels));
        using var file = XisfFile.Open(new MemoryStream(FileWithChecksum(pixels, "sha-1", digest.ToUpperInvariant())));
        byte[] saved = Raw.Save(file, new XisfWriteOptions(Checksum: XisfChecksumAlgorithm.Sha1));
        Assert.Equal("sha-1:" + digest, ChecksumOf(saved));
        Assert.Equal(pixels, ReadBytes(saved));
    }

    private static byte[] ReadBytes(byte[] file)
    {
        using var read = Raw.Read(file);
        return System.Runtime.InteropServices.MemoryMarshal.AsBytes(read.Images[0].ReadPixels<ushort>().AsSpan()).ToArray();
    }

    [Fact]
    public void A_damaged_block_is_not_copied_with_its_digest()
    {
        byte[] pixels = Pixels(5000);
        string digest = Convert.ToHexStringLower(SHA1.HashData(pixels));
        pixels[100] ^= 1;
        byte[] bytes = FileWithChecksum(pixels, "sha-1", digest);

        using (var file = XisfFile.Open(new MemoryStream(bytes)))
            Assert.Throws<XisfChecksumException>(() => Raw.Save(file, new XisfWriteOptions(Checksum: XisfChecksumAlgorithm.Sha1)));

        // Without verification, the digest of the file is not trusted: the one written is that of the bytes written.
        using var unverified = XisfFile.Open(new MemoryStream(bytes), new XisfReadOptions(VerifyChecksums: false));
        byte[] saved = Raw.Save(unverified, new XisfWriteOptions(Checksum: XisfChecksumAlgorithm.Sha1));
        Assert.Equal("sha-1:" + Convert.ToHexStringLower(SHA1.HashData(pixels)), ChecksumOf(saved));
        Assert.Equal(pixels, ReadBytes(saved));
    }

    [Fact]
    public void A_block_whose_bytes_change_or_whose_algorithm_differs_gets_a_new_digest()
    {
        byte[] pixels = Pixels(5000);

        // Big-endian: written little-endian, so its digest is computed again.
        byte[] big = (byte[])pixels.Clone();
        for (int i = 0; i < big.Length; i += 2) (big[i], big[i + 1]) = (big[i + 1], big[i]);
        using (var file = XisfFile.Open(new MemoryStream(FileWithChecksum(big, "sha-1", Convert.ToHexStringLower(SHA1.HashData(big)), big: true))))
        {
            byte[] saved = Raw.Save(file, new XisfWriteOptions(Checksum: XisfChecksumAlgorithm.Sha1));
            Assert.Equal("sha-1:" + Convert.ToHexStringLower(SHA1.HashData(pixels)), ChecksumOf(saved));
        }

        // Another algorithm: computed, and the source is still verified while it is copied.
        using (var file = XisfFile.Open(new MemoryStream(FileWithChecksum(pixels, "sha-1", Convert.ToHexStringLower(SHA1.HashData(pixels))))))
        {
            byte[] saved = Raw.Save(file, new XisfWriteOptions(Checksum: XisfChecksumAlgorithm.Sha256));
            Assert.Equal("sha-256:" + Convert.ToHexStringLower(SHA256.HashData(pixels)), ChecksumOf(saved));
        }
    }

    [Fact]
    public async Task The_asynchronous_copy_reuses_the_verified_digest_too()
    {
        byte[] pixels = Pixels(300_000);
        string digest = Convert.ToHexStringLower(SHA256.HashData(pixels));
        using var folder = new TempFolder();
        string source = folder.File("source.xisf"), target = folder.File("copy.xisf");
        await File.WriteAllBytesAsync(source, FileWithChecksum(pixels, "sha-256", digest));
        using (var file = await XisfFile.OpenAsync(source))
            await file.SaveAsync(target, new XisfWriteOptions(Checksum: XisfChecksumAlgorithm.Sha256));
        byte[] saved = await File.ReadAllBytesAsync(target);
        Assert.Equal("sha-256:" + digest, ChecksumOf(saved));
        Assert.Equal(pixels, ReadBytes(saved));
    }
    [Fact]
    public void A_digest_verified_before_the_save_is_computed_again_from_the_bytes_copied()
    {
        byte[] pixels = Pixels(5000);
        byte[] bytes = FileWithChecksum(pixels, "sha-1", Convert.ToHexStringLower(SHA1.HashData(pixels)));
        var stream = new MemoryStream();
        stream.Write(bytes);
        stream.Position = 0;
        using var file = XisfFile.Open(stream);
        file.Images[0].ReadPixels<ushort>();

        // The file changes after its checksum was verified: the digest written is that of the bytes copied, not the old one.
        stream.Position = 4096 + 10;
        stream.WriteByte((byte)(pixels[10] ^ 0xFF));
        pixels[10] ^= 0xFF;
        stream.Position = 0;
        byte[] saved = Raw.Save(file, new XisfWriteOptions(Checksum: XisfChecksumAlgorithm.Sha1));
        Assert.Equal("sha-1:" + Convert.ToHexStringLower(SHA1.HashData(pixels)), ChecksumOf(saved));
        Assert.Equal(pixels, ReadBytes(saved));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_cut_short_after_it_was_opened_fails_with_an_XisfException(bool compressed)
    {
        byte[] pixels = Pixels(800_000);
        byte[] stored = pixels;
        string compression = "";
        if (compressed)
        {
            using var output = new MemoryStream();
            using (var zlib = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.Fastest)) zlib.Write(pixels);
            stored = output.ToArray();
            compression = $" compression=\"zlib:{pixels.Length}\"";
        }
        byte[] bytes = Raw.File($"<Image geometry=\"{pixels.Length / 2}:1:1\" sampleFormat=\"UInt16\" location=\"attachment:4096:{stored.Length}\"{compression}/>",
            (4096, stored));
        var stream = new MemoryStream();
        stream.Write(bytes);
        stream.Position = 0;
        using var file = XisfFile.Open(stream);
        stream.SetLength(bytes.Length - stored.Length / 3);
        Assert.Throws<XisfException>(() => file.Images[0].ReadPixels<ushort>());
        Assert.Throws<XisfException>(() => file.Images[0].ReadRows<ushort>(0, 0, 1));
    }
}
