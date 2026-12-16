namespace Eleris.XisfNet.Tests.Compression;

/// <summary>The reference implementations of the byte shuffling, one byte at a time, that the fast paths of the library are compared with.</summary>
internal static class ReferenceShuffling
{
    /// <summary>Plane after plane: the first bytes of all the items, then the second ones, and so on; the trailing bytes are copied.</summary>
    public static void Shuffle(ReadOnlySpan<byte> source, Span<byte> destination, int itemSize)
    {
        int count = source.Length / itemSize;
        for (int plane = 0; plane < itemSize; plane++)
            for (int i = 0; i < count; i++) destination[plane * count + i] = source[i * itemSize + plane];
        source[(count * itemSize)..].CopyTo(destination[(count * itemSize)..]);
    }

    /// <summary>The opposite of <see cref="Shuffle"/>.</summary>
    public static void Unshuffle(ReadOnlySpan<byte> source, Span<byte> destination, int itemSize)
    {
        int count = source.Length / itemSize;
        for (int plane = 0; plane < itemSize; plane++)
            for (int i = 0; i < count; i++) destination[i * itemSize + plane] = source[plane * count + i];
        source[(count * itemSize)..].CopyTo(destination[(count * itemSize)..]);
    }
}
