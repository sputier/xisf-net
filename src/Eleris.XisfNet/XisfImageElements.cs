using System.Globalization;
using System.Runtime.InteropServices;

namespace Eleris.XisfNet;

/// <summary>The unit of a <see cref="XisfResolution"/> (the <c>unit</c> attribute).</summary>
public enum XisfResolutionUnit
{
    /// <summary>Pixels per inch (<c>inch</c>). The default of XISF.</summary>
    Inch,

    /// <summary>Pixels per centimeter (<c>cm</c>).</summary>
    Centimeter,
}

/// <summary>
/// The spatial resolution of an image (a <c>Resolution</c> element): the number of pixels per unit, horizontally and vertically.
/// </summary>
public sealed record XisfResolution
{
    /// <summary>Creates a resolution.</summary>
    /// <param name="horizontal">The pixels per unit along the first dimension: finite and greater than 0.</param>
    /// <param name="vertical">The pixels per unit along the second dimension: finite and greater than 0.</param>
    /// <param name="unit">The unit, inch by default.</param>
    /// <exception cref="ArgumentOutOfRangeException">A resolution is not finite and greater than 0, or the unit is not defined.</exception>
    public XisfResolution(double horizontal, double vertical, XisfResolutionUnit unit = XisfResolutionUnit.Inch)
    {
        if (!double.IsFinite(horizontal) || horizontal <= 0)
            throw new ArgumentOutOfRangeException(nameof(horizontal), horizontal, "A resolution is finite and greater than 0.");
        if (!double.IsFinite(vertical) || vertical <= 0)
            throw new ArgumentOutOfRangeException(nameof(vertical), vertical, "A resolution is finite and greater than 0.");
        if (!Enum.IsDefined(unit)) throw new ArgumentOutOfRangeException(nameof(unit));
        Horizontal = horizontal;
        Vertical = vertical;
        Unit = unit;
    }

    /// <summary>The pixels per unit along the first dimension.</summary>
    public double Horizontal { get; }

    /// <summary>The pixels per unit along the second dimension.</summary>
    public double Vertical { get; }

    /// <summary>The unit of <see cref="Horizontal"/> and <see cref="Vertical"/>.</summary>
    public XisfResolutionUnit Unit { get; }
}

/// <summary>
/// The color filter array of a raw image (a <c>ColorFilterArray</c> element): the repeating pattern of filters over the pixels of the sensor,
/// such as the 2 x 2 <c>RGGB</c> of a Bayer matrix.
/// </summary>
public sealed record XisfColorFilterArray
{
    /// <summary>The characters a pattern is made of: red, green, blue, white (no filter), cyan, magenta, yellow, and 0 for a pixel with no filter data.</summary>
    internal const string Filters = "RGBWCMY0";

    /// <summary>Creates a color filter array.</summary>
    /// <param name="pattern">The filters row by row, <paramref name="width"/> times <paramref name="height"/> characters among
    /// <c>R</c>, <c>G</c>, <c>B</c>, <c>W</c>, <c>C</c>, <c>M</c>, <c>Y</c> and <c>0</c>; <c>RGGB</c> for a 2 x 2 Bayer pattern.</param>
    /// <param name="width">The number of columns of the pattern, at least 1.</param>
    /// <param name="height">The number of rows of the pattern, at least 1.</param>
    /// <param name="name">A name for the array, such as <c>RGGB</c>, or null.</param>
    /// <exception cref="ArgumentException">The pattern does not have exactly <paramref name="width"/> times <paramref name="height"/> filters,
    /// or holds a character that is not a filter.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A size is less than 1.</exception>
    public XisfColorFilterArray(string pattern, int width, int height, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (width < 1) throw new ArgumentOutOfRangeException(nameof(width), width, "The width of a pattern is at least 1.");
        if (height < 1) throw new ArgumentOutOfRangeException(nameof(height), height, "The height of a pattern is at least 1.");
        string? problem = Check(pattern, width, height);
        if (problem is not null) throw new ArgumentException(problem, nameof(pattern));
        Pattern = pattern;
        Width = width;
        Height = height;
        Name = name;
    }

    /// <summary>The filters row by row: <see cref="Width"/> times <see cref="Height"/> characters.</summary>
    public string Pattern { get; }

    /// <summary>The number of columns of the pattern.</summary>
    public int Width { get; }

    /// <summary>The number of rows of the pattern.</summary>
    public int Height { get; }

    /// <summary>A name for the array, or null.</summary>
    public string? Name { get; }

    /// <summary>The filter at a position of the pattern.</summary>
    /// <param name="column">The column, from 0 to <see cref="Width"/> - 1.</param>
    /// <param name="row">The row, from 0 to <see cref="Height"/> - 1.</param>
    public char FilterAt(int column, int row)
    {
        if ((uint)column >= (uint)Width) throw new ArgumentOutOfRangeException(nameof(column));
        if ((uint)row >= (uint)Height) throw new ArgumentOutOfRangeException(nameof(row));
        return Pattern[row * Width + column];
    }

    /// <summary>The problem of a pattern, or null when it is valid.</summary>
    internal static string? Check(string pattern, int width, int height)
    {
        long expected = (long)width * height;
        if (pattern.Length != expected)
            return $"The pattern '{XisfText.Shorten(pattern)}' has {pattern.Length} filters, but a width of {width} and a height of {height} need {expected}.";
        foreach (char c in pattern)
            if (!Filters.Contains(c, StringComparison.Ordinal))
                return $"The pattern '{XisfText.Shorten(pattern)}' holds '{c}', which is not a filter: use R, G, B, W, C, M, Y or 0.";
        return null;
    }
}

/// <summary>Four values, one for each of the red, green and blue channels of an image and one for its luminance (CIE L*).</summary>
/// <param name="Red">The value for the red channel.</param>
/// <param name="Green">The value for the green channel.</param>
/// <param name="Blue">The value for the blue channel.</param>
/// <param name="Luminance">The value for the luminance, and for the only channel of a grayscale image.</param>
public readonly record struct XisfChannelValues(double Red, double Green, double Blue, double Luminance)
{
    /// <summary>The same value for the four channels.</summary>
    /// <param name="value">The value.</param>
    public XisfChannelValues(double value) : this(value, value, value, value) { }

    internal bool All(Func<double, bool> test) => test(Red) && test(Green) && test(Blue) && test(Luminance);
}

/// <summary>
/// How an image is to be shown (a <c>DisplayFunction</c> element): a screen transfer function per channel, as PixInsight stores it. The values
/// are on a scale of 0 (the lowest sample value) to 1 (the highest).
/// </summary>
public sealed record XisfDisplayFunction
{
    /// <summary>Creates a display function.</summary>
    /// <param name="midtones">The midtones balance of each channel, from 0 to 1 (0.5 changes nothing).</param>
    /// <param name="shadows">The shadows clipping point of each channel, from 0 to 1.</param>
    /// <param name="highlights">The highlights clipping point of each channel, from 0 to 1.</param>
    /// <param name="lowRange">The low end of the dynamic range of each channel, usually 0.</param>
    /// <param name="highRange">The high end of the dynamic range of each channel, usually 1.</param>
    /// <param name="name">A name for the function, or null.</param>
    /// <exception cref="ArgumentException">A value is not finite or is out of its range, or the shadows are above the highlights.</exception>
    public XisfDisplayFunction(XisfChannelValues midtones, XisfChannelValues shadows, XisfChannelValues highlights, XisfChannelValues lowRange,
        XisfChannelValues highRange, string? name = null)
    {
        string? problem = Check(midtones, shadows, highlights, lowRange, highRange);
        if (problem is not null) throw new ArgumentException(problem);
        Midtones = midtones;
        Shadows = shadows;
        Highlights = highlights;
        LowRange = lowRange;
        HighRange = highRange;
        Name = name;
    }

    /// <summary>A function that changes nothing: midtones 0.5, shadows 0, highlights 1, range 0 to 1.</summary>
    public static XisfDisplayFunction Identity { get; } = new(new XisfChannelValues(0.5), new XisfChannelValues(0), new XisfChannelValues(1),
        new XisfChannelValues(0), new XisfChannelValues(1));

    /// <summary>The midtones balance of each channel (<c>m</c>).</summary>
    public XisfChannelValues Midtones { get; }

    /// <summary>The shadows clipping point of each channel (<c>s</c>).</summary>
    public XisfChannelValues Shadows { get; }

    /// <summary>The highlights clipping point of each channel (<c>h</c>).</summary>
    public XisfChannelValues Highlights { get; }

    /// <summary>The low end of the dynamic range of each channel (<c>l</c>).</summary>
    public XisfChannelValues LowRange { get; }

    /// <summary>The high end of the dynamic range of each channel (<c>r</c>).</summary>
    public XisfChannelValues HighRange { get; }

    /// <summary>A name for the function, or null.</summary>
    public string? Name { get; }

    /// <summary>The problem of a set of values, or null when they are valid.</summary>
    internal static string? Check(XisfChannelValues m, XisfChannelValues s, XisfChannelValues h, XisfChannelValues l, XisfChannelValues r)
    {
        var all = new (string Name, XisfChannelValues Values)[] { ("m", m), ("s", s), ("h", h), ("l", l), ("r", r) };
        foreach (var (name, values) in all)
            if (!values.All(double.IsFinite)) return $"The values of '{name}' must be finite numbers.";
        foreach (var (name, values) in all.Take(3))
            if (!values.All(v => v is >= 0 and <= 1)) return $"The values of '{name}' must be between 0 and 1.";
        if (s.Red > h.Red || s.Green > h.Green || s.Blue > h.Blue || s.Luminance > h.Luminance)
            return "The shadows clipping point 's' cannot be above the highlights clipping point 'h'.";
        return null;
    }
}

/// <summary>Three values, one for each of the red, green and blue primaries.</summary>
/// <param name="Red">The value for red.</param>
/// <param name="Green">The value for green.</param>
/// <param name="Blue">The value for blue.</param>
public readonly record struct XisfRgbValues(double Red, double Green, double Blue);

/// <summary>
/// The gamma of an RGB working space: the exponent of a power-law transfer function, or the sRGB transfer function. The default value is sRGB.
/// </summary>
public readonly record struct XisfGamma
{
    private XisfGamma(double exponent) => Exponent = exponent;

    /// <summary>The sRGB transfer function (<c>gamma="sRGB"</c>).</summary>
    public static XisfGamma Srgb => default;

    /// <summary>A power-law transfer function.</summary>
    /// <param name="exponent">The exponent, finite and greater than 0, such as 2.2.</param>
    /// <exception cref="ArgumentOutOfRangeException">The exponent is not finite and greater than 0.</exception>
    public static XisfGamma FromExponent(double exponent)
    {
        if (!double.IsFinite(exponent) || exponent <= 0)
            throw new ArgumentOutOfRangeException(nameof(exponent), exponent, "A gamma is finite and greater than 0.");
        return new XisfGamma(exponent);
    }

    /// <summary>The exponent of a power-law function, or null for sRGB.</summary>
    public double? Exponent { get; }

    /// <summary>Whether the function is sRGB.</summary>
    public bool IsSrgb => Exponent is null;

    /// <summary>The gamma as written in the <c>gamma</c> attribute: the exponent, or <c>sRGB</c>.</summary>
    public override string ToString() => Exponent is { } e ? e.ToString("R", CultureInfo.InvariantCulture) : "sRGB";
}

/// <summary>
/// The RGB working space of an image (an <c>RGBWorkingSpace</c> element): the chromaticity coordinates of its primaries, the luminance
/// coefficients and the gamma.
/// </summary>
public sealed record XisfRgbWorkingSpace
{
    /// <summary>Creates a working space.</summary>
    /// <param name="x">The CIE x chromaticity coordinate of the red, green and blue primaries, each from 0 to 1.</param>
    /// <param name="y">The CIE y chromaticity coordinate of the red, green and blue primaries, each from 0 to 1.</param>
    /// <param name="luminance">The luminance coefficients (CIE Y) of the red, green and blue primaries, each from 0 to 1.</param>
    /// <param name="gamma">The gamma.</param>
    /// <param name="name">The name of the space, such as <c>sRGB IEC61966-2.1</c>, or null.</param>
    /// <exception cref="ArgumentException">A coordinate or coefficient is not finite or is out of its range.</exception>
    public XisfRgbWorkingSpace(XisfRgbValues x, XisfRgbValues y, XisfRgbValues luminance, XisfGamma gamma, string? name = null)
    {
        string? problem = Check("x", x) ?? Check("y", y) ?? Check("Y", luminance);
        if (problem is not null) throw new ArgumentException(problem);
        X = x;
        Y = y;
        Luminance = luminance;
        Gamma = gamma;
        Name = name;
    }

    /// <summary>
    /// The sRGB working space, the default of XISF, with the values of the specification (section 11.8): the primaries of sRGB adapted
    /// from D65 to the D50 reference white with the Bradford transform, the luminance coefficients relative to D50, and the sRGB gamma.
    /// </summary>
    public static XisfRgbWorkingSpace Srgb { get; } = new(new XisfRgbValues(0.648431, 0.321152, 0.155886), new XisfRgbValues(0.330856, 0.597871, 0.066044),
        new XisfRgbValues(0.222491, 0.716888, 0.060621), XisfGamma.Srgb, "sRGB IEC61966-2.1");

    /// <summary>
    /// Creates a working space from the chromaticity coordinates of its primaries, relative to D50: the luminance coefficients are derived
    /// from them, as section 8.5.4.1 requires of an encoder.
    /// </summary>
    /// <param name="x">The CIE x chromaticity coordinate of the red, green and blue primaries.</param>
    /// <param name="y">The CIE y chromaticity coordinate of the red, green and blue primaries.</param>
    /// <param name="gamma">The gamma.</param>
    /// <param name="name">The name of the space, or null.</param>
    /// <exception cref="ArgumentException">A coordinate is out of its range, or the primaries do not define a valid RGB working space.</exception>
    public static XisfRgbWorkingSpace FromPrimaries(XisfRgbValues x, XisfRgbValues y, XisfGamma gamma, string? name = null)
    {
        string? problem = Check("x", x) ?? Check("y", y);
        if (problem is not null) throw new ArgumentException(problem);
        var luminance = DeriveLuminance(x, y) ?? throw new ArgumentException("The primaries do not define a valid RGB working space.");
        return new XisfRgbWorkingSpace(x, y, luminance, gamma, name);
    }

    /// <summary>The D50 reference white of XISF, in CIE XYZ (the values with which the sRGB example of section 11.8 is computed).</summary>
    private static readonly (double X, double Y, double Z) D50 = (0.96422, 1.0, 0.82521);

    /// <summary>
    /// The luminance coefficients of primaries relative to D50 (section 8.5.4.1): the Y of each primary such that the three add up to the
    /// reference white. Null when the primaries do not define a valid working space (a y of 0, primaries in a line, a coefficient not
    /// between 0 and 1).
    /// </summary>
    internal static XisfRgbValues? DeriveLuminance(XisfRgbValues x, XisfRgbValues y)
    {
        if (y.Red <= 0 || y.Green <= 0 || y.Blue <= 0) return null;
        // The columns are the XYZ of each primary for Y = 1; the coefficients S solve M S = white.
        double[,] m =
        {
            { x.Red / y.Red, x.Green / y.Green, x.Blue / y.Blue },
            { 1, 1, 1 },
            { (1 - x.Red - y.Red) / y.Red, (1 - x.Green - y.Green) / y.Green, (1 - x.Blue - y.Blue) / y.Blue },
        };
        double det = Det(m);
        if (!double.IsFinite(det) || Math.Abs(det) < 1e-12) return null;
        double[] w = [D50.X, D50.Y, D50.Z];
        var s = new double[3];
        for (int column = 0; column < 3; column++)
        {
            var replaced = (double[,])m.Clone();
            for (int row = 0; row < 3; row++) replaced[row, column] = w[row];
            s[column] = Det(replaced) / det;
        }
        if (s.Any(v => !double.IsFinite(v) || v <= 0 || v > 1)) return null;
        // Six decimals, as the examples of the specification: a space given with those values is written back as it was.
        return new XisfRgbValues(Math.Round(s[0], 6), Math.Round(s[1], 6), Math.Round(s[2], 6));

        static double Det(double[,] a) =>
            a[0, 0] * (a[1, 1] * a[2, 2] - a[1, 2] * a[2, 1]) - a[0, 1] * (a[1, 0] * a[2, 2] - a[1, 2] * a[2, 0])
            + a[0, 2] * (a[1, 0] * a[2, 1] - a[1, 1] * a[2, 0]);
    }

    /// <summary>The CIE x chromaticity coordinates of the red, green and blue primaries (<c>x</c>).</summary>
    public XisfRgbValues X { get; }

    /// <summary>The CIE y chromaticity coordinates of the red, green and blue primaries (<c>y</c>).</summary>
    public XisfRgbValues Y { get; }

    /// <summary>
    /// The luminance coefficients of the red, green and blue primaries (<c>Y</c>), as given or read. A save writes the coefficients derived
    /// from <see cref="X"/> and <see cref="Y"/> (section 8.5.4.1), which are the same for a consistent space.
    /// </summary>
    public XisfRgbValues Luminance { get; }

    /// <summary>The gamma (<c>gamma</c>).</summary>
    public XisfGamma Gamma { get; }

    /// <summary>The name of the space, or null.</summary>
    public string? Name { get; }

    /// <summary>The problem of a set of three values, or null when they are valid.</summary>
    internal static string? Check(string attribute, XisfRgbValues values) =>
        values.Red is >= 0 and <= 1 && values.Green is >= 0 and <= 1 && values.Blue is >= 0 and <= 1
            ? null
            : $"The values of '{attribute}' must be numbers from 0 to 1.";
}

/// <summary>An ICC color profile embedded in an image (an <c>ICCProfile</c> element). The bytes are kept as they are, not interpreted.</summary>
public sealed class XisfIccProfile
{
    private readonly byte[] _data;

    /// <summary>Creates a profile from its bytes, which are copied.</summary>
    /// <param name="data">The bytes of the profile, at least 1.</param>
    /// <exception cref="ArgumentException">There are no bytes.</exception>
    public XisfIccProfile(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) throw new ArgumentException("An ICC profile has at least one byte.", nameof(data));
        _data = data.ToArray();
    }

    /// <summary>A profile that owns its bytes.</summary>
    internal XisfIccProfile(byte[] owned) => _data = owned;

    /// <summary>The bytes of the profile.</summary>
    public ReadOnlyMemory<byte> Data => _data;

    /// <summary>The number of bytes of the profile.</summary>
    public int Length => _data.Length;

    /// <summary>The bytes of the profile, not copied.</summary>
    internal byte[] Bytes => _data;

    /// <summary>A copy of the bytes of the profile.</summary>
    public byte[] ToArray() => (byte[])_data.Clone();

    /// <summary>A text for display: the size of the profile.</summary>
    public override string ToString() => $"ICC profile, {_data.Length} bytes";
}

/// <summary>
/// A small version of an image kept with it (a <c>Thumbnail</c> element): two dimensions, 8 or 16 bits per sample. Its samples are held in memory.
/// </summary>
public sealed class XisfThumbnail
{
    private readonly byte[] _samples;
    private XisfBounds? _bounds;

    private XisfThumbnail(byte[] samples, int width, int height, int channelCount, XisfSampleFormat format, XisfColorSpace colorSpace,
        XisfPixelStorage storage, XisfBounds? bounds)
    {
        _samples = samples;
        Width = width;
        Height = height;
        ChannelCount = channelCount;
        SampleFormat = format;
        ColorSpace = colorSpace;
        PixelStorage = storage;
        _bounds = bounds;
    }

    /// <summary>The largest width and height of a thumbnail: they "should not be greater than 1024 pixels" (section 11.12).</summary>
    internal const int MaxSize = 1024;

    /// <summary>Creates a thumbnail from samples, which are copied.</summary>
    /// <typeparam name="T"><see cref="byte"/> for 8-bit samples (<see cref="XisfSampleFormat.UInt8"/>) or <see cref="ushort"/> for 16-bit samples
    /// (<see cref="XisfSampleFormat.UInt16"/>).</typeparam>
    /// <param name="samples">The samples, <paramref name="width"/> times <paramref name="height"/> times <paramref name="channelCount"/> of them,
    /// in the order of <paramref name="layout"/>.</param>
    /// <param name="width">The number of columns, from 1 to 1024 (section 11.12).</param>
    /// <param name="height">The number of rows, from 1 to 1024 (section 11.12).</param>
    /// <param name="channelCount">The number of channels, at least 1.</param>
    /// <param name="colorSpace">The color space; by default RGB for 3 channels or more, and gray for fewer.</param>
    /// <param name="layout">The order of the samples, which becomes the <see cref="PixelStorage"/> of the thumbnail.</param>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not <see cref="byte"/> or <see cref="ushort"/>, the number of samples is
    /// not the one of the geometry, or the color space needs more channels.</exception>
    public static XisfThumbnail Create<T>(ReadOnlySpan<T> samples, int width, int height, int channelCount = 1, XisfColorSpace? colorSpace = null,
        XisfPixelStorage layout = XisfPixelStorage.Planar) where T : unmanaged
    {
        XisfSampleFormat format = typeof(T) == typeof(byte) ? XisfSampleFormat.UInt8
            : typeof(T) == typeof(ushort) ? XisfSampleFormat.UInt16
            : throw new ArgumentException($"The samples of a thumbnail are byte or ushort, not {typeof(T).Name}.");
        if (width is < 1 or > MaxSize) throw new ArgumentOutOfRangeException(nameof(width), width, "The width of a thumbnail is from 1 to 1024 (section 11.12).");
        if (height is < 1 or > MaxSize) throw new ArgumentOutOfRangeException(nameof(height), height, "The height of a thumbnail is from 1 to 1024 (section 11.12).");
        if (channelCount < 1) throw new ArgumentOutOfRangeException(nameof(channelCount), channelCount, "A thumbnail has at least one channel.");
        if (!Enum.IsDefined(layout)) throw new ArgumentOutOfRangeException(nameof(layout));
        var space = colorSpace ?? (channelCount >= 3 ? XisfColorSpace.Rgb : XisfColorSpace.Gray);
        if (!Enum.IsDefined(space)) throw new ArgumentOutOfRangeException(nameof(colorSpace));
        // Section 11.12: RGB or grayscale, with at most one alpha channel.
        if (space == XisfColorSpace.CieLab) throw new ArgumentException("A thumbnail is RGB or grayscale, not CIE L*a*b*.", nameof(colorSpace));
        if (channelCount < SampleFormats.NominalChannels(space))
            throw new ArgumentException($"The color space {space} needs at least {SampleFormats.NominalChannels(space)} channels; the thumbnail has {channelCount}.", nameof(colorSpace));
        if (channelCount > SampleFormats.NominalChannels(space) + 1)
            throw new ArgumentException($"A {space} thumbnail has at most one alpha channel, {SampleFormats.NominalChannels(space) + 1} channels in all; it has {channelCount}.", nameof(channelCount));
        long count = (long)width * height * channelCount;
        if (count != samples.Length)
            throw new ArgumentException($"The geometry holds {count} samples, but {samples.Length} were given.", nameof(samples));
        return new XisfThumbnail(MemoryMarshal.AsBytes(samples).ToArray(), width, height, channelCount, format, space, layout, null);
    }

    /// <summary>A thumbnail built by the reader from the bytes of its block, in the byte order of the machine, which it owns.</summary>
    internal static XisfThumbnail FromBytes(byte[] samples, int width, int height, int channelCount, XisfSampleFormat format, XisfColorSpace colorSpace,
        XisfPixelStorage storage, XisfBounds? bounds) =>
        new(samples, width, height, channelCount, format, colorSpace, storage, bounds);

    /// <summary>The number of columns.</summary>
    public int Width { get; }

    /// <summary>The number of rows.</summary>
    public int Height { get; }

    /// <summary>The number of channels.</summary>
    public int ChannelCount { get; }

    /// <summary>The number of samples: width times height times channels.</summary>
    public int SampleCount => _samples.Length / SampleFormats.Size(SampleFormat);

    /// <summary><see cref="XisfSampleFormat.UInt8"/> or <see cref="XisfSampleFormat.UInt16"/>.</summary>
    public XisfSampleFormat SampleFormat { get; }

    /// <summary>The color space.</summary>
    public XisfColorSpace ColorSpace { get; }

    /// <summary>The order of the samples, as <see cref="XisfImage.PixelStorage"/>.</summary>
    public XisfPixelStorage PixelStorage { get; }

    /// <summary>
    /// The range of the sample values read from a <c>bounds</c> attribute, or null for the whole range of the sample format. Section 11.12
    /// gives a thumbnail no <c>bounds</c>: it is read from the files that have one, and never written.
    /// </summary>
    public XisfBounds? Bounds
    {
        get => _bounds;
        set => _bounds = value is { } b && !(double.IsFinite(b.Lower) && double.IsFinite(b.Upper) && b.Lower < b.Upper)
            ? throw new ArgumentException("The bounds must be finite, the lower below the upper.", nameof(value))
            : value;
    }

    /// <summary>Copies the samples, in the order of <see cref="PixelStorage"/>.</summary>
    /// <typeparam name="T"><see cref="byte"/> for <see cref="XisfSampleFormat.UInt8"/>, <see cref="ushort"/> for <see cref="XisfSampleFormat.UInt16"/>.</typeparam>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format.</exception>
    public T[] ReadPixels<T>() where T : unmanaged
    {
        if (typeof(T) != SampleFormats.ClrType(SampleFormat))
            throw new InvalidOperationException(
                $"The samples of the thumbnail are {SampleFormat}: read them as {SampleFormats.ClrType(SampleFormat).Name}, not {typeof(T).Name}.");
        return MemoryMarshal.Cast<byte, T>(_samples).ToArray();
    }

    /// <summary>The bytes of the samples in the byte order of the machine, not copied.</summary>
    internal byte[] SampleBytes => _samples;

    /// <summary>A text for display: the geometry, the sample format and the color space.</summary>
    public override string ToString() => $"{Width} x {Height} x {ChannelCount} channel(s), {SampleFormat}, {SampleFormats.ColorSpaceName(ColorSpace)}";
}
