using System.Numerics;
using System.Runtime.InteropServices;

namespace Eleris.XisfNet;

/// <summary>What the library knows of each property type: its .NET type, the size of its items, how to allocate its arrays.</summary>
internal static class PropertyTypes
{
    internal enum Shape { Unknown, Scalar, String, TimePoint, Vector, Matrix, Table }

    internal sealed record Entry(XisfPropertyType Type, Shape Shape, Type ClrType, Type? ItemType, int ItemSize, int ComponentSize,
        Func<int, Array>? NewVector, Func<int, int, Array>? NewMatrix);

    private static readonly Dictionary<XisfPropertyType, Entry> ByType = [];
    private static readonly Dictionary<string, XisfPropertyType> ByName = new(StringComparer.Ordinal);
    private static readonly Dictionary<Type, XisfPropertyType> ByClr = [];

    static PropertyTypes()
    {
        Scalar<bool>(XisfPropertyType.Boolean, 1, 1);
        Item<sbyte>(XisfPropertyType.Int8, XisfPropertyType.I8Vector, XisfPropertyType.I8Matrix, 1);
        Item<byte>(XisfPropertyType.UInt8, XisfPropertyType.UI8Vector, XisfPropertyType.UI8Matrix, 1);
        Item<short>(XisfPropertyType.Int16, XisfPropertyType.I16Vector, XisfPropertyType.I16Matrix, 2);
        Item<ushort>(XisfPropertyType.UInt16, XisfPropertyType.UI16Vector, XisfPropertyType.UI16Matrix, 2);
        Item<int>(XisfPropertyType.Int32, XisfPropertyType.I32Vector, XisfPropertyType.I32Matrix, 4);
        Item<uint>(XisfPropertyType.UInt32, XisfPropertyType.UI32Vector, XisfPropertyType.UI32Matrix, 4);
        Item<long>(XisfPropertyType.Int64, XisfPropertyType.I64Vector, XisfPropertyType.I64Matrix, 8);
        Item<ulong>(XisfPropertyType.UInt64, XisfPropertyType.UI64Vector, XisfPropertyType.UI64Matrix, 8);
        Item<float>(XisfPropertyType.Float32, XisfPropertyType.F32Vector, XisfPropertyType.F32Matrix, 4);
        Item<double>(XisfPropertyType.Float64, XisfPropertyType.F64Vector, XisfPropertyType.F64Matrix, 8);
        Item<XisfComplex32>(XisfPropertyType.Complex32, XisfPropertyType.C32Vector, XisfPropertyType.C32Matrix, 4);
        Item<Complex>(XisfPropertyType.Complex64, XisfPropertyType.C64Vector, XisfPropertyType.C64Matrix, 8);
        Item<Int128>(XisfPropertyType.Int128, XisfPropertyType.I128Vector, XisfPropertyType.I128Matrix, 16);
        Item<UInt128>(XisfPropertyType.UInt128, XisfPropertyType.UI128Vector, XisfPropertyType.UI128Matrix, 16);
        Item<XisfFloat128>(XisfPropertyType.Float128, XisfPropertyType.F128Vector, XisfPropertyType.F128Matrix, 16);
        Item<XisfComplex128>(XisfPropertyType.Complex128, XisfPropertyType.C128Vector, XisfPropertyType.C128Matrix, 16);
        Add(new Entry(XisfPropertyType.String, Shape.String, typeof(string), null, 0, 0, null, null));
        Add(new Entry(XisfPropertyType.TimePoint, Shape.TimePoint, typeof(DateTimeOffset), null, 0, 0, null, null));
        Add(new Entry(XisfPropertyType.Table, Shape.Table, typeof(XisfTable), null, 0, 0, null, null));
    }

    private static void Add(Entry entry)
    {
        ByType[entry.Type] = entry;
        ByName[entry.Type.ToString()] = entry.Type;
        ByClr[entry.ClrType] = entry.Type;
    }

    private static void Scalar<T>(XisfPropertyType type, int size, int component) where T : unmanaged =>
        Add(new Entry(type, Shape.Scalar, typeof(T), typeof(T), size, component, null, null));

    private static void Item<T>(XisfPropertyType scalar, XisfPropertyType vector, XisfPropertyType matrix, int component) where T : unmanaged
    {
        int size = System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
        Scalar<T>(scalar, size, component);
        Add(new Entry(vector, Shape.Vector, typeof(T[]), typeof(T), size, component, n => new T[n], null));
        Add(new Entry(matrix, Shape.Matrix, typeof(T[,]), typeof(T), size, component, null, (r, c) => new T[r, c]));
    }

    public static Entry Get(XisfPropertyType type) =>
        ByType.TryGetValue(type, out var entry) ? entry : throw new ArgumentOutOfRangeException(nameof(type), $"{type} has no fixed .NET type.");

    // The alternate names of XISF 1.0 for some scalar, vector and matrix types.
    private static readonly Dictionary<string, XisfPropertyType> Alternates = new(StringComparer.Ordinal)
    {
        ["Byte"] = XisfPropertyType.UInt8, ["Short"] = XisfPropertyType.Int16, ["UShort"] = XisfPropertyType.UInt16,
        ["Int"] = XisfPropertyType.Int32, ["UInt"] = XisfPropertyType.UInt32, ["Float"] = XisfPropertyType.Float32,
        ["Double"] = XisfPropertyType.Float64, ["Quad"] = XisfPropertyType.Float128, ["Complex"] = XisfPropertyType.Complex64,
        ["ByteArray"] = XisfPropertyType.UI8Vector, ["IVector"] = XisfPropertyType.I32Vector, ["UIVector"] = XisfPropertyType.UI32Vector,
        ["Vector"] = XisfPropertyType.F64Vector,
        ["ByteMatrix"] = XisfPropertyType.UI8Matrix, ["IMatrix"] = XisfPropertyType.I32Matrix, ["UIMatrix"] = XisfPropertyType.UI32Matrix,
        ["Matrix"] = XisfPropertyType.F64Matrix,
    };

    /// <summary>
    /// The type of a name of the <c>type</c> attribute, alternate names included (<c>ByteArray</c> is <c>UI8Vector</c>, <c>Double</c> is
    /// <c>Float64</c>...), or <see cref="XisfPropertyType.Unknown"/>.
    /// </summary>
    public static XisfPropertyType FromName(string name) =>
        ByName.TryGetValue(name, out var type) ? type : Alternates.GetValueOrDefault(name, XisfPropertyType.Unknown);

    /// <summary>The property type of a .NET value, or null when no type of XISF holds it.</summary>
    public static XisfPropertyType? FromClr(Type type) => ByClr.TryGetValue(type, out var t) ? t : null;

    /// <summary>The bytes of an array of a vector or matrix (not a copy).</summary>
    public static Span<byte> Bytes(Array array, int itemSize) =>
        MemoryMarshal.CreateSpan(ref MemoryMarshal.GetArrayDataReference(array), checked(array.Length * itemSize));
}
