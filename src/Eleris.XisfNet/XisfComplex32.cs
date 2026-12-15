using System.Globalization;
using System.Runtime.InteropServices;

namespace Eleris.XisfNet;

/// <summary>
/// A complex number of two 32-bit floating point values, the <c>Complex32</c> type of XISF. Its layout, the real part then the imaginary
/// part, is the one of the file. <c>Complex64</c> is read as <see cref="System.Numerics.Complex"/>, which has the same layout with 64-bit
/// values.
/// </summary>
/// <param name="Real">The real part.</param>
/// <param name="Imaginary">The imaginary part.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct XisfComplex32(float Real, float Imaginary)
{
    /// <summary>The number in the form of XISF, <c>(real,imaginary)</c>.</summary>
    public override string ToString() =>
        "(" + Real.ToString("R", CultureInfo.InvariantCulture) + "," + Imaginary.ToString("R", CultureInfo.InvariantCulture) + ")";
}
