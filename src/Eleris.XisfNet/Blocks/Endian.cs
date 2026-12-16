using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Eleris.XisfNet.Blocks;

/// <summary>Byte order conversions of the items of a block.</summary>
internal static class Endian
{
    /// <summary>Whether items stored in a byte order must be reversed to be read by this machine.</summary>
    public static bool MustSwap(XisfByteOrder order) => (order == XisfByteOrder.BigEndian) == BitConverter.IsLittleEndian;

    /// <summary>Reverses the bytes of every component (a number, or one half of a complex number) of the data, in place.</summary>
    public static void SwapInPlace(Span<byte> data, int componentSize)
    {
        switch (componentSize)
        {
            case 1:
                return;
            case 2:
                var u16 = MemoryMarshal.Cast<byte, ushort>(data);
                BinaryPrimitives.ReverseEndianness(u16, u16);
                return;
            case 4:
                var u32 = MemoryMarshal.Cast<byte, uint>(data);
                BinaryPrimitives.ReverseEndianness(u32, u32);
                return;
            case 8:
                var u64 = MemoryMarshal.Cast<byte, ulong>(data);
                BinaryPrimitives.ReverseEndianness(u64, u64);
                return;
            case 16:
                var u128 = MemoryMarshal.Cast<byte, UInt128>(data);
                BinaryPrimitives.ReverseEndianness(u128, u128);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(componentSize));
        }
    }

    /// <summary>Reverses the bytes of every component of a span of any length (more than 2 GB of bytes is allowed).</summary>
    public static void SwapInPlace<T>(Span<T> data, int componentSize) where T : unmanaged
    {
        if (componentSize == 1) return;
        int step = Math.Max(1, (1 << 28) / Math.Max(1, System.Runtime.CompilerServices.Unsafe.SizeOf<T>()));
        for (int i = 0; i < data.Length; i += step)
            SwapInPlace(MemoryMarshal.AsBytes(data.Slice(i, Math.Min(step, data.Length - i))), componentSize);
    }
}
