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
    /// <exception cref="ArgumentException">The identifier is not valid, the value does not fit the type, or the identifier is reserved by
    /// XISF 1.0 for another type.</exception>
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
        Format = format;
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
        Format = format;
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

    /// <summary>The format, a hint for the display of the value, or null.</summary>
    public string? Format { get; set; }

    /// <summary>How the value was stored in the file it was read from, when it was in a data block; null otherwise.</summary>
    public XisfDataBlock? DataBlock { get; }

    /// <summary>The element of a property of an unknown type, kept to be written back as it was.</summary>
    internal XElement? UnknownElement { get; }

    /// <summary>
    /// The value as a <typeparamref name="T"/>: the value itself when it is a <typeparamref name="T"/>, or a number converted to another
    /// number type when it fits (a <c>UInt32</c> can be read as an <see cref="int"/> or a <see cref="double"/>; a floating point value is
    /// never converted to an integer).
    /// </summary>
    /// <exception cref="InvalidCastException">The value cannot be given as a <typeparamref name="T"/>.</exception>
    public T GetValue<T>()
    {
        if (Value is T value) return value;
        if (IsNumber(Value.GetType()) && IsNumber(typeof(T)) && !(IsFloating(Value.GetType()) && !IsFloating(typeof(T))))
        {
            try
            {
                return (T)Convert.ChangeType(Value, typeof(T), CultureInfo.InvariantCulture);
            }
            catch (OverflowException e)
            {
                throw new InvalidCastException($"The value {Value} of the property '{Id}' does not fit in {typeof(T).Name}.", e);
            }
        }
        throw new InvalidCastException($"The property '{Id}' is of type {TypeName}; its value cannot be read as {typeof(T).Name}.");
    }

    /// <summary>A text for display: the identifier, the type and the value.</summary>
    public override string ToString() => $"{Id} ({TypeName}) = {Value}";

    /// <summary>Whether an identifier follows the rules of XISF: tokens separated by colons, each <c>[_a-zA-Z][_a-zA-Z0-9]*</c>.</summary>
    public static bool IsValidId(string id) => id is not null && IdPattern().IsMatch(id);

    [GeneratedRegex(@"^[_a-zA-Z][_a-zA-Z0-9]*(:[_a-zA-Z][_a-zA-Z0-9]*)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    private static XisfPropertyType InferType(object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return PropertyTypes.FromClr(value.GetType())
            ?? throw new ArgumentException($"No XISF property type holds a value of type {value.GetType().Name}.", nameof(value));
    }

    private static object Coerce(XisfPropertyType type, object value)
    {
        var entry = PropertyTypes.Get(type);
        if (entry.ClrType == value.GetType()) return value;
        if (entry.Shape == PropertyTypes.Shape.Scalar && IsNumber(entry.ClrType) && IsNumber(value.GetType())
            && !(IsFloating(value.GetType()) && !IsFloating(entry.ClrType)))
        {
            try
            {
                object converted = Convert.ChangeType(value, entry.ClrType, CultureInfo.InvariantCulture);
                // A conversion to Float32 does not throw on overflow: a finite value must stay finite.
                if (converted is float f && !float.IsFinite(f) && double.IsFinite(Convert.ToDouble(value, CultureInfo.InvariantCulture)))
                    throw new OverflowException();
                return converted;
            }
            catch (OverflowException e)
            {
                throw new ArgumentException($"The value {value} does not fit in a property of type {type}.", nameof(value), e);
            }
        }
        throw new ArgumentException($"A property of type {type} needs a value of type {entry.ClrType.Name}, not {value.GetType().Name}.", nameof(value));
    }

    private static bool IsNumber(Type t) =>
        t == typeof(sbyte) || t == typeof(byte) || t == typeof(short) || t == typeof(ushort) || t == typeof(int) || t == typeof(uint)
        || t == typeof(long) || t == typeof(ulong) || t == typeof(float) || t == typeof(double) || t == typeof(decimal);

    private static bool IsFloating(Type t) => t == typeof(float) || t == typeof(double) || t == typeof(decimal);
}
