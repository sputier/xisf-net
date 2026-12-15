using System.Globalization;
using System.Numerics;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Eleris.XisfNet.Blocks;

namespace Eleris.XisfNet;

/// <summary>Reads and writes <c>Property</c> elements, and the text form of scalar values.</summary>
internal static class PropertyCodec
{
    /// <summary>The attributes of a data block, removed from an element whose block is written again.</summary>
    internal static readonly string[] BlockAttributes = ["location", "byteOrder", "checksum", "compression", "subblocks"];

    /// <summary>A property element whose value may need the bytes of an attached block.</summary>
    internal sealed class Pending(XElement element, string id, string typeName, XisfPropertyType type, StoredBlock? block, string context,
        Action<XisfProperty> store)
    {
        public StoredBlock? Block => block;

        /// <summary>Builds the property from the bytes of its block (null when it has none) and stores it in its collection.</summary>
        public void Complete(byte[]? bytes) => store(Build(element, id, typeName, type, block, bytes, context));
    }

    /// <summary>Reads the header part of a property element. The value is built by <see cref="Pending.Complete"/>.</summary>
    public static Pending Parse(XElement element, string owner, ByteSource? source, BlockResources? resources, XisfReadOptions options, ReadBudget budget,
        List<StoredBlock> attachments, Action<XisfProperty> store)
    {
        string id = (string?)element.Attribute("id") ?? throw new XisfException($"{owner}: a Property element has no id attribute.");
        string context = $"{owner}, property '{id}'";
        string typeName = (string?)element.Attribute("type") ?? throw new XisfException($"{context}: the type attribute is missing.");
        var type = PropertyTypes.FromName(typeName.Trim());
        var block = StoredBlock.Parse(element, context, source, options, budget, resources);
        if (block?.Info.Location == XisfBlockLocation.Attachment) attachments.Add(block);
        return new Pending(element, id, typeName, type, block, context, store);
    }

    private static XisfProperty Build(XElement element, string id, string typeName, XisfPropertyType type, StoredBlock? block, byte[]? bytes,
        string context)
    {
        string? comment = (string?)element.Attribute("comment");
        string? format = (string?)element.Attribute("format");
        var info = block?.Info;
        if (type == XisfPropertyType.Unknown)
        {
            object raw = bytes ?? (object)((string?)element.Attribute("value") ?? StoredBlock.Text(element));
            return new XisfProperty(id, type, typeName, raw, comment, format, info, new XElement(element));
        }

        var entry = PropertyTypes.Get(type);
        object value;
        switch (entry.Shape)
        {
            case PropertyTypes.Shape.String:
                // Section 11.1.6 gives a string no value attribute; some writers use one, read when the element has no text.
                value = bytes is not null ? DecodeUtf8(bytes, context)
                    : element.Attribute("value") is { } attribute && !element.Nodes().OfType<XText>().Any() ? attribute.Value
                    : StoredBlock.Text(element);
                break;
            case PropertyTypes.Shape.Scalar or PropertyTypes.Shape.TimePoint:
                string text = (string?)element.Attribute("value") ?? StoredBlock.Text(element);
                value = ParseScalar(text, type, context);
                break;
            case PropertyTypes.Shape.Vector:
            {
                long length = ParseCount(element, "length", context);
                var array = entry.NewVector!(CheckSize(length, 1, entry.ItemSize, bytes, block, context));
                Fill(array, entry, bytes, block);
                value = array;
                break;
            }
            default:
            {
                long rows = ParseCount(element, "rows", context), columns = ParseCount(element, "columns", context);
                CheckSize(rows, columns, entry.ItemSize, bytes, block, context);
                var array = entry.NewMatrix!((int)rows, (int)columns);
                Fill(array, entry, bytes, block);
                value = array;
                break;
            }
        }
        return new XisfProperty(id, type, typeName, value, comment, format, info, null);
    }

    private static string DecodeUtf8(byte[] bytes, string context)
    {
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException e)
        {
            throw new XisfException($"{context}: the string is not valid UTF-8.", e);
        }
    }

    private static long ParseCount(XElement element, string name, string context)
    {
        string? text = (string?)element.Attribute(name);
        if (text is null) throw new XisfException($"{context}: the {name} attribute is missing.");
        if (!long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long value))
            throw new XisfException($"{context}: the {name} '{text}' is not a valid count.");
        return value;
    }

    /// <summary>Checks that the block holds exactly the items announced, and returns their number.</summary>
    private static int CheckSize(long a, long b, int itemSize, byte[]? bytes, StoredBlock? block, string context)
    {
        if (a > int.MaxValue || b > int.MaxValue) throw new XisfException($"{context}: the size {a} x {b} is too large.");
        long count;
        try
        {
            count = checked(a * b);
            _ = checked(count * itemSize);
        }
        catch (OverflowException)
        {
            throw new XisfException($"{context}: the size {a} x {b} is too large.");
        }
        long actual = bytes?.Length ?? 0;
        if (block is null && count > 0) throw new XisfException($"{context}: the property has {count} items but no data block.");
        if (count * itemSize != actual)
            throw new XisfException($"{context}: {count} items of {itemSize} bytes are announced, but the data block holds {actual} bytes.");
        return (int)count;
    }

    private static void Fill(Array array, PropertyTypes.Entry entry, byte[]? bytes, StoredBlock? block)
    {
        if (bytes is null || bytes.Length == 0) return;
        var target = PropertyTypes.Bytes(array, entry.ItemSize);
        bytes.CopyTo(target);
        if (Endian.MustSwap(block!.Info.ByteOrder)) Endian.SwapInPlace(target, entry.ComponentSize);
    }

    // ---- Text of scalar values ----

    public static object ParseScalar(string text, XisfPropertyType type, string context)
    {
        string t = text.Trim();
        var culture = CultureInfo.InvariantCulture;
        object? value = type switch
        {
            XisfPropertyType.Boolean => t.ToLowerInvariant() switch { "true" or "1" => true, "false" or "0" => false, _ => null },
            XisfPropertyType.Int8 => TryParseInteger(t, sbyte.MinValue, sbyte.MaxValue, out var v) ? (sbyte)v : null,
            XisfPropertyType.UInt8 => TryParseInteger(t, 0, byte.MaxValue, out var v) ? (byte)v : null,
            XisfPropertyType.Int16 => TryParseInteger(t, short.MinValue, short.MaxValue, out var v) ? (short)v : null,
            XisfPropertyType.UInt16 => TryParseInteger(t, 0, ushort.MaxValue, out var v) ? (ushort)v : null,
            XisfPropertyType.Int32 => TryParseInteger(t, int.MinValue, int.MaxValue, out var v) ? (int)v : null,
            XisfPropertyType.UInt32 => TryParseInteger(t, 0, uint.MaxValue, out var v) ? (uint)v : null,
            XisfPropertyType.Int64 => TryParseInteger(t, long.MinValue, long.MaxValue, out var v) ? (long)v : null,
            XisfPropertyType.UInt64 => TryParseInteger(t, 0, ulong.MaxValue, out var v) ? (ulong)v : null,
            XisfPropertyType.Float32 => TryParseDouble(t, out double f) ? (float)f : null,
            XisfPropertyType.Float64 => TryParseDouble(t, out double d) ? d : null,
            XisfPropertyType.Complex32 => TryParseComplex(t, out double re, out double im) ? new XisfComplex32((float)re, (float)im) : null,
            XisfPropertyType.Complex64 => TryParseComplex(t, out double re, out double im) ? new Complex(re, im) : null,
            XisfPropertyType.TimePoint => DateTimeOffset.TryParse(t, culture, DateTimeStyles.AssumeUniversal, out var time) ? time : null,
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
        return value ?? throw new XisfException($"{context}: '{text}' is not a valid {type} value.");
    }

    /// <summary>
    /// An integer in one of the forms of sections 8.3.1 and 8.3.2: decimal with an optional sign, or binary (<c>0b</c>), octal (<c>0o</c>)
    /// or hexadecimal (<c>0x</c>) without sign. The value must fit the type: <c>0xff</c> is 255, too large for an <c>Int8</c>.
    /// </summary>
    internal static bool TryParseInteger(string t, Int128 min, Int128 max, out Int128 value)
    {
        value = 0;
        if (t.Length > 2 && t[0] == '0' && char.ToLowerInvariant(t[1]) is 'b' or 'o' or 'x')
        {
            int radix = char.ToLowerInvariant(t[1]) switch { 'b' => 2, 'o' => 8, _ => 16 };
            foreach (char c in t.AsSpan(2))
            {
                int digit = char.IsAsciiDigit(c) ? c - '0' : char.IsAsciiHexDigitLower(c) ? c - 'a' + 10 : char.IsAsciiHexDigitUpper(c) ? c - 'A' + 10 : radix;
                if (digit >= radix) return false;
                value = value * radix + digit;
                if (value > max) return false;
            }
            return true;
        }
        if (!Int128.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value)) return false;
        return value >= min && value <= max;
    }

    private static bool TryParseDouble(string t, out double value)
    {
        switch (t.ToLowerInvariant())
        {
            case "inf" or "+inf" or "infinity" or "+infinity": value = double.PositiveInfinity; return true;
            case "-inf" or "-infinity": value = double.NegativeInfinity; return true;
            case "nan" or "+nan" or "-nan": value = double.NaN; return true;
        }
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryParseComplex(string t, out double re, out double im)
    {
        re = im = 0;
        if (t.Length < 5 || t[0] != '(' || t[^1] != ')') return false;
        string[] parts = t[1..^1].Split(',');
        return parts.Length == 2 && TryParseDouble(parts[0].Trim(), out re) && TryParseDouble(parts[1].Trim(), out im);
    }

    public static string FormatScalar(object value) => value switch
    {
        bool b => b ? "true" : "false",
        float f => FormatDouble(f),
        double d => FormatDouble(d),
        XisfComplex32 c => "(" + FormatDouble(c.Real) + "," + FormatDouble(c.Imaginary) + ")",
        Complex c => "(" + FormatDouble(c.Real) + "," + FormatDouble(c.Imaginary) + ")",
        DateTimeOffset t => FormatTime(t),
        IFormattable n => n.ToString(null, CultureInfo.InvariantCulture),
        _ => throw new ArgumentException($"{value.GetType().Name} is not a scalar.", nameof(value)),
    };

    // Section 8.3.3: encoders should write the non-finite values as NaN, +Inf and -Inf.
    private static string FormatDouble(float value) =>
        float.IsNaN(value) ? "NaN" : float.IsInfinity(value) ? (value > 0 ? "+Inf" : "-Inf") : value.ToString("R", CultureInfo.InvariantCulture);

    private static string FormatDouble(double value) =>
        double.IsNaN(value) ? "NaN" : double.IsInfinity(value) ? (value > 0 ? "+Inf" : "-Inf") : value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>A time in ISO 8601, with the fraction of second it has and its offset (<c>Z</c> for UTC).</summary>
    public static string FormatTime(DateTimeOffset time)
    {
        string text = time.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss.FFFFFFF", CultureInfo.InvariantCulture);
        return text + (time.Offset == TimeSpan.Zero ? "Z" : time.ToString("zzz", CultureInfo.InvariantCulture));
    }

    // ---- Writing ----

    /// <summary>Builds the element of a property; a value stored in a data block is given to <paramref name="addBlock"/>.</summary>
    public static XElement ToElement(XisfProperty property, Action<XElement, byte[], int> addBlock)
    {
        var element = new XElement(XisfNames.Ns + "Property", new XAttribute("id", property.Id), new XAttribute("type", property.TypeName));
        if (property.Type == XisfPropertyType.Unknown)
        {
            // Written back as read: its attributes and content, with its block, if any, at its new place.
            var raw = property.UnknownElement!;
            // The byte order is kept: the bytes of an unknown type are copied as they are, without knowing the size of their items.
            foreach (var a in raw.Attributes())
            {
                string name = a.Name.LocalName;
                bool block = BlockAttributes.Contains(name) && name != "byteOrder";
                if (!a.IsNamespaceDeclaration && name is not ("id" or "type" or "comment" or "format") && !block)
                    element.SetAttributeValue(a.Name, a.Value);
            }
            if (property.Value is byte[] data) addBlock(element, data, 1);
            else if (raw.Attribute("value") is null) element.Add(raw.Nodes().Select(Clone));
        }
        else
        {
            var entry = PropertyTypes.Get(property.Type);
            switch (entry.Shape)
            {
                case PropertyTypes.Shape.String:
                    string text = (string)property.Value;
                    if (IsXmlText(text)) element.Value = text;
                    else addBlock(element, Encoding.UTF8.GetBytes(text), 1);
                    break;
                case PropertyTypes.Shape.Scalar or PropertyTypes.Shape.TimePoint:
                    element.SetAttributeValue("value", FormatScalar(property.Value));
                    break;
                case PropertyTypes.Shape.Vector:
                {
                    var array = (Array)property.Value;
                    element.SetAttributeValue("length", array.Length.ToString(CultureInfo.InvariantCulture));
                    addBlock(element, LittleEndianBytes(array, entry), entry.ItemSize);
                    break;
                }
                default:
                {
                    var array = (Array)property.Value;
                    element.SetAttributeValue("rows", array.GetLength(0).ToString(CultureInfo.InvariantCulture));
                    element.SetAttributeValue("columns", array.GetLength(1).ToString(CultureInfo.InvariantCulture));
                    addBlock(element, LittleEndianBytes(array, entry), entry.ItemSize);
                    break;
                }
            }
        }
        if (property.Comment is not null) element.SetAttributeValue("comment", property.Comment);
        if (property.Format is not null) element.SetAttributeValue("format", property.Format);
        return element;
    }

    private static XNode Clone(XNode node) => node switch
    {
        XElement e => new XElement(e),
        XText t => new XText(t),
        XComment c => new XComment(c),
        XProcessingInstruction p => new XProcessingInstruction(p),
        _ => new XText(""),
    };

    private static byte[] LittleEndianBytes(Array array, PropertyTypes.Entry entry)
    {
        byte[] bytes = PropertyTypes.Bytes(array, entry.ItemSize).ToArray();
        if (!BitConverter.IsLittleEndian) Endian.SwapInPlace(bytes, entry.ComponentSize);
        return bytes;
    }

    /// <summary>Whether a string can be the text of an XML element, and be read back the same.</summary>
    internal static bool IsXmlText(string text)
    {
        try
        {
            XmlConvert.VerifyXmlChars(text);
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }
}
