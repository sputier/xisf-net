using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace Eleris.XisfNet;

/// <summary>
/// A floating point number in the IEEE 754 binary128 format (quadruple precision: 1 sign bit, 15 exponent bits, 112 fraction bits), the
/// <c>Float128</c> type of XISF (section 8.1). .NET has no such number: this structure holds its 16 bytes exactly as stored, so that a
/// value read from a file is written back bit for bit, and converts it to and from <see cref="double"/>, <see cref="decimal"/> and text.
/// No arithmetic is done on it. Two values are equal when their bits are (a NaN equals the same NaN; <c>+0</c> and <c>-0</c> differ).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct XisfFloat128
{
    private const int ExponentBias = 16383;
    private const int FractionBits = 112;
    private const int MaxExponentField = 0x7FFF;

    /// <summary>The exponent of the least significant bit of the smallest subnormal number: 2^-16494.</summary>
    private const int MinLsbExponent = 1 - ExponentBias - FractionBits;

    private static readonly UInt128 FractionMask = (UInt128.One << FractionBits) - 1;
    private static readonly UInt128 SignBit = UInt128.One << 127;
    private static readonly UInt128 Hidden = UInt128.One << FractionBits;

    private readonly UInt128 _bits;

    private XisfFloat128(UInt128 bits) => _bits = bits;

    /// <summary>Not a number (the quiet NaN of positive sign).</summary>
    public static XisfFloat128 NaN { get; } = new(((UInt128)MaxExponentField << FractionBits) | (UInt128.One << (FractionBits - 1)));

    /// <summary>Positive infinity.</summary>
    public static XisfFloat128 PositiveInfinity { get; } = new((UInt128)MaxExponentField << FractionBits);

    /// <summary>Negative infinity.</summary>
    public static XisfFloat128 NegativeInfinity { get; } = new(SignBit | ((UInt128)MaxExponentField << FractionBits));

    /// <summary>Zero, with a positive sign.</summary>
    public static XisfFloat128 Zero { get; }

    /// <summary>The 128 bits of the number: bit 127 is the sign, bits 112 to 126 the biased exponent, bits 0 to 111 the fraction.</summary>
    public UInt128 Bits => _bits;

    /// <summary>The number of these bits (see <see cref="Bits"/>).</summary>
    /// <param name="bits">The bits.</param>
    public static XisfFloat128 FromBits(UInt128 bits) => new(bits);

    /// <summary>The number of 16 bytes in little-endian order, the byte order of XISF by default.</summary>
    /// <param name="littleEndian">Exactly 16 bytes.</param>
    /// <exception cref="ArgumentException">The span does not hold 16 bytes.</exception>
    public static XisfFloat128 FromBytes(ReadOnlySpan<byte> littleEndian)
    {
        if (littleEndian.Length != 16) throw new ArgumentException("A Float128 is 16 bytes.", nameof(littleEndian));
        return new(System.Buffers.Binary.BinaryPrimitives.ReadUInt128LittleEndian(littleEndian));
    }

    /// <summary>The 16 bytes of the number, in little-endian order.</summary>
    public byte[] GetBytes()
    {
        var bytes = new byte[16];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt128LittleEndian(bytes, _bits);
        return bytes;
    }

    /// <summary>Whether the number is a NaN.</summary>
    public bool IsNaN => ExponentField == MaxExponentField && (_bits & FractionMask) != 0;

    /// <summary>Whether the number is an infinity, positive or negative.</summary>
    public bool IsInfinity => ExponentField == MaxExponentField && (_bits & FractionMask) == 0;

    /// <summary>Whether the number is neither a NaN nor an infinity.</summary>
    public bool IsFinite => ExponentField != MaxExponentField;

    /// <summary>Whether the sign bit is set (negative numbers, <c>-0</c>, <c>-Inf</c>, and NaNs of negative sign).</summary>
    public bool IsNegative => (_bits & SignBit) != 0;

    private int ExponentField => (int)((_bits >> FractionBits) & MaxExponentField);

    // ---- Conversions ----

    /// <summary>
    /// The binary128 number of a <see cref="double"/>. Every <see cref="double"/> is exactly a binary128 number: the conversion is exact
    /// (a NaN keeps its sign and its payload).
    /// </summary>
    /// <param name="value">The value.</param>
    public static implicit operator XisfFloat128(double value) => FromDouble(value);

    /// <summary>The <see cref="double"/> nearest to the number, ties to even (see <see cref="ToDouble"/>).</summary>
    /// <param name="value">The value.</param>
    public static explicit operator double(XisfFloat128 value) => value.ToDouble();

    /// <summary>The binary128 number nearest to a <see cref="decimal"/>, ties to even (see <see cref="FromDecimal"/>).</summary>
    /// <param name="value">The value.</param>
    public static explicit operator XisfFloat128(decimal value) => FromDecimal(value);

    /// <summary>The <see cref="decimal"/> nearest to the number (see <see cref="ToDecimal"/>).</summary>
    /// <param name="value">The value.</param>
    /// <exception cref="OverflowException">The number is not finite, or beyond the range of <see cref="decimal"/>.</exception>
    public static explicit operator decimal(XisfFloat128 value) => value.ToDecimal();

    /// <summary>The binary128 number of a <see cref="double"/>, exactly.</summary>
    /// <param name="value">The value.</param>
    public static XisfFloat128 FromDouble(double value)
    {
        ulong bits = BitConverter.DoubleToUInt64Bits(value);
        UInt128 sign = (bits >> 63) != 0 ? SignBit : UInt128.Zero;
        int exponent = (int)((bits >> 52) & 0x7FF);
        ulong fraction = bits & ((1UL << 52) - 1);
        if (exponent == 0x7FF)
            return new(sign | ((UInt128)MaxExponentField << FractionBits) | ((UInt128)fraction << (FractionBits - 52)));
        if (exponent == 0 && fraction == 0) return new(sign);
        // value = m * 2^e, exactly; a double is a normal binary128 number, whatever its own form.
        ulong m = exponent == 0 ? fraction : fraction | (1UL << 52);
        int e = (exponent == 0 ? 1 : exponent) - 1023 - 52;
        int length = 64 - BitOperations.LeadingZeroCount(m);
        int top = e + length - 1;
        UInt128 frac = ((UInt128)m << (FractionBits - (length - 1))) & FractionMask;
        return new(sign | ((UInt128)(top + ExponentBias) << FractionBits) | frac);
    }

    /// <summary>
    /// The <see cref="double"/> nearest to the number, ties to even: exact when the number has at most 53 significant bits and is in the
    /// range of <see cref="double"/>; a number too large becomes an infinity, one too small a zero. A NaN stays a NaN, with its sign.
    /// </summary>
    public double ToDouble() => Narrow(52, -1074, 1023);

    /// <summary>
    /// The <see cref="float"/> nearest to the number, ties to even (rounded once, not through a <see cref="double"/>); a number too large
    /// becomes an infinity, one too small a zero. A NaN stays a NaN, with its sign.
    /// </summary>
    public float ToSingle()
    {
        if (IsNaN) return (float)ToDouble();
        // The value is a float exactly: the conversion of the double is exact.
        return (float)Narrow(23, -149, 127);
    }

    /// <summary>
    /// The number rounded to a binary format of <paramref name="fractionBits"/> fraction bits, whose smallest subnormal is
    /// 2^<paramref name="minLsb"/> and whose largest exponent is <paramref name="maxTop"/>, given as the double of that value.
    /// </summary>
    private double Narrow(int fractionBits, int minLsb, int maxTop)
    {
        bool negative = IsNegative;
        int exponent = ExponentField;
        UInt128 fraction = _bits & FractionMask;
        if (exponent == MaxExponentField)
        {
            if (fraction == 0) return negative ? double.NegativeInfinity : double.PositiveInfinity;
            // The high bits of the payload, the quiet bit among them.
            ulong payload = (ulong)(fraction >> (FractionBits - 52));
            if (payload == 0) payload = 1UL << 51;
            return BitConverter.UInt64BitsToDouble((negative ? 1UL << 63 : 0) | (0x7FFUL << 52) | payload);
        }
        if (exponent == 0 && fraction == 0) return negative ? -0.0 : 0.0;
        UInt128 m = exponent == 0 ? fraction : fraction | Hidden;
        int e = (exponent == 0 ? 1 : exponent) - ExponentBias - FractionBits;
        int length = 128 - (int)UInt128.LeadingZeroCount(m);
        int top = e + length - 1;
        if (top > maxTop) return negative ? double.NegativeInfinity : double.PositiveInfinity;
        // The exponent of the last bit kept: the fraction bits below the first, but not below the smallest subnormal.
        int lsb = Math.Max(top - fractionBits, minLsb);
        int shift = lsb - e;
        ulong mantissa;
        if (shift <= 0)
        {
            mantissa = (ulong)(m << -shift);
        }
        else if (shift > length)
        {
            mantissa = 0;
        }
        else
        {
            UInt128 kept = shift >= 128 ? UInt128.Zero : m >> shift;
            UInt128 rest = m - (shift >= 128 ? UInt128.Zero : kept << shift);
            UInt128 half = UInt128.One << (shift - 1);
            if (rest > half || (rest == half && (kept & 1) == 1)) kept++;
            mantissa = (ulong)kept;
        }
        // Rounding up may reach the next power of two, beyond the largest number of the format.
        if (mantissa != 0 && lsb + 63 - BitOperations.LeadingZeroCount(mantissa) > maxTop)
            return negative ? double.NegativeInfinity : double.PositiveInfinity;
        double result = Math.ScaleB(mantissa, lsb);
        return negative ? -result : result;
    }

    /// <summary>The binary128 number nearest to a <see cref="decimal"/>, ties to even (a decimal has up to 96 significant bits, so
    /// values such as 0.1 are rounded, as they are by any binary format).</summary>
    /// <param name="value">The value.</param>
    public static XisfFloat128 FromDecimal(decimal value)
    {
        Span<int> parts = stackalloc int[4];
        decimal.GetBits(value, parts);
        var magnitude = new BigInteger((uint)parts[0]) | (new BigInteger((uint)parts[1]) << 32) | (new BigInteger((uint)parts[2]) << 64);
        int scale = (parts[3] >> 16) & 0xFF;
        bool negative = parts[3] < 0;
        return magnitude.IsZero ? new(negative ? SignBit : UInt128.Zero) : Round(negative, magnitude, BigInteger.Pow(10, scale));
    }

    /// <summary>
    /// The <see cref="decimal"/> nearest to the number, with at most 28 decimal places, without trailing zeros. A <see cref="decimal"/>
    /// holds 28 or 29 significant digits, a binary128 number about 34: the conversion is exact for numbers that a decimal can hold
    /// (integers up to 2^96, fractions such as 0.5 or 0.375), and rounded, ties to even, otherwise. A zero has no sign.
    /// </summary>
    /// <exception cref="OverflowException">The number is a NaN, an infinity, or larger in magnitude than <see cref="decimal.MaxValue"/>.</exception>
    public decimal ToDecimal()
    {
        if (!IsFinite) throw new OverflowException($"{this} cannot be converted to a decimal.");
        var (negative, numerator, denominator) = Rational();
        if (numerator.IsZero) return 0m;
        var limit = BigInteger.One << 96;
        for (int scale = 28; scale >= 0; scale--)
        {
            var q = RoundedQuotient(numerator * BigInteger.Pow(10, scale), denominator);
            if (q >= limit) continue;
            if (q.IsZero) return 0m;
            while (scale > 0 && (q % 10).IsZero)
            {
                q /= 10;
                scale--;
            }
            var mask = new BigInteger(uint.MaxValue);
            return new decimal((int)(uint)(q & mask), (int)(uint)((q >> 32) & mask), (int)(uint)((q >> 64) & mask), negative, (byte)scale);
        }
        throw new OverflowException($"{this} is beyond the range of a decimal.");
    }

    /// <summary>The binary128 number of a <see cref="long"/>, exactly (an implicit conversion goes through <see cref="double"/>, as in C#).</summary>
    /// <param name="value">The value.</param>
    public static explicit operator XisfFloat128(long value) => FromInteger(value);

    /// <summary>The binary128 number of a <see cref="ulong"/>, exactly.</summary>
    /// <param name="value">The value.</param>
    public static explicit operator XisfFloat128(ulong value) => FromInteger(value);

    /// <summary>The binary128 number nearest to an <see cref="Int128"/>, ties to even (exact up to 2^113 in magnitude).</summary>
    /// <param name="value">The value.</param>
    public static explicit operator XisfFloat128(Int128 value) => FromInteger(value);

    /// <summary>The binary128 number nearest to a <see cref="UInt128"/>, ties to even (exact up to 2^113).</summary>
    /// <param name="value">The value.</param>
    public static explicit operator XisfFloat128(UInt128 value) => FromInteger(value);

    /// <summary>The binary128 number nearest to an integer, ties to even (exact up to 2^113).</summary>
    internal static XisfFloat128 FromInteger(BigInteger value) =>
        value.IsZero ? Zero : Round(value.Sign < 0, BigInteger.Abs(value), BigInteger.One);

    /// <summary>The exact value of a finite number: its sign and a fraction of a power of two.</summary>
    private (bool Negative, BigInteger Numerator, BigInteger Denominator) Rational()
    {
        int exponent = ExponentField;
        UInt128 fraction = _bits & FractionMask;
        if (exponent == 0 && fraction == 0) return (IsNegative, BigInteger.Zero, BigInteger.One);
        var m = (BigInteger)(exponent == 0 ? fraction : fraction | Hidden);
        int e = (exponent == 0 ? 1 : exponent) - ExponentBias - FractionBits;
        return e >= 0 ? (IsNegative, m << e, BigInteger.One) : (IsNegative, m, BigInteger.One << -e);
    }

    /// <summary>numerator / denominator rounded to the nearest integer, ties to even.</summary>
    private static BigInteger RoundedQuotient(BigInteger numerator, BigInteger denominator)
    {
        var q = BigInteger.DivRem(numerator, denominator, out var r);
        int c = (r << 1).CompareTo(denominator);
        return c > 0 || (c == 0 && !q.IsEven) ? q + 1 : q;
    }

    /// <summary>The binary128 number nearest to numerator / denominator (both positive), ties to even.</summary>
    private static XisfFloat128 Round(bool negative, BigInteger numerator, BigInteger denominator)
    {
        UInt128 sign = negative ? SignBit : UInt128.Zero;
        // The exponent of the first bit: top such that 2^top <= value < 2^(top+1).
        int top = (int)(numerator.GetBitLength() - denominator.GetBitLength());
        bool atLeast = top >= 0 ? numerator >= denominator << top : numerator << -top >= denominator;
        if (!atLeast) top--;
        if (top > ExponentBias) return new(sign | PositiveInfinity._bits);
        int lsb = Math.Max(top - FractionBits, MinLsbExponent);
        var q = lsb <= 0 ? RoundedQuotient(numerator << -lsb, denominator) : RoundedQuotient(numerator, denominator << lsb);
        if (q.IsZero) return new(sign);
        if (q.GetBitLength() > FractionBits + 1)
        {
            // Rounded up to the next power of two.
            q >>= 1;
            lsb++;
        }
        var m = (UInt128)q;
        if (m < Hidden) return new(sign | m); // subnormal (lsb is the smallest)
        int field = lsb + FractionBits + ExponentBias;
        if (field >= MaxExponentField) return new(sign | PositiveInfinity._bits);
        return new(sign | ((UInt128)field << FractionBits) | (m & FractionMask));
    }

    // ---- Text ----

    /// <summary>The longest number of significant digits needed to read a binary128 number back exactly.</summary>
    private const int MaxDigits = 36;

    /// <summary>Decimal exponents beyond which a text is an infinity or a zero, whatever its digits: binary128 spans about 10^-4966 to 10^4932.</summary>
    private const int MaxDecimalExponent = 4940, MinDecimalExponent = -4990;

    /// <summary>
    /// The significant digits of a text that are read exactly; the digits after them count only by whether they are all zeros. A
    /// binary128 number needs 36 digits; 800 decide the rounding of any text but those closer than 10^-800 (relatively) to a
    /// midpoint between two numbers, and keep the reading fast whatever the length of the text.
    /// </summary>
    private const int MaxExactDigits = 800;

    /// <summary>The powers of ten 10^(64 j), computed once when needed, and 10^0 to 10^63: any power of ten is one product of them.</summary>
    private static readonly object?[] TenBlocks = new object?[(MaxExactDigits + 5100) / 64 + 2];

    private static readonly BigInteger[] TenSmall = Enumerable.Range(0, 64).Select(k => BigInteger.Pow(10, k)).ToArray();

    private static BigInteger PowerOfTen(int n)
    {
        int block = n >> 6;
        if (block == 0) return TenSmall[n];
        BigInteger high;
        if (block < TenBlocks.Length)
        {
            // Boxed, so that another thread sees the whole value or nothing; a race computes the same value twice.
            high = (BigInteger)(TenBlocks[block] ??= BigInteger.Pow(10, block << 6));
        }
        else
        {
            high = BigInteger.Pow(10, block << 6);
        }
        return high * TenSmall[n & 63];
    }

    /// <summary>
    /// The number in the plain text form of XISF (section 8.3.3), invariant culture: a short decimal text that reads back the same
    /// number (the fewest significant digits that do when rounded to nearest, at most 36), <c>NaN</c>, <c>+Inf</c> or <c>-Inf</c>. The
    /// payload and the sign of a NaN are not written.
    /// </summary>
    public override string ToString()
    {
        if (IsNaN) return "NaN";
        if (IsInfinity) return IsNegative ? "-Inf" : "+Inf";
        var (negative, numerator, denominator) = Rational();
        if (numerator.IsZero) return negative ? "-0" : "0";
        // The digits that read back the number are those from some count on: more digits round nearer. A binary search finds it.
        int low = 1, high = MaxDigits;
        string best = Format(negative, numerator, denominator, MaxDigits);
        while (low < high)
        {
            int digits = (low + high) / 2;
            string text = Format(negative, numerator, denominator, digits);
            if (TryParse(text, out var back) && back._bits == _bits)
            {
                best = text;
                high = digits;
            }
            else
            {
                low = digits + 1;
            }
        }
        return best;
    }

    /// <summary>The value with a number of significant digits, rounded to nearest, ties to even.</summary>
    private static string Format(bool negative, BigInteger numerator, BigInteger denominator, int digits)
    {
        // An estimate of the decimal exponent of the first digit, corrected below.
        double log2 = (double)(numerator.GetBitLength() - denominator.GetBitLength());
        int exponent = (int)Math.Floor(log2 * 0.30102999566398120);
        BigInteger q;
        var low = PowerOfTen(digits - 1);
        var high = low * 10;
        while (true)
        {
            int scale = digits - 1 - exponent;
            q = scale >= 0
                ? RoundedQuotient(numerator * PowerOfTen(scale), denominator)
                : RoundedQuotient(numerator, denominator * PowerOfTen(-scale));
            if (q >= high) exponent++;
            else if (q < low) exponent--;
            else break;
        }
        string all = q.ToString(CultureInfo.InvariantCulture).TrimEnd('0');
        var text = new StringBuilder();
        if (negative) text.Append('-');
        if (exponent is >= -5 and < 21)
        {
            if (exponent < 0)
            {
                text.Append("0.").Append('0', -exponent - 1).Append(all);
            }
            else if (all.Length <= exponent + 1)
            {
                text.Append(all).Append('0', exponent + 1 - all.Length);
            }
            else
            {
                text.Append(all, 0, exponent + 1).Append('.').Append(all, exponent + 1, all.Length - exponent - 1);
            }
        }
        else
        {
            text.Append(all[0]);
            if (all.Length > 1) text.Append('.').Append(all, 1, all.Length - 1);
            text.Append('E').Append(exponent < 0 ? '-' : '+').Append(Math.Abs(exponent).ToString(CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    /// <summary>
    /// Reads a number in the plain text form of section 8.3.3 (<c>-1.25e-3</c>, <c>NaN</c>, <c>+Inf</c>, <c>-Inf</c>; also <c>nan</c>,
    /// <c>inf</c>, <c>infinity</c>), white space around it ignored, rounded to the nearest binary128 number, ties to even.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <exception cref="FormatException">The text is not a number.</exception>
    public static XisfFloat128 Parse(string text) =>
        TryParse(text, out var value) ? value : throw new FormatException($"'{text}' is not a valid Float128 number.");

    /// <summary>Reads a number as <see cref="Parse"/> does; returns false when the text is not a number.</summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The number, or zero.</param>
    public static bool TryParse(string? text, out XisfFloat128 value)
    {
        value = Zero;
        if (text is null) return false;
        var t = text.AsSpan().Trim();
        int i = 0;
        bool negative = false;
        if (i < t.Length && t[i] is '+' or '-') negative = t[i++] == '-';
        var word = t[i..];
        if (word.Equals("inf", StringComparison.OrdinalIgnoreCase) || word.Equals("infinity", StringComparison.OrdinalIgnoreCase))
        {
            value = negative ? NegativeInfinity : PositiveInfinity;
            return true;
        }
        if (word.Equals("nan", StringComparison.OrdinalIgnoreCase))
        {
            value = negative ? new(SignBit | NaN._bits) : NaN;
            return true;
        }
        var digits = new StringBuilder();
        long exponent = 0;
        bool any = false, dot = false, sticky = false;
        for (; i < t.Length; i++)
        {
            char c = t[i];
            if (char.IsAsciiDigit(c))
            {
                any = true;
                if (digits.Length == 0 && c == '0')
                {
                    if (dot) exponent--;
                    continue;
                }
                if (digits.Length >= MaxExactDigits)
                {
                    // Beyond the digits read exactly: only whether one is not zero matters.
                    sticky |= c != '0';
                    if (!dot) exponent++;
                    continue;
                }
                digits.Append(c);
                if (dot) exponent--;
            }
            else if (c == '.' && !dot)
            {
                dot = true;
            }
            else
            {
                break;
            }
        }
        if (!any) return false;
        if (i < t.Length)
        {
            if (t[i] is not ('e' or 'E')) return false;
            i++;
            bool minus = false;
            if (i < t.Length && t[i] is '+' or '-') minus = t[i++] == '-';
            if (i >= t.Length) return false;
            long e = 0;
            for (; i < t.Length; i++)
            {
                if (!char.IsAsciiDigit(t[i])) return false;
                // Saturates: an exponent this large makes an infinity or a zero anyway.
                e = Math.Min(e * 10 + (t[i] - '0'), 1_000_000_000L);
            }
            exponent += minus ? -e : e;
        }
        if (sticky)
        {
            // A digit after the last one read stands for the non-zero digits dropped: the text is strictly above the digits kept.
            digits.Append('1');
            exponent--;
        }
        UInt128 sign = negative ? SignBit : UInt128.Zero;
        if (digits.Length == 0)
        {
            value = new(sign);
            return true;
        }
        // value = digits * 10^exponent; its first digit is at 10^(exponent + count - 1).
        long magnitude = exponent + digits.Length - 1;
        if (magnitude > MaxDecimalExponent)
        {
            value = new(sign | PositiveInfinity._bits);
            return true;
        }
        if (magnitude < MinDecimalExponent)
        {
            value = new(sign);
            return true;
        }
        var number = BigInteger.Parse(digits.ToString(), NumberStyles.None, CultureInfo.InvariantCulture);
        value = exponent >= 0
            ? Round(negative, number * PowerOfTen((int)exponent), BigInteger.One)
            : Round(negative, number, PowerOfTen((int)-exponent));
        return true;
    }
}

/// <summary>
/// A complex number of two binary128 floating point values (<see cref="XisfFloat128"/>), the <c>Complex128</c> type of XISF. Its layout, the
/// real part then the imaginary part, is the one of the file.
/// </summary>
/// <param name="Real">The real part.</param>
/// <param name="Imaginary">The imaginary part.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct XisfComplex128(XisfFloat128 Real, XisfFloat128 Imaginary)
{
    /// <summary>The complex number of a <see cref="Complex"/>, exactly.</summary>
    /// <param name="value">The value.</param>
    public static implicit operator XisfComplex128(Complex value) => new(value.Real, value.Imaginary);

    /// <summary>The <see cref="Complex"/> nearest to the number: each part rounded to the nearest <see cref="double"/>.</summary>
    /// <param name="value">The value.</param>
    public static explicit operator Complex(XisfComplex128 value) => new(value.Real.ToDouble(), value.Imaginary.ToDouble());

    /// <summary>The number in the form of XISF, <c>(real,imaginary)</c>.</summary>
    public override string ToString() => "(" + Real + "," + Imaginary + ")";
}
