using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// The copies of the LZ77 decoders (LZ4 and Zstandard): literals and matches. When the buffers have room past the end of a copy, it is
/// done in whole 16-byte or 8-byte chunks ("wild" copies) that may write a few bytes past its end; those bytes are always ahead of the
/// write position of the decoder, which overwrites them with what comes next, and never outside the destination buffer.
/// </summary>
/// <remarks>
/// Every method checks its own preconditions before touching memory: a wrong argument is a bug of the caller, reported with an
/// exception, never an access out of bounds. The decoders check the untrusted values (lengths, offsets) themselves, with messages that
/// tell what is wrong with the data; these checks only guard the unsafe code.
/// </remarks>
internal static class LzCopy
{
    /// <summary>
    /// Copies <paramref name="length"/> literals from <paramref name="source"/> at <paramref name="sourcePosition"/> to
    /// <paramref name="destination"/> at <paramref name="destinationPosition"/>. The bytes of <paramref name="destination"/> after the
    /// copied ones may be overwritten (with bytes of the source).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Literals(ReadOnlySpan<byte> source, int sourcePosition, Span<byte> destination, int destinationPosition, int length)
    {
        if ((uint)sourcePosition > (uint)source.Length || (uint)length > (uint)(source.Length - sourcePosition)
            || (uint)destinationPosition > (uint)destination.Length || (uint)length > (uint)(destination.Length - destinationPosition))
            ThrowOutOfRange();
        // 16 bytes are readable and writable from both positions (the checks just above), and length <= 16: one chunk covers the copy.
        if (length <= 16 && source.Length - sourcePosition >= 16 && destination.Length - destinationPosition >= 16)
        {
            Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), (nuint)sourcePosition)
                .StoreUnsafe(ref MemoryMarshal.GetReference(destination), (nuint)destinationPosition);
            return;
        }
        source.Slice(sourcePosition, length).CopyTo(destination[destinationPosition..]);
    }

    /// <summary>
    /// Copies the <paramref name="length"/> bytes that start <paramref name="offset"/> bytes before <paramref name="position"/> to
    /// <paramref name="position"/>, byte after byte as LZ77 defines it: when the offset is shorter than the length, the copy repeats the
    /// last <paramref name="offset"/> bytes. The bytes of <paramref name="buffer"/> after the copied ones may be overwritten.
    /// </summary>
    /// <param name="buffer">The output of the decoder.</param>
    /// <param name="position">The write position; the bytes before it are the output so far.</param>
    /// <param name="offset">The distance back to the match, 1 to <paramref name="position"/>.</param>
    /// <param name="length">The length of the match; <c>position + length</c> must not exceed the buffer.</param>
    public static void Match(Span<byte> buffer, int position, int offset, int length)
    {
        if ((uint)position > (uint)buffer.Length || offset < 1 || offset > position || (uint)length > (uint)(buffer.Length - position))
            ThrowOutOfRange();
        // A long match that does not overlap its source: one memory copy, faster than chunks of 16 bytes.
        if (length >= 64 && offset >= length)
        {
            buffer.Slice(position - offset, length).CopyTo(buffer[position..]);
            return;
        }

        int room = buffer.Length - position;
        ref byte to = ref Unsafe.Add(ref MemoryMarshal.GetReference(buffer), position);
        ref byte from = ref Unsafe.Subtract(ref to, offset);

        // Chunks of 16 bytes: chunk i reads [from + 16i, from + 16i + 16), which ends at or before to + 16i since offset >= 16, so it
        // only reads bytes that are final: either before the match or written by an earlier chunk. The last chunk ends before
        // to + length + 15 <= to + room, inside the buffer.
        if (offset >= 16 && room - length >= 15)
        {
            for (int i = 0; i < length; i += 16)
                Vector128.LoadUnsafe(ref Unsafe.Add(ref from, i)).StoreUnsafe(ref Unsafe.Add(ref to, i));
            return;
        }

        // The same with chunks of 8 bytes, for offsets of 8 to 15.
        if (offset >= 8 && room - length >= 7)
        {
            for (int i = 0; i < length; i += 8)
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref to, i), Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref from, i)));
            return;
        }

        CopyMatchChecked(buffer, position, offset, length);
    }

    /// <summary>The match copy without any byte past the match: whole periods with span copies.</summary>
    internal static void CopyMatchChecked(Span<byte> buffer, int position, int offset, int length)
    {
        int from = position - offset;
        if (offset >= length)
        {
            buffer.Slice(from, length).CopyTo(buffer[position..]);
            return;
        }
        if (offset == 1)
        {
            buffer.Slice(position, length).Fill(buffer[from]);
            return;
        }
        // The match repeats its first `offset` bytes: copy ever larger whole periods, which never overlap their destination.
        int done = 0;
        while (done < length)
        {
            int chunk = Math.Min(length - done, offset + done);
            buffer.Slice(from, chunk).CopyTo(buffer[(position + done)..]);
            done += chunk;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowOutOfRange() =>
        throw new InvalidOperationException("Internal error: an LZ copy was asked outside of its buffers.");
}
