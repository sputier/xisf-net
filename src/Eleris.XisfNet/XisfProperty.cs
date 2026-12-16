using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Eleris.XisfNet;

/// <summary>
/// A property of XISF: an identifier, a typed value, and an optional comment and format. Properties are attached to the file (metadata
/// and standalone properties) and to images. The value is fixed at creation; to change it, set a new property with the same identifier in
/// its <see cref="XisfPropertyCollection"/>.
/// </summary>
public sealed partial class XisfProperty
{
    /// <summary>
    /// Creates a property whose type follows from the .NET type of the value: <see cref="double"/> gives <c>Float64</c>,
    /// <c>float[]</c> gives <c>F32Vector</c>, <see cref="DateTimeOffset"/> gives <c>TimePoint</c>, and so on (see
    /// <see cref="XisfPropertyType"/>). An identifier that XISF 1.0 reserves (<c>XISF:*</c> metadata, the astronomical properties such as
    /// <c>Instrument:ExposureTime</c>) gets the type of the specification, a number being converted when it fits (<c>-10.0</c> makes the
    /// <c>Float32</c> of <c>Instrument:Sensor:Temperature</c>).
    /// </summary>
    /// <param name="id">The identifier: tokens separated by colons, each a letter or underscore followed by letters, digits or underscores
    /// (<c>Observation:Object:Name</c>).</param>
    /// <param name="value">The value. Arrays are kept, not copied.</param>
    /// <param name="comment">An optional comment.</param>
    /// <param name="format">An optional format, a hint for the display of the value.</param>
    /// <exception cref="ArgumentException">The identifier is not valid, or no property type holds the value.</exception>
    public XisfProperty(string id, object value, string? comment = null, string? format = null)
        : this(id, (id is null ? null : ReservedProperties.TypeOf(id)) ?? InferType(value), value, comment, format)
    {
    }

    /// <summary>
    /// Creates a property of a given type. The value must be of the .NET type of <paramref name="type"/>; a number is converted to the
    /// scalar type when it fits (the integer 4096 can make a <c>UInt16</c>).
    /// </summary>
    /// <param name="id">The identifier (see <see cref="XisfProperty(string, object, string?, string?)"/>).</param>
    /// <param name="type">The type; not <see cref="XisfPropertyType.Unknown"/>.</param>
    /// <param name="value">The value.</param>
    /// <param name="comment">An optional comment.</param>
    /// <param name="format">An optional format, a hint for the display of the value.</param>
    /// <exception cref="ArgumentException">The identifier is not valid, the value does not fit the type, the identifier is reserved by
    /// XISF 1.0 for another type, or the format is not a format specifier of section 8.4.3 (or is given to a <c>TimePoint</c>).</exception>
    public XisfProperty(string id, XisfPropertyType type, object value, string? comment = null, string? format = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(value);
        if (!IsValidId(id))
            throw new ArgumentException($"'{id}' is not a valid property identifier: tokens separated by colons, each starting with a letter or an underscore, followed by letters, digits or underscores.", nameof(id));
        if (type == XisfPropertyType.Unknown || !Enum.IsDefined(type))
            throw new ArgumentOutOfRangeException(nameof(type), "The type of a new property must be a known type.");
        if (ReservedProperties.TypeOf(id) is { } reserved && reserved != type)
            throw new ArgumentException($"XISF 1.0 reserves the identifier '{id}' for a property of type {reserved}, not {type}.", nameof(type));
        Id = id;
        Type = type;
        TypeName = type.ToString();
        Value = Coerce(type, value);
        Comment = comment;
        PropertyFormat.CheckArgument(format, type, nameof(format));
        _format = format;
    }

    /// <summary>A property read from a file: nothing is validated, the reader checked what it needs.</summary>
    internal XisfProperty(string id, XisfPropertyType type, string typeName, object value, string? comment, string? format, XisfDataBlock? block,
        XElement? unknownElement)
    {
        Id = id;
        Type = type;
        TypeName = typeName;
        Value = value;
        Comment = comment;
        _format = format;
        DataBlock = block;
        UnknownElement = unknownElement;
    }

    /// <summary>The identifier, such as <c>Observation:Object:Name</c>.</summary>
    public string Id { get; }

    /// <summary>The type, or <see cref="XisfPropertyType.Unknown"/> for a type that this version of the library does not know.</summary>
    public XisfPropertyType Type { get; }

    /// <summary>The name of the type, as in the <c>type</c> attribute; for an unknown type, the name read from the file.</summary>
    public string TypeName { get; }

    /// <summary>
    /// The value, of the .NET type of <see cref="Type"/>. For an unknown type, the bytes of its data block (<c>byte[]</c>) when it has one,
    /// its text otherwise.
    /// </summary>
    public object Value { get; }

    /// <summary>The comment, or null.</summary>
    public string? Comment { get; set; }

    private string? _format;

    /// <summary>
    /// The format specifier (section 8.4.3), a hint for the display of the value, such as <c>float:fixed;precision:2;unit:m/s</c>, or null.
    /// The library keeps it as text and does not apply it. A format read from a file is kept as written; a save refuses one that is not a
    /// format specifier, or a format on a <c>TimePoint</c> (section 8.4.3.1).
    /// </summary>
    /// <exception cref="ArgumentException">The value set is not a format specifier of section 8.4.3, or the property is a <c>TimePoint</c>.</exception>
    public string? Format
    {
        get => _format;
        set
        {
            PropertyFormat.CheckArgument(value, Type, nameof(value));
            _format = value;
        }
    }

    /// <summary>How the value was stored in the file it was read from, when it was in a data block; null otherwise.</summary>
    public XisfDataBlock? DataBlock { get; }

    /// <summary>The element of a property of an unknown type, kept to be written back as it was.</summary>
    internal XElement? UnknownElement { get; }

    /// <summary>
    /// The value as a <typeparamref name="T"/>: the value itself when it is a <typeparamref name="T"/>, or a number converted to another
    /// number type when it fits (a <c>UInt32</c> can be read as an <see cref="int"/> or a <see cref="double"/>; a floating point value is
    /// never converted to an integer).
    /// </summary>
    /// <typeparam name="T">The type asked for.</typeparam>
    /// <exception cref="InvalidCastException">The value cannot be given as a <typeparamref name="T"/>.</exception>
    public T GetValue<T>()
    {
        if (Value is T value) return value;
        return ConvertValue<T>(Value, $"the property '{Id}'", TypeName);
    }

    /// <summary>A value as a <typeparamref name="T"/>, for <see cref="GetValue{T}"/> and the cells of a table.</summary>
    internal static T ConvertValue<T>(object value, string what, string typeName)
    {
        if (value is T same) return same;
        try
        {
            if (NumberConversion.TryConvert(value, typeof(T), out object converted)) return (T)converted;
        }
        catch (OverflowException e)
        {
            throw new InvalidCastException($"The value {value} of {what} does not fit in {typeof(T).Name}.", e);
        }
        throw new InvalidCastException($"{char.ToUpperInvariant(what[0])}{what[1..]} is of type {typeName}; its value cannot be read as {typeof(T).Name}.");
    }

    /// <summary>A text for display: the identifier, the type and the value.</summary>
    public override string ToString() => $"{Id} ({TypeName}) = {Value}";

    /// <summary>Whether an identifier follows the rules of XISF: tokens separated by colons, each <c>[_a-zA-Z][_a-zA-Z0-9]*</c>.</summary>
    /// <param name="id">The identifier; null is not valid.</param>
    public static bool IsValidId(string id) => id is not null && IdPattern().IsMatch(id);

    [GeneratedRegex(@"^[_a-zA-Z][_a-zA-Z0-9]*(:[_a-zA-Z][_a-zA-Z0-9]*)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    private static XisfPropertyType InferType(object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return PropertyTypes.FromClr(value.GetType())
            ?? throw new ArgumentException($"No XISF property type holds a value of type {value.GetType().Name}.", nameof(value));
    }

    /// <summary>
    /// A value of the .NET type of <paramref name="type"/>: the value itself, or a number converted to a scalar type when it fits.
    /// </summary>
    /// <exception cref="ArgumentException">The value does not fit the type.</exception>
    internal static object Coerce(XisfPropertyType type, object value, string? what = null)
    {
        var entry = PropertyTypes.Get(type);
        if (entry.ClrType == value.GetType()) return value;
        if (type == XisfPropertyType.Complex128 && value is System.Numerics.Complex complex) return (XisfComplex128)complex;
        string target = what is null ? $"a property of type {type}" : $"{what} of type {type}";
        if (entry.Shape == PropertyTypes.Shape.Scalar)
        {
            try
            {
                if (NumberConversion.TryConvert(value, entry.ClrType, out object converted)) return converted;
            }
            catch (OverflowException e)
            {
                throw new ArgumentException($"The value {value} does not fit in {target}.", nameof(value), e);
            }
        }
        throw new ArgumentException($"{char.ToUpperInvariant(target[0])}{target[1..]} needs a value of type {entry.ClrType.Name}, not {value.GetType().Name}.", nameof(value));
    }
}
