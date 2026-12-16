using System.Numerics;

namespace Eleris.XisfNet;

/// <summary>The sizes, names and .NET types of the sample formats, and the names of the other image attributes.</summary>
internal static class SampleFormats
{
    public static int Size(XisfSampleFormat format) => format switch
    {
        XisfSampleFormat.UInt8 => 1,
        XisfSampleFormat.UInt16 => 2,
        XisfSampleFormat.UInt32 or XisfSampleFormat.Float32 => 4,
        XisfSampleFormat.UInt64 or XisfSampleFormat.Float64 or XisfSampleFormat.Complex32 => 8,
        XisfSampleFormat.Complex64 => 16,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    /// <summary>The size of the numbers whose bytes are reversed for another byte order: half the sample for complex numbers.</summary>
    public static int ComponentSize(XisfSampleFormat format) => format switch
    {
        XisfSampleFormat.Complex32 => 4,
        XisfSampleFormat.Complex64 => 8,
        _ => Size(format),
    };

    public static Type ClrType(XisfSampleFormat format) => format switch
    {
        XisfSampleFormat.UInt8 => typeof(byte),
        XisfSampleFormat.UInt16 => typeof(ushort),
        XisfSampleFormat.UInt32 => typeof(uint),
        XisfSampleFormat.UInt64 => typeof(ulong),
        XisfSampleFormat.Float32 => typeof(float),
        XisfSampleFormat.Float64 => typeof(double),
        XisfSampleFormat.Complex32 => typeof(XisfComplex32),
        XisfSampleFormat.Complex64 => typeof(Complex),
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static XisfSampleFormat? FromClr(Type type)
    {
        foreach (var format in Enum.GetValues<XisfSampleFormat>())
            if (ClrType(format) == type) return format;
        return null;
    }

    /// <summary>Whether samples are real floating point numbers, whose images need bounds (section 11.5.1); complex images have no range.</summary>
    public static bool IsReal(XisfSampleFormat format) => format is XisfSampleFormat.Float32 or XisfSampleFormat.Float64;

    /// <summary>
    /// Whether bounds are the default representable range of an unsigned integer format, 0 to 2^k - 1 (section 8.5.5), which section 11.5.1
    /// says should not be written.
    /// </summary>
    public static bool IsDefaultRange(XisfSampleFormat format, XisfBounds bounds) => format switch
    {
        XisfSampleFormat.UInt8 => bounds == new XisfBounds(0, byte.MaxValue),
        XisfSampleFormat.UInt16 => bounds == new XisfBounds(0, ushort.MaxValue),
        XisfSampleFormat.UInt32 => bounds == new XisfBounds(0, uint.MaxValue),
        XisfSampleFormat.UInt64 => bounds == new XisfBounds(0, ulong.MaxValue),
        _ => false,
    };

    public static bool TryParse(string text, out XisfSampleFormat format)
    {
        // The alternate names of XISF 1.0.
        switch (text.Trim())
        {
            case "Byte": format = XisfSampleFormat.UInt8; return true;
            case "UShort": format = XisfSampleFormat.UInt16; return true;
            case "UInt": format = XisfSampleFormat.UInt32; return true;
            case "Float": format = XisfSampleFormat.Float32; return true;
            case "Double": format = XisfSampleFormat.Float64; return true;
        }
        foreach (var f in Enum.GetValues<XisfSampleFormat>())
            if (string.Equals(f.ToString(), text.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                format = f;
                return true;
            }
        format = default;
        return false;
    }

    public static string ColorSpaceName(XisfColorSpace space) => space switch
    {
        XisfColorSpace.Gray => "Gray",
        XisfColorSpace.Rgb => "RGB",
        XisfColorSpace.CieLab => "CIELab",
        _ => throw new ArgumentOutOfRangeException(nameof(space)),
    };

    public static bool TryParseColorSpace(string text, out XisfColorSpace space)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "gray": space = XisfColorSpace.Gray; return true;
            case "rgb": space = XisfColorSpace.Rgb; return true;
            case "cielab": space = XisfColorSpace.CieLab; return true;
            default: space = default; return false;
        }
    }

    public static string OrientationName(XisfImageOrientation orientation) => orientation switch
    {
        XisfImageOrientation.None => "0",
        XisfImageOrientation.Flip => "flip",
        XisfImageOrientation.Rotate90 => "90",
        XisfImageOrientation.Rotate90Flip => "90;flip",
        XisfImageOrientation.RotateMinus90 => "-90",
        XisfImageOrientation.RotateMinus90Flip => "-90;flip",
        XisfImageOrientation.Rotate180 => "180",
        XisfImageOrientation.Rotate180Flip => "180;flip",
        _ => throw new ArgumentOutOfRangeException(nameof(orientation)),
    };

    public static bool TryParseOrientation(string text, out XisfImageOrientation orientation)
    {
        string t = text.Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant();
        foreach (var o in Enum.GetValues<XisfImageOrientation>())
            if (OrientationName(o) == t)
            {
                orientation = o;
                return true;
            }
        orientation = default;
        return false;
    }

    /// <summary>The smallest number of channels of a color space.</summary>
    public static int NominalChannels(XisfColorSpace space) => space == XisfColorSpace.Gray ? 1 : 3;
}
