using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// The byte shuffling filter of the <c>+sh</c> XISF codecs. Shuffling regroups the bytes of the items of a block by significance:
/// all the first bytes of the items come first, then all the second bytes, and so on, which makes numeric data easier to compress.
/// When the block length is not a multiple of the item size, the trailing bytes that do not make a whole item are copied as they are.
/// </summary>
/// <remarks>
/// Items of 2, 4 and 8 bytes (the sample formats of images) go through a vectorised path when the processor has a byte shuffle
/// instruction (SSSE3, or AdvSimd on 64-bit Arm); other sizes go through a scalar path that works on tiles of items small enough to
/// stay in the first-level cache. <see cref="ShuffleScalar"/> and <see cref="UnshuffleScalar"/> are the reference implementations
/// the tests compare the fast paths with.
/// </remarks>
internal static class ByteShuffling
{
    /// <summary>The number of items of a tile of the generic path: a tile of the source stays in the first-level cache.</summary>
    private const int TileItems = 2048;

    /// <summary>Whether <see cref="Vector128.Shuffle(Vector128{byte}, Vector128{byte})"/> maps to one instruction.</summary>
    internal static bool IsVectorized => Ssse3.IsSupported || AdvSimd.Arm64.IsSupported;

    /// <summary>Shuffles the bytes of a block.</summary>
    /// <param name="source">The block to shuffle.</param>
    /// <param name="destination">Receives the shuffled block; it must be exactly as long as <paramref name="source"/> and must not overlap it.</param>
    /// <param name="itemSize">The size in bytes of one item (1, 2, 4, 8, 16, or any positive value).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="itemSize"/> is not positive.</exception>
    /// <exception cref="ArgumentException">The lengths differ or the spans overlap.</exception>
    public static void Shuffle(ReadOnlySpan<byte> source, Span<byte> destination, int itemSize)
    {
        Validate(source, destination, itemSize);
        int count = source.Length / itemSize;
        // No whole item, or items of one byte: nothing to regroup. This also bounds the work when an untrusted item size is huge.
        if (count == 0 || itemSize == 1)
        {
            source.CopyTo(destination);
            return;
        }
        int done = IsVectorized
            ? itemSize switch
            {
                2 => Shuffle2(source, destination, count),
                4 => Shuffle4(source, destination, count),
                8 => Shuffle8(source, destination, count),
                _ => 0,
            }
            : 0;
        ShuffleTiles(source, destination, itemSize, count, done);
        int shuffled = count * itemSize;
        source[shuffled..].CopyTo(destination[shuffled..]);
    }

    /// <summary>Restores the bytes of a block shuffled by <see cref="Shuffle"/>.</summary>
    /// <param name="source">The shuffled block.</param>
    /// <param name="destination">Receives the original block; it must be exactly as long as <paramref name="source"/> and must not overlap it.</param>
    /// <param name="itemSize">The size in bytes of one item, the same as when shuffling.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="itemSize"/> is not positive.</exception>
    /// <exception cref="ArgumentException">The lengths differ or the spans overlap.</exception>
    public static void Unshuffle(ReadOnlySpan<byte> source, Span<byte> destination, int itemSize)
    {
        Validate(source, destination, itemSize);
        int count = source.Length / itemSize;
        if (count == 0 || itemSize == 1)
        {
            source.CopyTo(destination);
            return;
        }
        int done = IsVectorized
            ? itemSize switch
            {
                2 => Unshuffle2(source, destination, count),
                4 => Unshuffle4(source, destination, count),
                8 => Unshuffle8(source, destination, count),
                _ => 0,
            }
            : 0;
        UnshuffleTiles(source, destination, itemSize, count, done);
        int shuffled = count * itemSize;
        source[shuffled..].CopyTo(destination[shuffled..]);
    }

    /// <summary>The reference implementation of <see cref="Shuffle"/>: one byte at a time, plane after plane.</summary>
    internal static void ShuffleScalar(ReadOnlySpan<byte> source, Span<byte> destination, int itemSize)
    {
        Validate(source, destination, itemSize);
        int count = source.Length / itemSize;
        if (count == 0)
        {
            source.CopyTo(destination);
            return;
        }
        for (int plane = 0; plane < itemSize; plane++)
        {
            var target = destination.Slice(plane * count, count);
            for (int i = 0; i < count; i++) target[i] = source[i * itemSize + plane];
        }
        int shuffled = count * itemSize;
        source[shuffled..].CopyTo(destination[shuffled..]);
    }

    /// <summary>The reference implementation of <see cref="Unshuffle"/>: one byte at a time, plane after plane.</summary>
    internal static void UnshuffleScalar(ReadOnlySpan<byte> source, Span<byte> destination, int itemSize)
    {
        Validate(source, destination, itemSize);
        int count = source.Length / itemSize;
        if (count == 0)
        {
            source.CopyTo(destination);
            return;
        }
        for (int plane = 0; plane < itemSize; plane++)
        {
            var bytes = source.Slice(plane * count, count);
            for (int i = 0; i < count; i++) destination[i * itemSize + plane] = bytes[i];
        }
        int shuffled = count * itemSize;
        source[shuffled..].CopyTo(destination[shuffled..]);
    }

    /// <summary>
    /// Shuffles the items <c>[first, count)</c>, a tile of <see cref="TileItems"/> items at a time: every plane of the tile reads the
    /// same few kilobytes of the source, which stay in the cache, instead of streaming the whole block once per plane.
    /// </summary>
    private static void ShuffleTiles(ReadOnlySpan<byte> source, Span<byte> destination, int itemSize, int count, int first)
    {
        for (int start = first; start < count; start += TileItems)
        {
            int items = Math.Min(TileItems, count - start);
            var tile = source.Slice(start * itemSize, items * itemSize);
            for (int plane = 0; plane < itemSize; plane++)
            {
                var target = destination.Slice(plane * count + start, items);
                for (int i = 0, j = plane; i < target.Length; i++, j += itemSize) target[i] = tile[j];
            }
        }
    }

    /// <summary>Restores the items <c>[first, count)</c>, a tile at a time (see <see cref="ShuffleTiles"/>).</summary>
    private static void UnshuffleTiles(ReadOnlySpan<byte> source, Span<byte> destination, int itemSize, int count, int first)
    {
        for (int start = first; start < count; start += TileItems)
        {
            int items = Math.Min(TileItems, count - start);
            var tile = destination.Slice(start * itemSize, items * itemSize);
            for (int plane = 0; plane < itemSize; plane++)
            {
                var bytes = source.Slice(plane * count + start, items);
                for (int i = 0, j = plane; i < bytes.Length; i++, j += itemSize) tile[j] = bytes[i];
            }
        }
    }

    // The vectorised paths work on 16 bytes of items at a time: 16 / itemSize items, whose bytes one byte shuffle regroups by plane
    // (or puts back in place). They return the number of items done; the caller finishes the rest with the generic path.
    //
    // Bounds, for all six: the loop runs while i + k <= count, k = 16 / itemSize being the items of one vector. The items i to i + k - 1
    // are the bytes [i * itemSize, i * itemSize + 16) of the items region, inside the block since (i + k) * itemSize <= count * itemSize
    // <= length. Plane p holds bytes [p * count, (p + 1) * count): its bytes i to i + k - 1 are inside it since i + k <= count. Both
    // spans are at least count * itemSize long (checked by Validate), so every access is in bounds.

    private static int Shuffle2(ReadOnlySpan<byte> source, Span<byte> destination, int count)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        var mask = Vector128.Create((byte)0, 2, 4, 6, 8, 10, 12, 14, 1, 3, 5, 7, 9, 11, 13, 15);
        int i = 0;
        for (; i + 8 <= count; i += 8)
        {
            var planes = Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)(2 * i)), mask).AsUInt64();
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, i), planes.GetElement(0));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, count + i), planes.GetElement(1));
        }
        return i;
    }

    private static int Unshuffle2(ReadOnlySpan<byte> source, Span<byte> destination, int count)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        var mask = Vector128.Create((byte)0, 8, 1, 9, 2, 10, 3, 11, 4, 12, 5, 13, 6, 14, 7, 15);
        int i = 0;
        for (; i + 8 <= count; i += 8)
        {
            var planes = Vector128.Create(
                Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref src, i)),
                Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref src, count + i)));
            Vector128.Shuffle(planes.AsByte(), mask).StoreUnsafe(ref dst, (nuint)(2 * i));
        }
        return i;
    }

    private static int Shuffle4(ReadOnlySpan<byte> source, Span<byte> destination, int count)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        // A 4 x 4 transposition of bytes: it is its own inverse, Unshuffle4 uses the same mask.
        var mask = Vector128.Create((byte)0, 4, 8, 12, 1, 5, 9, 13, 2, 6, 10, 14, 3, 7, 11, 15);
        int i = 0;
        for (; i + 4 <= count; i += 4)
        {
            var planes = Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)(4 * i)), mask).AsUInt32();
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, i), planes.GetElement(0));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, count + i), planes.GetElement(1));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 2 * count + i), planes.GetElement(2));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 3 * count + i), planes.GetElement(3));
        }
        return i;
    }

    private static int Unshuffle4(ReadOnlySpan<byte> source, Span<byte> destination, int count)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        var mask = Vector128.Create((byte)0, 4, 8, 12, 1, 5, 9, 13, 2, 6, 10, 14, 3, 7, 11, 15);
        int i = 0;
        for (; i + 4 <= count; i += 4)
        {
            var planes = Vector128.Create(
                Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref src, i)),
                Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref src, count + i)),
                Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref src, 2 * count + i)),
                Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref src, 3 * count + i)));
            Vector128.Shuffle(planes.AsByte(), mask).StoreUnsafe(ref dst, (nuint)(4 * i));
        }
        return i;
    }

    private static int Shuffle8(ReadOnlySpan<byte> source, Span<byte> destination, int count)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        // Within a vector of two items, regroup the bytes by plane: 16-bit lane p holds byte p of both items.
        var mask = Vector128.Create((byte)0, 8, 1, 9, 2, 10, 3, 11, 4, 12, 5, 13, 6, 14, 7, 15);
        int i = 0;
        if (Sse2.IsSupported)
        {
            // Eight items (four vectors) at a time: transposing the 16-bit lanes of the four vectors gives 8 bytes of each plane.
            // The bounds of the comment above hold with k = 8: i + 8 <= count.
            for (; i + 8 <= count; i += 8)
            {
                var s0 = Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)(8 * i)), mask).AsUInt16();
                var s1 = Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)(8 * i + 16)), mask).AsUInt16();
                var s2 = Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)(8 * i + 32)), mask).AsUInt16();
                var s3 = Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)(8 * i + 48)), mask).AsUInt16();
                var a = Sse2.UnpackLow(s0, s1).AsUInt32();
                var b = Sse2.UnpackHigh(s0, s1).AsUInt32();
                var c = Sse2.UnpackLow(s2, s3).AsUInt32();
                var d = Sse2.UnpackHigh(s2, s3).AsUInt32();
                var planes01 = Sse2.UnpackLow(a, c).AsUInt64();
                var planes23 = Sse2.UnpackHigh(a, c).AsUInt64();
                var planes45 = Sse2.UnpackLow(b, d).AsUInt64();
                var planes67 = Sse2.UnpackHigh(b, d).AsUInt64();
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, i), planes01.GetElement(0));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, count + i), planes01.GetElement(1));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 2 * count + i), planes23.GetElement(0));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 3 * count + i), planes23.GetElement(1));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 4 * count + i), planes45.GetElement(0));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 5 * count + i), planes45.GetElement(1));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 6 * count + i), planes67.GetElement(0));
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 7 * count + i), planes67.GetElement(1));
            }
        }
        for (; i + 2 <= count; i += 2)
        {
            var planes = Vector128.Shuffle(Vector128.LoadUnsafe(ref src, (nuint)(8 * i)), mask).AsUInt16();
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, i), planes.GetElement(0));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, count + i), planes.GetElement(1));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 2 * count + i), planes.GetElement(2));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 3 * count + i), planes.GetElement(3));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 4 * count + i), planes.GetElement(4));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 5 * count + i), planes.GetElement(5));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 6 * count + i), planes.GetElement(6));
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref dst, 7 * count + i), planes.GetElement(7));
        }
        return i;
    }

    private static int Unshuffle8(ReadOnlySpan<byte> source, Span<byte> destination, int count)
    {
        ref byte src = ref MemoryMarshal.GetReference(source);
        ref byte dst = ref MemoryMarshal.GetReference(destination);
        // The inverse of the mask of Shuffle8: 16-bit lane p (byte p of two items) back to the bytes of the two items.
        var mask = Vector128.Create((byte)0, 2, 4, 6, 8, 10, 12, 14, 1, 3, 5, 7, 9, 11, 13, 15);
        int i = 0;
        if (Sse2.IsSupported)
        {
            // Eight items at a time: 8 bytes of each plane (rows r0 to r7 of four 16-bit lanes), transposed back into four vectors
            // of two items. The bounds of the comment above hold with k = 8.
            for (; i + 8 <= count; i += 8)
            {
                var a = Vector128.Create(Read64(ref src, i), Read64(ref src, count + i)).AsUInt16();
                var b = Vector128.Create(Read64(ref src, 2 * count + i), Read64(ref src, 3 * count + i)).AsUInt16();
                var c = Vector128.Create(Read64(ref src, 4 * count + i), Read64(ref src, 5 * count + i)).AsUInt16();
                var d = Vector128.Create(Read64(ref src, 6 * count + i), Read64(ref src, 7 * count + i)).AsUInt16();
                var t0 = Sse2.UnpackLow(a, b);
                var t1 = Sse2.UnpackHigh(a, b);
                var t2 = Sse2.UnpackLow(c, d);
                var t3 = Sse2.UnpackHigh(c, d);
                var u0 = Sse2.UnpackLow(t0, t1).AsUInt64();
                var u1 = Sse2.UnpackHigh(t0, t1).AsUInt64();
                var w0 = Sse2.UnpackLow(t2, t3).AsUInt64();
                var w1 = Sse2.UnpackHigh(t2, t3).AsUInt64();
                Vector128.Shuffle(Sse2.UnpackLow(u0, w0).AsByte(), mask).StoreUnsafe(ref dst, (nuint)(8 * i));
                Vector128.Shuffle(Sse2.UnpackHigh(u0, w0).AsByte(), mask).StoreUnsafe(ref dst, (nuint)(8 * i + 16));
                Vector128.Shuffle(Sse2.UnpackLow(u1, w1).AsByte(), mask).StoreUnsafe(ref dst, (nuint)(8 * i + 32));
                Vector128.Shuffle(Sse2.UnpackHigh(u1, w1).AsByte(), mask).StoreUnsafe(ref dst, (nuint)(8 * i + 48));
            }
        }
        for (; i + 2 <= count; i += 2)
        {
            var planes = Vector128.Create(
                Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref src, i)),
                Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref src, count + i)),
                Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref src, 2 * count + i)),
                Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref src, 3 * count + i)),
                Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref src, 4 * count + i)),
                Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref src, 5 * count + i)),
                Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref src, 6 * count + i)),
                Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref src, 7 * count + i)));
            Vector128.Shuffle(planes.AsByte(), mask).StoreUnsafe(ref dst, (nuint)(8 * i));
        }
        return i;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Read64(ref byte start, int offset) => Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref start, offset));

    private static void Validate(ReadOnlySpan<byte> source, Span<byte> destination, int itemSize)
    {
        if (itemSize < 1) throw new ArgumentOutOfRangeException(nameof(itemSize), itemSize, "The item size must be positive.");
        if (destination.Length != source.Length)
            throw new ArgumentException($"The destination must be as long as the source ({source.Length} bytes), not {destination.Length}.", nameof(destination));
        if (source.Overlaps(destination)) throw new ArgumentException("The source and the destination must not overlap.", nameof(destination));
    }
}
