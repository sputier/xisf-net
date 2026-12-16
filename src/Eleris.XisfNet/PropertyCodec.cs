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

    /// <summary>
    /// A value that may need the bytes of a data block: a property, or a cell of a table. The values are completed in the order they were
    /// found, so a table, completed after its cells, is stored at its place among the properties.
    /// </summary>
    internal sealed class Pending(StoredBlock? block, Action<byte[]?> complete)
    {
        public StoredBlock? Block => block;

        /// <summary>Builds the value from the bytes of its block (null when it has none) and stores it.</summary>
        public void Complete(byte[]? bytes) => complete(bytes);
    }

    /// <summary>Reads the header part of a property element. The value is built by <see cref="Pending.Complete"/>.</summary>
    public static Pending Parse(XElement element, string owner, HeaderParse parse, Action<XisfProperty> store)
    {
        string id = (string?)element.Attribute("id") ?? throw new XisfException($"{owner}: a Property element has no id attribute.");
        string context = $"{owner}, property '{id}'";
        string typeName = (string?)element.Attribute("type") ?? throw new XisfException($"{context}: the type attribute is missing.");
        var type = PropertyTypes.FromName(typeName.Trim());
        // Section 11.1: a Property element is of any type but Table (a table is a Table element). Kept as written, not interpreted.
        if (type == XisfPropertyType.Table) type = XisfPropertyType.Unknown;
        var block = parse.ParseBlock(element, context, mayBeExternal: true);
        parse.AddIfAttached(block);
        return new Pending(block, bytes => store(Build(element, id, typeName, type, block, bytes, context)));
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

        return new XisfProperty(id, type, typeName, Value(element, type, block, bytes, context), comment, format, info, null);
    }

    /// <summary>The value of a property or of a cell of a table, of a known type other than Table, from its element and its block.</summary>
    internal static object Value(XElement element, XisfPropertyType type, StoredBlock? block, byte[]? bytes, string context)
    {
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
            case PropertyTypes.Shape.Matrix:
            {
                long rows = ParseCount(element, "rows", context), columns = ParseCount(element, "columns", context);
                CheckSize(rows, columns, entry.ItemSize, bytes, block, context);
                var array = entry.NewMatrix!((int)rows, (int)columns);
                Fill(array, entry, bytes, block);
                value = array;
                break;
            }
            default:
                throw new XisfException($"{context}: a value of type {type} cannot be read here.");
        }
        return value;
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
        // Every dimension of a .NET array, even an empty one, is at most Array.MaxLength.
        if (a > Array.MaxLength || b > Array.MaxLength) throw new XisfException($"{context}: the size {a} x {b} is too large.");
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
            XisfPropertyType.Int128 => TryParseInteger(t, Int128.MinValue, Int128.MaxValue, out var v) ? v : null,
            XisfPropertyType.UInt128 => TryParseUInt128(t, out var v) ? v : null,
            XisfPropertyType.Float128 => XisfFloat128.TryParse(t, out var q) ? q : null,
            XisfPropertyType.Complex128 => TryParseComplex128(t, out var c) ? c : null,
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
        if (!TryParseMagnitude(t, out UInt128 magnitude, out bool negative)) return false;
        var limit = negative ? (UInt128)Int128.MaxValue + 1 : (UInt128)Int128.MaxValue;
        if (magnitude > limit) return false;
        value = negative ? (magnitude == limit ? Int128.MinValue : -(Int128)magnitude) : (Int128)magnitude;
        return value >= min && value <= max;
    }

    /// <summary>An unsigned 128-bit integer in a form of sections 8.3.1 and 8.3.2 (see <see cref="TryParseInteger"/>).</summary>
    internal static bool TryParseUInt128(string t, out UInt128 value) =>
        TryParseMagnitude(t, out value, out bool negative) && !(negative && value != 0);

    /// <summary>
    /// The magnitude and the sign of an integer: decimal with an optional sign, or binary, octal or hexadecimal with its prefix and without
    /// sign. False when the text is not an integer or its magnitude does not fit in 128 bits.
    /// </summary>
    private static bool TryParseMagnitude(string t, out UInt128 magnitude, out bool negative)
    {
        magnitude = 0;
        negative = false;
        int radix = 10, start = 0;
        if (t.Length > 2 && t[0] == '0' && char.ToLowerInvariant(t[1]) is 'b' or 'o' or 'x')
        {
            radix = char.ToLowerInvariant(t[1]) switch { 'b' => 2, 'o' => 8, _ => 16 };
            start = 2;
        }
        else if (t.Length > 0 && t[0] is '+' or '-')
        {
            negative = t[0] == '-';
            start = 1;
        }
        if (start >= t.Length) return false;
        foreach (char c in t.AsSpan(start))
        {
            int digit = char.IsAsciiDigit(c) ? c - '0' : char.IsAsciiHexDigitLower(c) ? c - 'a' + 10 : char.IsAsciiHexDigitUpper(c) ? c - 'A' + 10 : radix;
            if (digit >= radix) return false;
            if (magnitude > (UInt128.MaxValue - (UInt128)digit) / (UInt128)radix) return false;
            magnitude = magnitude * (UInt128)radix + (UInt128)digit;
        }
        return true;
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

    private static bool TryParseComplex128(string t, out XisfComplex128 value)
    {
        value = default;
        if (!SplitComplex(t, out string first, out string second)) return false;
        if (!XisfFloat128.TryParse(first, out var re) || !XisfFloat128.TryParse(second, out var im)) return false;
        value = new XisfComplex128(re, im);
        return true;
    }

    private static bool TryParseComplex(string t, out double re, out double im)
    {
        re = im = 0;
        return SplitComplex(t, out string first, out string second) && TryParseDouble(first.Trim(), out re) && TryParseDouble(second.Trim(), out im);
    }

    /// <summary>The two parts of <c>(real,imaginary)</c>, without splitting a long text into pieces.</summary>
    private static bool SplitComplex(string t, out string first, out string second)
    {
        first = second = "";
        if (t.Length < 5 || t[0] != '(' || t[^1] != ')') return false;
        int comma = t.IndexOf(',');
        if (comma < 0 || comma != t.LastIndexOf(',')) return false;
        first = t[1..comma];
        second = t[(comma + 1)..^1];
        return true;
    }

    public static string FormatScalar(object value) => value switch
    {
        bool b => b ? "true" : "false",
        float f => FormatDouble(f),
        double d => FormatDouble(d),
        XisfComplex32 c => "(" + FormatDouble(c.Real) + "," + FormatDouble(c.Imaginary) + ")",
        Complex c => "(" + FormatDouble(c.Real) + "," + FormatDouble(c.Imaginary) + ")",
        XisfFloat128 q => q.ToString(),
        XisfComplex128 c => c.ToString(),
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
        // Section 8.4.1: a property read from a file keeps its identifier as written; a save writes only valid ones.
        if (!XisfProperty.IsValidId(property.Id))
            throw new InvalidOperationException(XisfException.Bounded(
                $"The property identifier '{XisfText.Shorten(property.Id)}' is not valid: XISF requires tokens of [_a-zA-Z][_a-zA-Z0-9]* separated by colons (section 8.4.1)."));
        if (property.Type == XisfPropertyType.Table) return TableCodec.ToElement(property, addBlock);
        var element = new XElement(XisfNames.Ns + "Property", new XAttribute("id", property.Id), new XAttribute("type", property.TypeName));
        if (property.Type == XisfPropertyType.Unknown)
        {
            // Written back as read: its attributes and content, with its block, if any, at its new place.
            // Section 11.1: a table is a Table element, never a Property element; one read from a file is kept, not written.
            if (property.TypeName.Trim() == "Table")
                throw new InvalidOperationException(XisfException.Bounded(
                    $"The property '{XisfText.Shorten(property.Id)}' is a Property element of type Table, which is not allowed: a table is a Table element (section 11.1)."));
            var raw = property.UnknownElement!;
            XisfNames.CheckCoreContent(raw, includeSelf: false, $"The property '{XisfText.Shorten(property.Id)}'");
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
            WriteValue(element, property.Type, property.Value, addBlock);
        }
        if (property.Comment is not null) element.SetAttributeValue("comment", property.Comment);
        if (property.Format is not null)
        {
            PropertyFormat.CheckSave(property.Format, property.Type, $"The property '{XisfText.Shorten(property.Id)}'");
            element.SetAttributeValue("format", property.Format);
        }
        return element;
    }

    /// <summary>Writes the value of a property or of a cell of a table, of a known type other than Table, in its element.</summary>
    internal static void WriteValue(XElement element, XisfPropertyType type, object value, Action<XElement, byte[], int> addBlock)
    {
        var entry = PropertyTypes.Get(type);
        switch (entry.Shape)
        {
            case PropertyTypes.Shape.String:
                string text = (string)value;
                CheckString(text, element);
                if (IsXmlText(text)) element.Value = text;
                else addBlock(element, Encoding.UTF8.GetBytes(text), 1);
                break;
            case PropertyTypes.Shape.Scalar or PropertyTypes.Shape.TimePoint:
                element.SetAttributeValue("value", FormatScalar(value));
                break;
            case PropertyTypes.Shape.Vector:
            {
                var array = (Array)value;
                element.SetAttributeValue("length", array.Length.ToString(CultureInfo.InvariantCulture));
                addBlock(element, LittleEndianBytes(array, entry), entry.ItemSize);
                break;
            }
            default:
            {
                var array = (Array)value;
                element.SetAttributeValue("rows", array.GetLength(0).ToString(CultureInfo.InvariantCulture));
                element.SetAttributeValue("columns", array.GetLength(1).ToString(CultureInfo.InvariantCulture));
                addBlock(element, LittleEndianBytes(array, entry), entry.ItemSize);
                break;
            }
        }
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

    /// <summary>
    /// Refuses what section 8.4.4.3 excludes from an XISF string: the character U+0000, and half of a surrogate pair, which UTF-8, the
    /// encoding of XISF strings, cannot encode (the encoder of .NET would replace it with U+FFFD, changing the value without a word).
    /// </summary>
    private static void CheckString(string text, XElement element)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            string? problem = null;
            if (c == '\0') problem = "the character U+0000, which XISF strings exclude";
            else if (char.IsSurrogate(c))
            {
                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;
                    continue;
                }
                problem = "half of a surrogate pair, which UTF-8, the encoding of XISF strings, cannot hold";
            }
            if (problem is null) continue;
            string owner = element.Attribute("id") is { } id ? $"The string property '{XisfText.Shorten(id.Value)}'" : "A string cell of a table";
            throw new InvalidOperationException(XisfException.Bounded($"{owner} holds {problem} (section 8.4.4.3)."));
        }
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
