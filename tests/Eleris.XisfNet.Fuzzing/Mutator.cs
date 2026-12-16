using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Eleris.XisfNet.Fuzzing;

/// <summary>The attached blocks named in an XML header: <c>location="attachment:position:size"</c>.</summary>
public static partial class Attachments
{
    [GeneratedRegex(@"attachment:(\d+):(\d+)")]
    private static partial Regex Pattern();

    public static List<(long Position, long Size)> Find(string xml)
    {
        var list = new List<(long, long)>();
        foreach (Match m in Pattern().Matches(xml))
            if (long.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out long p) && long.TryParse(m.Groups[2].Value, CultureInfo.InvariantCulture, out long s))
                list.Add((p, s));
        return list;
    }

    [GeneratedRegex(@"<[^<>]*attachment:(\d+):(\d+)[^<>]*>")]
    private static partial Regex TagPattern();

    /// <summary>The attached blocks whose element has a <c>compression</c> attribute: the streams of the decoders.</summary>
    public static List<(long Position, long Size)> FindCompressed(string xml)
    {
        var list = new List<(long, long)>();
        foreach (Match m in TagPattern().Matches(xml))
            if (m.Value.Contains("compression=", StringComparison.Ordinal)
                && long.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out long p) && long.TryParse(m.Groups[2].Value, CultureInfo.InvariantCulture, out long s))
                list.Add((p, s));
        return list;
    }

    /// <summary>Adds <paramref name="shift"/> to the position of every attached block.</summary>
    public static string Shift(string xml, long shift) => Pattern().Replace(xml, m =>
        long.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out long p) && (shift >= 0 ? p <= long.MaxValue - shift : p >= -shift)
            ? FormattableString.Invariant($"attachment:{p + shift}:{m.Groups[2].Value}")
            : m.Value);
}

/// <summary>
/// Mutates inputs at the level of their structure: the attributes and elements of the XML header, the preamble, the attached blocks and
/// compressed streams, the block index of data blocks files, the files of a unit; and at the level of bytes.
/// </summary>
public sealed partial class Mutator(Random random, IReadOnlyList<FuzzInput> seeds, IReadOnlyList<string> outsidePaths)
{
    private readonly Random _r = random;

    private T Pick<T>(IReadOnlyList<T> items) => items[_r.Next(items.Count)];

    private bool Chance(int oneIn) => _r.Next(oneIn) == 0;

    /// <summary>One to a few mutations of <paramref name="seed"/>.</summary>
    public FuzzInput Mutate(FuzzInput seed)
    {
        var input = seed;
        int rounds = Chance(3) ? 1 + _r.Next(4) : 1;
        for (int i = 0; i < rounds; i++) input = MutateOnce(input);
        return input;
    }

    private FuzzInput MutateOnce(FuzzInput input)
    {
        if (input.Files.Count > 1 && Chance(12)) return MutateUnit(input);
        string name = input.Files.Count == 1 || Chance(2) ? input.MainName : Pick(input.Files.Keys.ToList());
        byte[] file = input.Files[name];
        byte[] mutated;
        if (file.AsSpan().StartsWith("XISF0100"u8))
        {
            int choice = _r.Next(100);
            mutated = choice < 60 ? MutateXmlHeader(file) : choice < 80 ? MutateBlocks(file) : MutateBytes(file);
        }
        else if (file.AsSpan().StartsWith("XISB0100"u8))
        {
            mutated = Chance(2) ? MutateIndex(file) : MutateBytes(file);
        }
        else if (LooksLikeXml(file))
        {
            mutated = Chance(4) ? MutateBytes(file) : MutateXmlFile(file);
        }
        else
        {
            mutated = MutateBytes(file);
        }
        return input.With(name, mutated);
    }

    // ---- The files of a unit ----

    private FuzzInput MutateUnit(FuzzInput input)
    {
        var files = input.Files.ToDictionary();
        string other = Pick(files.Keys.Where(k => k != input.MainName).ToList());
        switch (_r.Next(3))
        {
            case 0:
                files.Remove(other);
                break;
            case 1:
                files[Pick(new[] { "BLOCKS.XISB", "other.xisb", "pixels.raw", "copy.xisb" })] = files[other];
                break;
            default:
                files[other] = Pick(seeds).Main;
                break;
        }
        return new FuzzInput(input.MainName, files);
    }

    // ---- Bytes ----

    private static readonly byte[] InterestingBytes = [0, 1, 0x7F, 0x80, 0xFF, (byte)'<', (byte)'>', (byte)'"', (byte)':', (byte)'&', 0xC0, 0xED, 0xEF, 0xFE];

    public byte[] MutateBytes(byte[] file)
    {
        var bytes = new List<byte>(file);
        int count = 1 + (Chance(2) ? _r.Next(8) : 0);
        for (int i = 0; i < count; i++)
        {
            switch (_r.Next(9))
            {
                case 0 when bytes.Count > 0:
                    bytes[_r.Next(bytes.Count)] ^= (byte)(1 << _r.Next(8));
                    break;
                case 1 when bytes.Count > 0:
                    bytes[_r.Next(bytes.Count)] = Pick(InterestingBytes);
                    break;
                case 2 when bytes.Count > 0:
                    bytes[_r.Next(bytes.Count)] = (byte)_r.Next(256);
                    break;
                case 3 when bytes.Count > 0:
                    bytes.RemoveAt(_r.Next(bytes.Count));
                    break;
                case 4:
                    bytes.Insert(_r.Next(bytes.Count + 1), (byte)_r.Next(256));
                    break;
                case 5 when bytes.Count > 1:
                {
                    int at = _r.Next(bytes.Count), length = Math.Min(bytes.Count - at, 1 + _r.Next(64));
                    bytes.RemoveRange(at, length);
                    break;
                }
                case 6 when bytes.Count > 1:
                {
                    int at = _r.Next(bytes.Count), length = Math.Min(bytes.Count - at, 1 + _r.Next(64));
                    bytes.InsertRange(_r.Next(bytes.Count), bytes.GetRange(at, length));
                    break;
                }
                case 7 when bytes.Count > 0:
                {
                    int keep = _r.Next(bytes.Count);
                    bytes.RemoveRange(keep, bytes.Count - keep);
                    break;
                }
                default:
                {
                    // A splice: the start of this file and the end of another.
                    byte[] other = Pick(seeds).Main;
                    int cut = bytes.Count == 0 ? 0 : _r.Next(bytes.Count);
                    int from = other.Length == 0 ? 0 : _r.Next(other.Length);
                    bytes.RemoveRange(cut, bytes.Count - cut);
                    bytes.AddRange(other.AsSpan(from).ToArray());
                    break;
                }
            }
        }
        return [.. bytes];
    }

    // ---- The preamble and the blocks of a file ----

    private byte[] MutateBlocks(byte[] file)
    {
        var header = XisfLayout.Header(file);
        byte[] bytes = (byte[])file.Clone();
        int choice = _r.Next(10);
        if (choice < 2 || header is null)
        {
            // The header length.
            uint length = header is { } h ? (uint)h.HeaderLength : 0;
            uint value = Pick(new[] { 0u, 1u, length - 1, length + 1, (uint)Math.Max(0, file.Length - 16), (uint)Math.Max(0, file.Length - 15),
                uint.MaxValue, 0x80000000u, (uint)Harness.TightOptions.MaxHeaderSize, (uint)Harness.TightOptions.MaxHeaderSize + 1, (uint)_r.Next() });
            if (bytes.Length >= 12) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), value);
            return bytes;
        }
        if (choice == 2)
        {
            if (Chance(2)) bytes[12 + _r.Next(4)] = (byte)_r.Next(256);
            else bytes[_r.Next(8)] ^= (byte)(1 << _r.Next(8));
            return bytes;
        }
        var blocks = Attachments.Find(header.Value.Xml).Where(b => b.Position >= 0 && b.Position < file.Length && b.Size > 0).ToList();
        if (blocks.Count == 0) return MutateBytes(file);
        // A compressed block more often: its decoder is the most intricate code that reads the bytes of a file.
        var compressed = Attachments.FindCompressed(header.Value.Xml).Where(blocks.Contains).ToList();
        var (position, size) = compressed.Count > 0 && Chance(2) ? Pick(compressed) : Pick(blocks);
        int start = (int)position, end = (int)Math.Min(file.Length, position + size);
        switch (choice)
        {
            case 3:
            case 4:
            {
                // A few bits of the block; near its start, where the headers of compressed streams are, more often.
                int n = 1 + _r.Next(4);
                for (int i = 0; i < n; i++)
                {
                    int at = Chance(2) ? start + _r.Next(Math.Min(16, end - start)) : start + _r.Next(end - start);
                    bytes[at] = Chance(2) ? (byte)(bytes[at] ^ (1 << _r.Next(8))) : Pick(InterestingBytes);
                }
                return bytes;
            }
            case 5:
                bytes.AsSpan(start, end - start).Fill(Chance(2) ? (byte)0 : (byte)0xFF);
                return bytes;
            case 6:
                for (int i = 0, at = start + _r.Next(end - start); i < 16 && at < end; i++, at++) bytes[at] = (byte)_r.Next(256);
                return bytes;
            case 7:
                // Truncated inside the block.
                return bytes[..(start + _r.Next(end - start))];
            case 8:
            {
                // The bytes of another block of the same file.
                var (p2, s2) = Pick(blocks);
                int length = (int)Math.Min(Math.Min(s2, file.Length - p2), end - start);
                file.AsSpan((int)p2, length).CopyTo(bytes.AsSpan(start));
                return bytes;
            }
            default:
                // More data after the end.
                return [.. bytes, .. new byte[1 + _r.Next(5000)]];
        }
    }

    // ---- The block index of a data blocks file ----

    private byte[] MutateIndex(byte[] file)
    {
        byte[] bytes = (byte[])file.Clone();
        var nodes = new List<int>();
        long position = 16;
        while (position >= 16 && position + 16 <= bytes.Length && nodes.Count < 64 && !nodes.Contains((int)position))
        {
            nodes.Add((int)position);
            position = (long)Math.Min(BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan((int)position + 8)), long.MaxValue);
        }
        if (nodes.Count == 0) return MutateBytes(file);
        int node = Pick(nodes);
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(node));
        ulong[] interesting = [0, 1, 15, 16, 17, (ulong)file.Length, (ulong)file.Length - 1, (ulong)file.Length + 1, ulong.MaxValue, ulong.MaxValue - 15,
            long.MaxValue, (ulong)long.MaxValue + 1, uint.MaxValue, (ulong)node, (ulong)(uint)_r.Next(), (ulong)Pick(nodes)];
        int elements = (int)Math.Min(count, (uint)Math.Max(0, (bytes.Length - node - 16) / 40));
        switch (_r.Next(8))
        {
            case 0:
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(node), Pick(new[] { 0u, 1u, count + 1, count - 1, uint.MaxValue, 0x10000u, 1025u, (uint)_r.Next() }));
                return bytes;
            case 1:
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(node + 8), Pick(interesting));
                return bytes;
            case 2:
                bytes[_r.Next(16)] = (byte)_r.Next(256);
                return bytes;
            case 3:
            {
                // A long chain of empty nodes, appended.
                int extra = Pick(new[] { 2, 100, 1023, 1024, 1025, 5000 });
                var tail = new byte[extra * 16];
                long start = bytes.Length;
                for (int i = 0; i < extra; i++)
                    BinaryPrimitives.WriteUInt64LittleEndian(tail.AsSpan(i * 16 + 8), i == extra - 1 ? 0 : (ulong)(start + (i + 1) * 16));
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(nodes[^1] + 8), (ulong)start);
                return [.. bytes, .. tail];
            }
            default:
            {
                if (elements == 0) return MutateBytes(file);
                int element = node + 16 + 40 * _r.Next(elements);
                int field = _r.Next(5);
                if (field == 0 && Chance(2))
                {
                    // The id of another element: a duplicate.
                    int other = node + 16 + 40 * _r.Next(elements);
                    bytes.AsSpan(other, 8).CopyTo(bytes.AsSpan(element));
                }
                else
                {
                    BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(element + field * 8), Pick(interesting));
                }
                return bytes;
            }
        }
    }

    // ---- The XML header ----

    [GeneratedRegex(@"\s([A-Za-z_][\w:.\-]*)\s*=\s*""([^""]*)""")]
    private static partial Regex AttributePattern();

    [GeneratedRegex(@"<([A-Za-z_][\w:.\-]*)")]
    private static partial Regex ElementPattern();

    private byte[] MutateXmlHeader(byte[] file)
    {
        var header = XisfLayout.Header(file);
        if (header is null) return MutateBlocks(file);
        var (xml, length) = header.Value;
        if (Chance(16)) return EncodingTrick(file, xml, length);
        return XisfLayout.ReplaceHeader(file, length, MutateXml(xml, file));
    }

    /// <summary>A header file of a distributed unit: the XML header alone, from its first byte.</summary>
    private byte[] MutateXmlFile(byte[] file)
    {
        string xml = Encoding.UTF8.GetString(file);
        return Chance(16) ? Encode(xml) : Encoding.UTF8.GetBytes(MutateXml(xml, file));
    }

    private string MutateXml(string xml, byte[] file) => _r.Next(94) switch
    {
        < 44 => ReplaceAttribute(xml, file),
        < 50 => RemoveAttribute(xml),
        < 56 => AddAttribute(xml, file),
        < 82 => Structural(xml, file),
        _ => TextTrick(xml),
    };

    /// <summary>Whether a file starts as an XML document (a header file of a distributed unit).</summary>
    public static bool LooksLikeXml(ReadOnlySpan<byte> file)
    {
        if (file.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) file = file[3..];
        file = file.TrimStart(" \t\r\n"u8);
        return file.Length > 0 && file[0] == (byte)'<';
    }

    private string ReplaceAttribute(string xml, byte[] file)
    {
        var matches = AttributePattern().Matches(xml);
        if (matches.Count == 0) return TextTrick(xml);
        var m = matches[_r.Next(matches.Count)];
        string element = ElementBefore(xml, m.Index);
        string value = Chance(6) ? Tweak(m.Groups[2].Value) : Escape(Value(m.Groups[1].Value, element, m.Groups[2].Value, xml, file));
        return xml[..m.Groups[2].Index] + value + xml[(m.Groups[2].Index + m.Groups[2].Length)..];
    }

    private static string ElementBefore(string xml, int index)
    {
        int open = xml.LastIndexOf('<', Math.Max(0, Math.Min(index, xml.Length - 1)));
        if (open < 0) return "";
        var m = ElementPattern().Match(xml, open);
        return m.Success && m.Index == open ? m.Groups[1].Value : "";
    }

    private string RemoveAttribute(string xml)
    {
        var matches = AttributePattern().Matches(xml);
        if (matches.Count == 0) return TextTrick(xml);
        var m = matches[_r.Next(matches.Count)];
        return xml[..m.Index] + xml[(m.Index + m.Length)..];
    }

    private static readonly string[] KnownAttributes =
    [
        "geometry", "sampleFormat", "location", "compression", "subblocks", "checksum", "byteOrder", "colorSpace", "pixelStorage", "bounds",
        "offset", "orientation", "imageType", "id", "uuid", "uid", "ref", "type", "value", "length", "rows", "columns", "encoding",
        "pattern", "width", "height", "horizontal", "vertical", "unit", "m", "s", "h", "l", "r", "x", "y", "Y", "gamma", "name", "comment", "format",
    ];

    private string AddAttribute(string xml, byte[] file)
    {
        var matches = ElementPattern().Matches(xml);
        if (matches.Count == 0) return TextTrick(xml);
        var m = matches[_r.Next(matches.Count)];
        string name = Pick(KnownAttributes);
        string value = Escape(Value(name, m.Groups[1].Value, "", xml, file));
        int at = m.Index + m.Length;
        return xml[..at] + $" {name}=\"{value}\"" + xml[at..];
    }

    private string Tweak(string value)
    {
        if (value.Length == 0) return Pick(Numbers);
        var chars = value.ToCharArray();
        int i = _r.Next(chars.Length);
        switch (_r.Next(4))
        {
            case 0: chars[i] = (char)(chars[i] + (Chance(2) ? 1 : -1)); break;
            case 1: return Escape(value[..i] + value[(i + 1)..]);
            case 2: return Escape(value[..i] + Pick(new[] { ":", ",", " ", "0", "9", "-", ".", "+sh", "\t" }) + value[i..]);
            default: return Escape(value + value);
        }
        return Escape(new string(chars));
    }

    /// <summary>Escapes a value for an attribute, except now and then: a raw value breaks the XML in a way of its own.</summary>
    private string Escape(string value)
    {
        if (Chance(30)) return value;
        var text = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            text.Append(c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '"' => "&quot;",
                _ when c < 0x20 => $"&#x{(int)c:x};",
                _ => c.ToString(),
            });
        }
        return text.ToString();
    }

    // ---- Values of attributes ----

    private static readonly string[] Numbers =
    [
        "0", "1", "-1", "2", "3", "7", "8", "15", "16", "255", "256", "1023", "1024", "1025", "4095", "4096", "4097", "65535", "65536",
        "2147483647", "2147483648", "-2147483648", "4294967295", "4294967296", "9007199254740993", "9223372036854775807",
        "9223372036854775808", "-9223372036854775808", "18446744073709551615", "18446744073709551616", "99999999999999999999999999",
        " 5", "+5", "05", "5 ", "0x10", "1e3", "\u0661\u0662", "\uff15", "", "-0", "NaN", "Infinity", "-Infinity", "1.5", "1e308", "1e309",
        "4.9e-324", "\u221e", "1,5", "1 000", "0x1f", "0X1F", "0b101", "0B", "0o17", "0x", "-0x1", "0x10000000000000000", "0xffffffffffffffff",
        "+Inf", "-Inf", "inf", "0x1111", "1_000",
    ];

    private string Number(byte[] file)
    {
        if (Chance(4)) return (file.Length + _r.Next(-20, 20)).ToString(CultureInfo.InvariantCulture);
        if (Chance(6)) return _r.NextInt64().ToString(CultureInfo.InvariantCulture);
        return Pick(Numbers);
    }

    private static readonly string[] SampleFormatNames =
        ["UInt8", "UInt16", "UInt32", "UInt64", "Float32", "Float64", "Complex32", "Complex64", "Int8", "Int16", "uint8", "Float128", "", "UInt8 ", "UInt16,UInt8"];

    private static readonly string[] Codecs =
        ["zlib", "lz4", "lz4hc", "zstd", "zlib+sh", "lz4+sh", "lz4hc+sh", "zstd+sh", "rar", "", "zlib+sh+sh", "ZLIB", " zstd", "lz4+SH", "+sh", "bzip2"];

    private static readonly string[] PropertyTypeNames =
    [
        "Boolean", "Int8", "UInt8", "Int16", "UInt16", "Int32", "UInt32", "Int64", "UInt64", "Float32", "Float64", "Complex32", "Complex64",
        "String", "TimePoint", "I8Vector", "UI8Vector", "I16Vector", "UI16Vector", "I32Vector", "UI32Vector", "I64Vector", "UI64Vector",
        "F32Vector", "F64Vector", "C32Vector", "C64Vector", "I8Matrix", "UI8Matrix", "I16Matrix", "UI16Matrix", "I32Matrix", "UI32Matrix",
        "I64Matrix", "UI64Matrix", "F32Matrix", "F64Matrix", "C32Matrix", "C64Matrix", "Byte", "Short", "UShort", "Int", "UInt", "Float",
        "Double", "ByteArray", "IVector", "UIVector", "Vector", "ByteMatrix", "IMatrix", "UIMatrix", "Matrix", "Unknown", "", "string", "Int128",
        "UInt128", "Float128", "Complex128", "I128Vector", "UI128Vector", "F128Vector", "C128Vector", "I128Matrix", "UI128Matrix", "F128Matrix",
        "C128Matrix", "Table", "Complex", "Int256",
    ];

    private string Value(string attribute, string element, string old, string xml, byte[] file)
    {
        switch (attribute)
        {
            case "geometry": return Geometry(file);
            case "sampleFormat": return Pick(SampleFormatNames);
            case "location": return Location(old, file);
            case "compression": return Compression(old, file);
            case "subblocks": return Subblocks(old, file);
            case "checksum": return Checksum();
            case "byteOrder": return Pick(new[] { "big", "little", "Big", " little", "", "middle", "big little" });
            case "type": return Pick(PropertyTypeNames);
            case "colorSpace": return Pick(new[] { "Gray", "RGB", "CIELab", "rgb", "", "CMYK", "Grey" });
            case "pixelStorage": return Pick(new[] { "Planar", "Normal", "planar", "", "Interleaved" });
            case "orientation": return Pick(new[] { "0", "flip", "90", "90;flip", "-90", "-90;flip", "180", "180;flip", "45", "flip;90", ";", "" });
            case "bounds": return $"{Pick(Numbers)}:{Pick(Numbers)}";
            case "version": return Pick(new[] { "1.0", "2.0", " 1.0 ", "1.00", "", "1" });
            case "encoding": return Pick(new[] { "base64", "hex", "base32", "Base64", "", "base64url" });
            case "uid":
            case "ref":
            case "id":
                return Ids(xml);
            case "uuid": return Pick(new[] { "9b4bbd3a-49b9-4b7e-bf0a-24e3d1e40a7c", "", "not-a-uuid", new string('f', 5000) });
            case "pattern": return Pick(new[] { "RGGB", "GRBG", "", "R", "RGGBX", "RGGB0", "????", new string('R', 4096) });
            case "unit": return Pick(new[] { "inch", "cm", "", "mm", "INCH" });
            case "m" or "s" or "h" or "l" or "r": return string.Join(":", Enumerable.Range(0, Pick(new[] { 1, 3, 4, 5 })).Select(_ => Pick(Numbers)));
            case "x" or "y" or "Y": return string.Join(":", Enumerable.Range(0, Pick(new[] { 2, 3, 4 })).Select(_ => Pick(Numbers)));
            case "Algorithm":
                return Pick(new[] { "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256", "http://www.w3.org/2000/09/xmldsig#rsa-sha1",
                    "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256", "http://www.w3.org/2001/10/xml-exc-c14n#",
                    "http://www.w3.org/TR/2001/REC-xml-c14n-20010315", "http://www.w3.org/2006/12/xml-c14n11#WithComments",
                    "http://www.w3.org/2000/09/xmldsig#enveloped-signature", "http://www.w3.org/TR/1999/REC-xslt-19991116", "", "urn:unknown" });
            case "URI": return Pick(new[] { "", "#", "#xisf", "#xpointer(/)", "http://example.invalid/x", "file:///C:/Windows/win.ini", Ids(xml) });
            case "gamma": return Pick(new[] { "sRGB", "srgb", "2.2", "0", "-1", "NaN", "" });
            case "value":
                return element == "FITSKeyword"
                    ? Pick(new[] { "'", "''", "'a''b'", "T", new string('x', 1000) })
                    : Pick(Numbers.Concat(["true", "false", "2025-08-22T11:08:07Z", "2025-13-45T99:99:99", "0000-01-01T00:00:00"]).ToArray());
            default:
                if (Chance(3)) return new string(Pick(new[] { 'a', ':', '9', '\u00e9' }), Pick(new[] { 1, 255, 256, 5000, 70000 }));
                return Number(file);
        }
    }

    private string Geometry(byte[] file)
    {
        int dims = Pick(new[] { 1, 2, 2, 2, 3, 3, 4, 5, 64, 65, 300 });
        var parts = new List<string>();
        for (int i = 0; i < dims; i++)
            parts.Add(Chance(3) ? Pick(new[] { "1", "2", "3", "4", "8" }) : Chance(2) ? Number(file) : _r.Next(1, 3000).ToString(CultureInfo.InvariantCulture));
        if (Chance(20)) parts.Add("");
        return string.Join(Chance(30) ? "," : ":", parts);
    }

    private string Location(string old, byte[] file)
    {
        var header = XisfLayout.Header(file);
        long headerEnd = 16 + (header?.HeaderLength ?? 0);
        var blocks = header is null ? [] : Attachments.Find(header.Value.Xml);
        switch (_r.Next(10))
        {
            case 0:
                return Pick(new[] { "inline:base64", "inline:hex", "inline:", "inline:base32", "inline", "embedded", "embedded:x", "", "attachment", "attachment:1",
                    "attachment:1:2:3", "ATTACHMENT:4096:1" });
            case 1:
            case 2:
            case 3:
            {
                string position = Chance(2) && blocks.Count > 0
                    ? (Pick(blocks).Position + Pick(new[] { 0, 0, 1, -1, 4096, -4096 })).ToString(CultureInfo.InvariantCulture)
                    : Pick(new[] { headerEnd.ToString(CultureInfo.InvariantCulture), (headerEnd - 1).ToString(CultureInfo.InvariantCulture), "0", "16",
                        file.Length.ToString(CultureInfo.InvariantCulture), Number(file) });
                string size = Chance(2) && blocks.Count > 0 ? (Pick(blocks).Size + Pick(new[] { 0, 0, 1, -1, 1000 })).ToString(CultureInfo.InvariantCulture) : Number(file);
                return $"attachment:{position}:{size}";
            }
            case 4:
            case 5:
            case 6:
            {
                string id = Chance(3) ? "" : ":" + Pick(new[] { "0x1111", "0x2222", "1111", "4369", "0", "", "0xffffffffffffffff", "0x10000000000000000",
                    "18446744073709551615", "18446744073709551616", "-1", "xyz", " 0x1111", "0b1000100010001", "0o10421", IdOf(old) });
                return $"path({PathReference()}){id}";
            }
            case 7:
            {
                string url = Pick(new[] { "http://example.invalid/a.xisb", "https://example.invalid/a.xisb", "file:///C:/Windows/win.ini", "FILE:///etc/passwd",
                    "\\\\fuzz.invalid\\share\\x.xisb", "data:,abc", "relative/x.xisb", "javascript:alert(1)", "http://[::1]/", "", "http://", "ftp://h/x" });
                return $"url({url}){(Chance(2) ? ":1111" : "")}";
            }
            default:
                return Tweak(old);
        }
    }

    /// <summary>The index id of a <c>path(...)</c> or <c>url(...)</c> location, as written.</summary>
    private static string IdOf(string location)
    {
        int close = location.LastIndexOf(')');
        return close >= 0 && close + 2 <= location.Length ? location[(close + 2)..] : "";
    }

    private string PathReference()
    {
        string outside = Pick(outsidePaths);
        return Pick(new[]
        {
            "blocks.xisb", "@header_dir/blocks.xisb", "pixels.raw", "plain.xisb", "zstd.xisb", "copy.xisb", "./blocks.xisb", "BLOCKS.XISB",
            "../" + Harness.CanaryName, "..\\" + Harness.CanaryName, "@header_dir/../" + Harness.CanaryName, "sub/../../" + Harness.CanaryName,
            "../outside/" + Harness.CanaryName, "link/" + Harness.CanaryName, "@header_dir/link/" + Harness.CanaryName, "../allowed/allowed.xisb",
            outside, outside.Replace('\\', '/'), "\\\\?\\" + outside, "\\\\.\\" + outside, "\\\\fuzz.invalid\\C$\\Windows\\win.ini", "C:..\\x.xisb", "\\x.xisb",
            "/etc/passwd", "CON", "NUL.xisb", "aux", "COM1.txt", "blocks.xisb:stream", "", " ", new string('a', 300) + ".xisb",
            string.Concat(Enumerable.Repeat("a/", 3000)) + "x", "@header_dir", "@header_dirx/a", "%2e%2e/" + Harness.CanaryName,
            "\uff0e\uff0e/" + Harness.CanaryName, "blocks.xisb/", "blocks.xisb.", "link", "sub", ".", "..", "@header_dir/", "a\u0000b",
        });
    }

    private string Compression(string old, byte[] file)
    {
        string[] parts = old.Split(':');
        long size = parts.Length > 1 && long.TryParse(parts[1], CultureInfo.InvariantCulture, out long s) ? s : 1000;
        string codec = Chance(4) ? parts[0] : Pick(Codecs);
        string sizeText = Chance(2) ? (size + Pick(new[] { 0, 1, -1, 2, 100, -100 })).ToString(CultureInfo.InvariantCulture) : Number(file);
        return _r.Next(5) switch
        {
            0 => codec,
            1 or 2 => $"{codec}:{sizeText}",
            3 => $"{codec}:{sizeText}:{Pick(new[] { "0", "1", "2", "3", "4", "8", "16", "1024", "1025", "-1", "", Pick(Numbers) })}",
            _ => $"{codec}:{sizeText}:2:extra",
        };
    }

    private string Subblocks(string old, byte[] file)
    {
        var pairs = old.Split(':').Select(p => p.Split(',')).Where(p => p.Length == 2).ToList();
        if (pairs.Count > 0 && Chance(2))
        {
            // Change one number of an existing list.
            var pair = Pick(pairs);
            int which = _r.Next(2);
            pair[which] = Chance(2) && long.TryParse(pair[which], CultureInfo.InvariantCulture, out long v)
                ? (v + Pick(new[] { 1, -1, 2 })).ToString(CultureInfo.InvariantCulture)
                : Number(file);
            return string.Join(":", pairs.Select(p => string.Join(",", p)));
        }
        int count = Pick(new[] { 1, 2, 3, 10, 1000 });
        return string.Join(":", Enumerable.Range(0, count).Select(_ => $"{Number(file)},{Number(file)}"));
    }

    private string Checksum()
    {
        string algorithm = Pick(new[] { "sha-1", "sha1", "sha-256", "sha256", "sha-512", "sha512", "sha3-256", "sha3-512", "SHA-1", "md5", "crc32", "" });
        int length = Pick(new[] { 0, 1, 39, 40, 41, 63, 64, 128, 129, 5000 });
        var digest = new StringBuilder(length);
        for (int i = 0; i < length; i++) digest.Append("0123456789abcdefABCDEFxz"[_r.Next(Chance(10) ? 24 : 16)]);
        return _r.Next(6) switch
        {
            0 => algorithm,
            1 => $"{algorithm}:{digest}:{digest}",
            _ => $"{algorithm}:{digest}",
        };
    }

    [GeneratedRegex(@"\b(?:uid|ref)=""([^""]*)""")]
    private static partial Regex UidPattern();

    private string Ids(string xml)
    {
        var ids = UidPattern().Matches(xml).Select(m => m.Groups[1].Value).ToList();
        if (ids.Count > 0 && Chance(2)) return Pick(ids);
        return Pick(new[] { "a", "img", "p1", "", " a", "_x", "1abc", "Light_001", "a:b", new string('u', 300) });
    }

    // ---- Structure ----

    private static readonly XNamespace X = Seeds.Ns;

    private string Structural(string xml, byte[] file)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
        }
        catch (System.Xml.XmlException)
        {
            return TextTrick(xml);
        }
        var root = document.Root!;
        var elements = root.Descendants().ToList();
        var containers = new List<XElement> { root };
        containers.AddRange(elements.Where(e => e.Name.LocalName is "Image" or "Metadata" or "Property" or "Thumbnail"));
        switch (_r.Next(10))
        {
            case 0 when elements.Count > 0:
                Pick(elements).Remove();
                break;
            case 1 when elements.Count > 0:
            {
                var e = Pick(elements);
                int copies = Pick(new[] { 1, 1, 2, 50 });
                for (int i = 0; i < copies; i++) e.AddAfterSelf(new XElement(e));
                break;
            }
            case 2 when elements.Count > 1:
            {
                var e = Pick(elements);
                var target = Pick(containers);
                if (!target.AncestorsAndSelf().Contains(e))
                {
                    e.Remove();
                    target.Add(e);
                }
                break;
            }
            case 3:
            case 4:
                AddReferences(root, elements, containers);
                break;
            case 5:
            {
                // Deep nesting around an element or alone.
                int depth = Pick(new[] { 10, 62, 63, 64, 65, 200, 3000 });
                XElement inner = elements.Count > 0 && Chance(2) ? new XElement(Pick(elements)) : new XElement(X + "Leaf");
                for (int i = 0; i < depth; i++) inner = new XElement(Chance(3) ? X + "Image" : X + "Nest", inner);
                Pick(containers).Add(inner);
                break;
            }
            case 6:
            case 7:
                Pick(containers).Add(NewElement(file, xml));
                break;
            case 8 when elements.Count > 0:
            {
                var e = Pick(elements);
                e.Value = Pick(new[] { "", "AAAA", "AAA", "====", "0", "0x00", "zz", new string('A', 4096), "AA AA\n\tAA==", "\u00e9\u00e9", "000", "<", "&amp;" });
                break;
            }
            default:
            {
                if (elements.Count < 2) break;
                // Swap the attributes of two elements.
                var (a, b) = (Pick(elements), Pick(elements));
                var aAttributes = a.Attributes().ToList();
                var bAttributes = b.Attributes().ToList();
                a.ReplaceAttributes(bAttributes.Select(x => new XAttribute(x)));
                b.ReplaceAttributes(aAttributes.Select(x => new XAttribute(x)));
                break;
            }
        }
        string declaration = xml.StartsWith("<?xml", StringComparison.Ordinal) ? xml[..(xml.IndexOf("?>", StringComparison.Ordinal) + 2)] : "";
        try
        {
            return declaration + document.Root!.ToString(SaveOptions.DisableFormatting);
        }
        catch (Exception e) when (e is ArgumentException or System.Xml.XmlException)
        {
            // A character that XML cannot hold (parsed from a character reference), a namespace declared twice by the swaps: the text
            // tricks reach these another way.
            return TextTrick(xml);
        }
    }

    private void AddReferences(XElement root, List<XElement> elements, List<XElement> containers)
    {
        if (elements.Count == 0) return;
        var target = Pick(elements);
        string uid = (string?)target.Attribute("uid") ?? "u" + _r.Next(1000).ToString(CultureInfo.InvariantCulture);
        target.SetAttributeValue("uid", uid);
        switch (_r.Next(6))
        {
            case 0:
                // A cycle: a reference inside its own target.
                target.Add(new XElement(X + "Reference", new XAttribute("ref", uid)));
                break;
            case 1:
            {
                // An expansion bomb: levels of elements that each refer many times to the level below.
                string below = uid;
                int levels = Pick(new[] { 2, 4, 8 });
                for (int level = 0; level < levels; level++)
                {
                    string name = $"bomb{level}";
                    var e = new XElement(X + "Bomb", new XAttribute("uid", name));
                    for (int i = 0; i < 10; i++) e.Add(new XElement(X + "Reference", new XAttribute("ref", below)));
                    root.Add(e);
                    below = name;
                }
                root.Add(new XElement(X + "Reference", new XAttribute("ref", below)));
                break;
            }
            case 2:
                // A second element with the same uid.
                Pick(elements).SetAttributeValue("uid", uid);
                Pick(containers).Add(new XElement(X + "Reference", new XAttribute("ref", uid)));
                break;
            case 3:
                // A chain of references.
                root.Add(new XElement(X + "Reference", new XAttribute("uid", "chain"), new XAttribute("ref", uid)));
                Pick(containers).Add(new XElement(X + "Reference", new XAttribute("ref", "chain")));
                break;
            case 4:
                Pick(containers).Add(new XElement(X + "Reference", Chance(2) ? new XAttribute("ref", "missing") : null));
                break;
            default:
            {
                int count = Pick(new[] { 1, 2, 30 });
                for (int i = 0; i < count; i++) Pick(containers).Add(new XElement(X + "Reference", new XAttribute("ref", uid)));
                break;
            }
        }
    }

    private XElement NewElement(byte[] file, string xml)
    {
        string location = Location("inline:base64", file);
        switch (_r.Next(9))
        {
            case 0:
            {
                var p = new XElement(X + "Property", new XAttribute("id", Pick(new[] { "A", "XISF:Thing", "a:b:c", "", "1", "A B" })),
                    new XAttribute("type", Pick(PropertyTypeNames)));
                if (Chance(2)) p.SetAttributeValue("value", Pick(Numbers));
                if (Chance(2)) p.SetAttributeValue("location", location);
                if (Chance(2)) p.SetAttributeValue(Pick(new[] { "length", "rows", "columns" }), Number(file));
                if (Chance(3)) p.SetAttributeValue("columns", Number(file));
                if (Chance(3)) p.Value = Pick(new[] { "AAAA", "00ff", "text", "" });
                return p;
            }
            case 1:
                return new XElement(X + "Image", new XAttribute("geometry", Geometry(file)), new XAttribute("sampleFormat", Pick(SampleFormatNames)),
                    new XAttribute("location", location), Chance(2) ? new XAttribute("compression", Compression("zlib:16", file)) : null, "AAAA");
            case 2:
                return new XElement(X + "Thumbnail", new XAttribute("geometry", Geometry(file)), new XAttribute("sampleFormat", Pick(SampleFormatNames)),
                    new XAttribute("location", location), Chance(2) ? new XAttribute("colorSpace", "RGB") : null, "AAAA");
            case 3:
                return new XElement(X + "ICCProfile", new XAttribute("location", location), "AAECAw==");
            case 4:
                return new XElement(X + "ColorFilterArray", new XAttribute("pattern", Value("pattern", "", "", xml, file)),
                    new XAttribute("width", Number(file)), new XAttribute("height", Number(file)));
            case 5:
                return new XElement(X + "FITSKeyword", new XAttribute("name", Pick(new[] { "A", "", "HISTORY" })), new XAttribute("value", "'x'"),
                    Chance(2) ? new XAttribute("comment", new string('c', 100)) : null);
            case 6:
                return new XElement(X + "Data", new XAttribute("encoding", Value("encoding", "", "", xml, file)),
                    Chance(2) ? new XAttribute("compression", Compression("zlib:16", file)) : null, "eJwDAAAAAAE=");
            case 7:
                return new XElement("{urn:unknown}Extra", new XAttribute("location", location),
                    new XElement("{urn:unknown}Child", new XAttribute("location", Location("", file))));
            default:
                return new XElement(X + Pick(new[] { "Resolution", "DisplayFunction", "RGBWorkingSpace", "Metadata", "Reference" }),
                    KnownAttributes.Where(_ => Chance(4)).Select(a => new XAttribute(a, Value(a, "", "", xml, file))));
        }
    }

    // ---- Text ----

    private string TextTrick(string xml)
    {
        int at = xml.Length == 0 ? 0 : _r.Next(xml.Length);
        switch (_r.Next(10))
        {
            case 0:
            {
                // A DTD with entities: it must be refused, never expanded or fetched.
                string dtd = Chance(2)
                    ? "<!DOCTYPE xisf [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\"><!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;\">]>"
                    : "<!DOCTYPE xisf [<!ENTITY x SYSTEM \"file:///C:/Windows/win.ini\">]>";
                int root = xml.IndexOf("<xisf", StringComparison.Ordinal);
                return root < 0 ? dtd + xml : xml[..root] + dtd + xml[root..].Replace("</xisf>", "<Property id=\"E\" type=\"String\">&c;&x;</Property></xisf>");
            }
            case 1: return xml[..at];
            case 2:
                return xml[..at] + Pick(new[] { "\u0001", "\ud800", "\uffff", "\u0000", "]]>", "<![CDATA[x]]>", "<?xml version=\"1.0\"?>", "&unknown;", "&#0;", "&#xD800;" }) + xml[at..];
            case 3: return xml + Pick(new[] { "<xisf version=\"1.0\"/>", "garbage", "<!-- -->", " " });
            case 4: return xml.Replace("</xisf>", "");
            case 5: return xml.Replace("version=\"1.0\"", Pick(new[] { "version=\"2.0\"", "", "version=\"1.0\" version=\"1.0\"" }));
            case 6: return xml.Replace($"xmlns=\"{Seeds.Ns}\"", Pick(new[] { "", "xmlns=\"urn:other\"", $"xmlns:x=\"{Seeds.Ns}\"", $"xmlns=\"{Seeds.Ns}/\"" }));
            case 7: return xml.Replace("<Image ", "<Image " + string.Concat(Enumerable.Range(0, Pick(new[] { 10, 5000 })).Select(i => $"a{i}=\"{i}\" ")));
            case 8: return xml.Replace("<Image", "<" + Pick(new[] { "image", "IMAGE", "x:Image", "Image xmlns=\"urn:other\"" }));
            default: return xml[..at] + new string(' ', Pick(new[] { 1, 100, 100_000 })) + xml[at..];
        }
    }

    /// <summary>Encodes the header in another encoding, adds a byte order mark, or puts invalid UTF-8 in it.</summary>
    private byte[] EncodingTrick(byte[] file, string xml, int length)
    {
        byte[] text = Encode(xml);
        // The blocks stay where they are when the new header fits; otherwise the file is made of the header alone.
        if (text.Length <= length)
        {
            byte[] result = (byte[])file.Clone();
            text.CopyTo(result, 16);
            result.AsSpan(16 + text.Length, length - text.Length).Clear();
            return result;
        }
        var alone = new byte[16 + text.Length];
        file.AsSpan(0, 16).CopyTo(alone);
        BinaryPrimitives.WriteUInt32LittleEndian(alone.AsSpan(8), (uint)text.Length);
        text.CopyTo(alone, 16);
        return alone;
    }

    private byte[] Encode(string xml)
    {
        byte[] text;
        switch (_r.Next(5))
        {
            case 0:
                text = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(xml)];
                break;
            case 1:
                text = Encoding.Unicode.GetBytes(xml.Replace("encoding=\"UTF-8\"", "encoding=\"UTF-16\""));
                if (Chance(2)) text = [.. Encoding.Unicode.GetPreamble(), .. text];
                break;
            case 2:
                text = Encoding.Latin1.GetBytes(xml.Replace("encoding=\"UTF-8\"",
                    Pick(new[] { "encoding=\"ISO-8859-1\"", "encoding=\"bogus\"", "encoding=\"ASCII\"", "encoding=\"UTF-32\"" })));
                break;
            case 3:
            {
                text = Encoding.UTF8.GetBytes(xml);
                int at = _r.Next(text.Length + 1);
                byte[] invalid = Pick(new[] { new byte[] { 0xC0, 0x80 }, [0xED, 0xA0, 0x80], [0xFF], [0xF4, 0x90, 0x80, 0x80], [0xE2, 0x82] });
                text = [.. text[..at], .. invalid, .. text[at..]];
                break;
            }
            default:
                text = Encoding.UTF32.GetBytes(xml);
                break;
        }
        return text;
    }
}
