using System.Globalization;
using System.Numerics;

namespace Eleris.XisfNet;

/// <summary>
/// The conversions between the number types of property values: a number converts to another number type when it fits, and a floating
/// point value never converts to an integer. The 128-bit types (<see cref="Int128"/>, <see cref="UInt128"/>, <see cref="XisfFloat128"/>)
/// take part like the others.
/// </summary>
internal static class NumberConversion
{
    /// <summary>
    /// Converts a number to another number type. Returns false when one of the types is not a number, or when the conversion would turn a
    /// floating point value into an integer; throws an <see cref="OverflowException"/> when the value does not fit.
    /// </summary>
    public static bool TryConvert(object value, Type target, out object result)
    {
        result = value;
        Type source = value.GetType();
        if (!IsNumber(source) || !IsNumber(target)) return false;
        if (IsFloating(source) && !IsFloating(target)) return false;
        if (!IsWide(source) && !IsWide(target))
        {
            result = Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
            // A conversion to Float32 does not throw on overflow: a finite value must stay finite.
            if (result is float f && !float.IsFinite(f) && double.IsFinite(Convert.ToDouble(value, CultureInfo.InvariantCulture)))
                throw new OverflowException();
            return true;
        }
        if (source == typeof(XisfFloat128))
        {
            var quad = (XisfFloat128)value;
            result = target == typeof(double) ? quad.ToDouble()
                : target == typeof(float) ? (object)quad.ToSingle()
                : target == typeof(decimal) ? quad.ToDecimal()
                : quad;
            // A finite value must stay finite.
            if (quad.IsFinite && result is double d && !double.IsFinite(d) || quad.IsFinite && result is float f && !float.IsFinite(f))
                throw new OverflowException();
            return true;
        }
        if (target == typeof(XisfFloat128))
        {
            result = value switch
            {
                double d => XisfFloat128.FromDouble(d),
                float f => XisfFloat128.FromDouble(f),
                decimal m => XisfFloat128.FromDecimal(m),
                _ => XisfFloat128.FromInteger(ToBigInteger(value)),
            };
            return true;
        }
        // An integer of 128 bits to or from another number type.
        if (IsFloating(source))
        {
            // To a 128-bit integer: excluded above. Nothing else is wide.
            return false;
        }
        // To floating point, rounded once to nearest (the conversions of BigInteger truncate).
        if (target == typeof(double) || target == typeof(float))
        {
            double asDouble = value switch { Int128 i => (double)i, UInt128 u => (double)u, _ => Convert.ToDouble(value, CultureInfo.InvariantCulture) };
            float asSingle = value switch { Int128 i => (float)i, UInt128 u => (float)u, _ => Convert.ToSingle(value, CultureInfo.InvariantCulture) };
            if (target == typeof(float) && !float.IsFinite(asSingle)) throw new OverflowException();
            result = target == typeof(double) ? asDouble : (object)asSingle;
            return true;
        }
        var big = ToBigInteger(value);
        result = target == typeof(decimal) ? (decimal)big : FromBigInteger(big, target);
        return true;
    }

    private static BigInteger ToBigInteger(object value) => value switch
    {
        Int128 i => (BigInteger)i,
        UInt128 u => (BigInteger)u,
        ulong u => u,
        _ => new BigInteger(Convert.ToInt64(value, CultureInfo.InvariantCulture)),
    };

    private static object FromBigInteger(BigInteger value, Type target)
    {
        if (target == typeof(Int128)) return (Int128)value;
        if (target == typeof(UInt128)) return (UInt128)value;
        if (target == typeof(ulong)) return (ulong)value;
        return Convert.ChangeType((long)value, target, CultureInfo.InvariantCulture);
    }

    private static bool IsWide(Type t) => t == typeof(Int128) || t == typeof(UInt128) || t == typeof(XisfFloat128);

    public static bool IsNumber(Type t) =>
        t == typeof(sbyte) || t == typeof(byte) || t == typeof(short) || t == typeof(ushort) || t == typeof(int) || t == typeof(uint)
        || t == typeof(long) || t == typeof(ulong) || t == typeof(float) || t == typeof(double) || t == typeof(decimal)
        || IsWide(t);

    private static bool IsFloating(Type t) => t == typeof(float) || t == typeof(double) || t == typeof(decimal) || t == typeof(XisfFloat128);
}
