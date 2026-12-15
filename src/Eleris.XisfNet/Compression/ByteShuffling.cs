namespace Eleris.XisfNet.Compression;

/// <summary>
/// The byte shuffling filter of the <c>+sh</c> XISF codecs. Shuffling regroups the bytes of the items of a block by significance:
/// all the first bytes of the items come first, then all the second bytes, and so on, which makes numeric data easier to compress.
/// When the block length is not a multiple of the item size, the trailing bytes that do not make a whole item are copied as they are.
/// </summary>
internal static class ByteShuffling
{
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
        // No whole item: nothing to regroup. This also bounds the work when an untrusted item size is huge.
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
        // No whole item: nothing to regroup. This also bounds the work when an untrusted item size is huge.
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

    private static void Validate(ReadOnlySpan<byte> source, Span<byte> destination, int itemSize)
    {
        if (itemSize < 1) throw new ArgumentOutOfRangeException(nameof(itemSize), itemSize, "The item size must be positive.");
        if (destination.Length != source.Length)
            throw new ArgumentException($"The destination must be as long as the source ({source.Length} bytes), not {destination.Length}.", nameof(destination));
        if (source.Overlaps(destination)) throw new ArgumentException("The source and the destination must not overlap.", nameof(destination));
    }
}
