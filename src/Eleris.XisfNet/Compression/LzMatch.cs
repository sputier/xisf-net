using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// Reads and compares of the LZ77 match finders (LZ4, LZ4HC, Zstandard encoders), without the bounds checks of span slicing. Each
/// method checks the positions it is given against the input before reading it: a wrong position is a bug of the caller, reported
/// with an exception, never a read out of bounds.
/// </summary>
internal static class LzMatch
{
    /// <summary>The 4 bytes at <paramref name="position"/>, little-endian; <c>position + 4</c> must not exceed the input.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint ReadUInt32(ReadOnlySpan<byte> input, int position)
    {
        if (input.Length < 4 || (uint)position > (uint)(input.Length - 4)) ThrowOutOfRange();
        uint value = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref MemoryMarshal.GetReference(input), position));
        return BitConverter.IsLittleEndian ? value : BinaryPrimitives.ReverseEndianness(value);
    }

    /// <summary>The 8 bytes at <paramref name="position"/>, little-endian; <c>position + 8</c> must not exceed the input.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong ReadUInt64(ReadOnlySpan<byte> input, int position)
    {
        if (input.Length < 8 || (uint)position > (uint)(input.Length - 8)) ThrowOutOfRange();
        ulong value = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref MemoryMarshal.GetReference(input), position));
        return BitConverter.IsLittleEndian ? value : BinaryPrimitives.ReverseEndianness(value);
    }

    /// <summary>
    /// The number of equal bytes at the start of <c>input[a..]</c> and <c>input[b..]</c>, at most <paramref name="maxLength"/>; both
    /// ranges of <paramref name="maxLength"/> bytes must be inside the input.
    /// </summary>
    /// <remarks>
    /// Short matches, the most frequent, are counted 8 bytes at a time inline; past 32 equal bytes the rest goes to the vectorised
    /// <see cref="MemoryExtensions.CommonPrefixLength{T}(ReadOnlySpan{T}, ReadOnlySpan{T})"/>.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Count(ReadOnlySpan<byte> input, int a, int b, int maxLength)
    {
        if ((uint)maxLength > (uint)input.Length || (uint)a > (uint)(input.Length - maxLength) || (uint)b > (uint)(input.Length - maxLength)) ThrowOutOfRange();
        ref byte start = ref MemoryMarshal.GetReference(input);
        int n = 0;
        // n + 8 <= maxLength: the 8 bytes read at a + n and b + n are inside the two ranges.
        while (n + 8 <= maxLength)
        {
            ulong difference = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref start, a + n))
                ^ Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref start, b + n));
            if (difference != 0)
            {
                // The first different byte is the lowest one in memory order.
                int zeros = BitConverter.IsLittleEndian ? BitOperations.TrailingZeroCount(difference) : BitOperations.LeadingZeroCount(difference);
                return n + (zeros >> 3);
            }
            n += 8;
            if (n == 32) return n + input.Slice(a + n, maxLength - n).CommonPrefixLength(input.Slice(b + n, maxLength - n));
        }
        while (n < maxLength && Unsafe.Add(ref start, a + n) == Unsafe.Add(ref start, b + n)) n++;
        return n;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowOutOfRange() =>
        throw new InvalidOperationException("Internal error: a match finder read outside of its input.");
}
