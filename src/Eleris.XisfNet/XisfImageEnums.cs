namespace Eleris.XisfNet;

/// <summary>The type of the samples of an image (the <c>sampleFormat</c> attribute), with the .NET type that reads them.</summary>
public enum XisfSampleFormat
{
    /// <summary>8-bit unsigned integers: <see cref="byte"/>.</summary>
    UInt8,

    /// <summary>16-bit unsigned integers: <see cref="ushort"/>.</summary>
    UInt16,

    /// <summary>32-bit unsigned integers: <see cref="uint"/>.</summary>
    UInt32,

    /// <summary>64-bit unsigned integers: <see cref="ulong"/>.</summary>
    UInt64,

    /// <summary>32-bit IEEE 754 floating point: <see cref="float"/>.</summary>
    Float32,

    /// <summary>64-bit IEEE 754 floating point: <see cref="double"/>.</summary>
    Float64,

    /// <summary>Complex numbers of two 32-bit floating point values: <see cref="XisfComplex32"/>.</summary>
    Complex32,

    /// <summary>Complex numbers of two 64-bit floating point values: <see cref="System.Numerics.Complex"/>.</summary>
    Complex64,
}

/// <summary>How the samples of an image with several channels are ordered (the <c>pixelStorage</c> attribute).</summary>
public enum XisfPixelStorage
{
    /// <summary>One plane per channel: all the samples of channel 0, then all those of channel 1, and so on. The default of XISF.</summary>
    Planar,

    /// <summary>Interleaved: the samples of the channels of pixel 0, then those of pixel 1, and so on.</summary>
    Normal,
}

/// <summary>The color space of an image (the <c>colorSpace</c> attribute).</summary>
public enum XisfColorSpace
{
    /// <summary>Grayscale: one nominal channel. The default.</summary>
    Gray,

    /// <summary>RGB: three nominal channels.</summary>
    Rgb,

    /// <summary>CIE L*a*b*: three nominal channels.</summary>
    CieLab,
}

/// <summary>
/// The orientation of an image (the <c>orientation</c> attribute): the rotation, then the horizontal flip, to apply to the stored
/// pixels to show the image as intended.
/// </summary>
public enum XisfImageOrientation
{
    /// <summary>As stored (<c>0</c>, or no attribute).</summary>
    None,

    /// <summary>A horizontal flip (<c>flip</c>).</summary>
    Flip,

    /// <summary>A rotation of +90 degrees (<c>90</c>).</summary>
    Rotate90,

    /// <summary>A rotation of +90 degrees, then a horizontal flip (<c>90;flip</c>).</summary>
    Rotate90Flip,

    /// <summary>A rotation of -90 degrees (<c>-90</c>).</summary>
    RotateMinus90,

    /// <summary>A rotation of -90 degrees, then a horizontal flip (<c>-90;flip</c>).</summary>
    RotateMinus90Flip,

    /// <summary>A rotation of 180 degrees (<c>180</c>).</summary>
    Rotate180,

    /// <summary>A rotation of 180 degrees, then a horizontal flip (<c>180;flip</c>).</summary>
    Rotate180Flip,
}

/// <summary>The range of the sample values of an image (the <c>bounds</c> attribute), required for floating point images.</summary>
/// <param name="Lower">The smallest value.</param>
/// <param name="Upper">The largest value.</param>
public readonly record struct XisfBounds(double Lower, double Upper);
