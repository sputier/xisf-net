namespace Eleris.XisfNet;

/// <summary>
/// The type of an XISF property, named as in the <c>type</c> attribute. Each type has one .NET type for its value: scalars are the .NET
/// numbers (<c>Int8</c> is <see cref="sbyte"/>, <c>UInt8</c> <see cref="byte"/>, ..., <c>Float64</c> <see cref="double"/>), <c>Complex32</c> is
/// <see cref="XisfComplex32"/>, <c>Complex64</c> <see cref="System.Numerics.Complex"/>, <c>String</c> <see cref="string"/>, <c>TimePoint</c>
/// <see cref="DateTimeOffset"/>, vectors are one-dimensional arrays (<c>F64Vector</c> is <c>double[]</c>) and matrices two-dimensional arrays
/// (<c>F64Matrix</c> is <c>double[,]</c>, rows first). The 128-bit types are <see cref="System.Int128"/>, <see cref="System.UInt128"/>,
/// <see cref="XisfFloat128"/> and <see cref="XisfComplex128"/>; a <c>Table</c> is an <see cref="XisfTable"/>.
/// </summary>
public enum XisfPropertyType
{
    /// <summary>A type that this version of the library does not know. Its value is kept as read, and written back as it was.</summary>
    Unknown,

    /// <summary>A <see cref="bool"/>.</summary>
    Boolean,

    /// <summary>An <see cref="sbyte"/>.</summary>
    Int8,

    /// <summary>A <see cref="byte"/>.</summary>
    UInt8,

    /// <summary>A <see cref="short"/>.</summary>
    Int16,

    /// <summary>A <see cref="ushort"/>.</summary>
    UInt16,

    /// <summary>An <see cref="int"/>.</summary>
    Int32,

    /// <summary>A <see cref="uint"/>.</summary>
    UInt32,

    /// <summary>A <see cref="long"/>.</summary>
    Int64,

    /// <summary>A <see cref="ulong"/>.</summary>
    UInt64,

    /// <summary>A <see cref="float"/>.</summary>
    Float32,

    /// <summary>A <see cref="double"/>.</summary>
    Float64,

    /// <summary>An <see cref="XisfComplex32"/>.</summary>
    Complex32,

    /// <summary>A <see cref="System.Numerics.Complex"/>.</summary>
    Complex64,

    /// <summary>A <see cref="string"/>.</summary>
    String,

    /// <summary>A <see cref="DateTimeOffset"/>, written in ISO 8601.</summary>
    TimePoint,

    /// <summary>An <c>sbyte[]</c>.</summary>
    I8Vector,

    /// <summary>A <c>byte[]</c>.</summary>
    UI8Vector,

    /// <summary>A <c>short[]</c>.</summary>
    I16Vector,

    /// <summary>A <c>ushort[]</c>.</summary>
    UI16Vector,

    /// <summary>An <c>int[]</c>.</summary>
    I32Vector,

    /// <summary>A <c>uint[]</c>.</summary>
    UI32Vector,

    /// <summary>A <c>long[]</c>.</summary>
    I64Vector,

    /// <summary>A <c>ulong[]</c>.</summary>
    UI64Vector,

    /// <summary>A <c>float[]</c>.</summary>
    F32Vector,

    /// <summary>A <c>double[]</c>.</summary>
    F64Vector,

    /// <summary>An <c>XisfComplex32[]</c>.</summary>
    C32Vector,

    /// <summary>A <c>Complex[]</c>.</summary>
    C64Vector,

    /// <summary>An <c>sbyte[,]</c>.</summary>
    I8Matrix,

    /// <summary>A <c>byte[,]</c>.</summary>
    UI8Matrix,

    /// <summary>A <c>short[,]</c>.</summary>
    I16Matrix,

    /// <summary>A <c>ushort[,]</c>.</summary>
    UI16Matrix,

    /// <summary>An <c>int[,]</c>.</summary>
    I32Matrix,

    /// <summary>A <c>uint[,]</c>.</summary>
    UI32Matrix,

    /// <summary>A <c>long[,]</c>.</summary>
    I64Matrix,

    /// <summary>A <c>ulong[,]</c>.</summary>
    UI64Matrix,

    /// <summary>A <c>float[,]</c>.</summary>
    F32Matrix,

    /// <summary>A <c>double[,]</c>.</summary>
    F64Matrix,

    /// <summary>An <c>XisfComplex32[,]</c>.</summary>
    C32Matrix,

    /// <summary>A <c>Complex[,]</c>.</summary>
    C64Matrix,

    /// <summary>An <see cref="System.Int128"/> (optional in XISF 1.0, section 8.1).</summary>
    Int128,

    /// <summary>A <see cref="System.UInt128"/> (optional in XISF 1.0, section 8.1).</summary>
    UInt128,

    /// <summary>An <see cref="XisfFloat128"/>, IEEE 754 binary128 (optional in XISF 1.0, section 8.1; alternate name <c>Quad</c>).</summary>
    Float128,

    /// <summary>An <see cref="XisfComplex128"/> (optional in XISF 1.0, section 8.4.4.2).</summary>
    Complex128,

    /// <summary>An <c>Int128[]</c>.</summary>
    I128Vector,

    /// <summary>A <c>UInt128[]</c>.</summary>
    UI128Vector,

    /// <summary>An <c>XisfFloat128[]</c>.</summary>
    F128Vector,

    /// <summary>An <c>XisfComplex128[]</c>.</summary>
    C128Vector,

    /// <summary>An <c>Int128[,]</c>.</summary>
    I128Matrix,

    /// <summary>A <c>UInt128[,]</c>.</summary>
    UI128Matrix,

    /// <summary>An <c>XisfFloat128[,]</c>.</summary>
    F128Matrix,

    /// <summary>An <c>XisfComplex128[,]</c>.</summary>
    C128Matrix,

    /// <summary>
    /// An <see cref="XisfTable"/>: a table of rows of typed cells, written as a <c>Table</c> element (sections 8.4.4.7, 11.2 and 11.3). A
    /// table property belongs to an image or to the file (<see cref="XisfFile.Properties"/>), not to the metadata.
    /// </summary>
    Table,
}
