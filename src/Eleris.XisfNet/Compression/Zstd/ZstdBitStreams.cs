using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Eleris.XisfNet.Compression;

/// <summary>
/// Reads a Zstandard bitstream backwards (RFC 8878, sections 3.1.1.3.2.1.2 and 4.2.2): the stream is a little-endian number whose
/// highest set bit is a final marker; the bits below the marker are read from the top down. Reading past the start of the stream is
/// allowed and yields zero bits: <see cref="IsOverflowed"/> then tells the caller, which decides whether that is an error.
/// </summary>
internal ref struct BackwardBitReader
{
    private readonly ReadOnlySpan<byte> _data;
    private long _position;   // the number of bits not read yet; negative once the reads went past the start of the stream

    /// <summary>Opens a stream and skips its padding and final marker.</summary>
    /// <param name="data">The whole stream, its last byte holding the final marker.</param>
    /// <param name="what">The name of the stream, for the error messages.</param>
    public BackwardBitReader(ReadOnlySpan<byte> data, string what)
    {
        if (data.IsEmpty) throw ZstdErrors.Corrupt($"the {what} bitstream is empty.");
        byte last = data[^1];
        if (last == 0) throw ZstdErrors.Corrupt($"the last byte of the {what} bitstream is zero: it has no final bit marker.");
        _data = data;
        _position = 8L * (data.Length - 1) + BitOperations.Log2(last);
    }

    /// <summary>The bits not read yet (negative after reading past the start of the stream).</summary>
    public readonly long BitsRemaining => _position;

    /// <summary>Whether more bits were read than the stream holds.</summary>
    public readonly bool IsOverflowed => _position < 0;

    /// <summary>Reads <paramref name="count"/> bits (0 to 32) as a little-endian number.</summary>
    public uint ReadBits(int count)
    {
        if (count == 0) return 0;
        long start = _position - count;
        uint value = Extract(start, count);
        _position = start;
        return value;
    }

    /// <summary>The next <paramref name="count"/> bits (1 to 32), without consuming them.</summary>
    public readonly uint PeekBits(int count) => Extract(_position - count, count);

    /// <summary>Consumes <paramref name="count"/> bits.</summary>
    public void Skip(int count) => _position -= count;

    /// <summary>Bits <c>[start, start + count)</c> of the stream; the bits below bit 0 are zero.</summary>
    private readonly uint Extract(long start, int count)
    {
        ulong mask = (1UL << count) - 1;
        if (start >= 0) return (uint)((Load((int)(start >> 3)) >> (int)(start & 7)) & mask);
        long end = start + count;
        if (end <= 0) return 0;
        ulong low = Load(0) & ((1UL << (int)end) - 1);
        return (uint)((low << (int)-start) & mask);
    }

    /// <summary>Eight bytes from <paramref name="index"/>, little-endian, the bytes past the end of the stream being zero.</summary>
    private readonly ulong Load(int index)
    {
        // 0 <= index and index + 8 <= length (signed comparisons: a stream shorter than 8 bytes never takes this path).
        if (index >= 0 && index <= _data.Length - 8)
        {
            ulong word = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref MemoryMarshal.GetReference(_data), index));
            return BitConverter.IsLittleEndian ? word : BinaryPrimitives.ReverseEndianness(word);
        }
        ulong value = 0;
        for (int i = _data.Length - 1; i >= index; i--) value = (value << 8) | _data[i];
        return value;
    }
}

/// <summary>
/// Writes a bitstream forwards, least significant bits first, the way Zstandard encoders do; <see cref="Close"/> adds the final bit
/// marker that <see cref="BackwardBitReader"/> looks for.
/// </summary>
internal ref struct ForwardBitWriter
{
    private readonly Span<byte> _destination;
    private int _offset;
    private ulong _accumulator;
    private int _bits;

    /// <summary>Starts writing at the beginning of <paramref name="destination"/>.</summary>
    public ForwardBitWriter(Span<byte> destination)
    {
        _destination = destination;
    }

    /// <summary>Appends the low <paramref name="count"/> bits (0 to 32) of <paramref name="value"/>.</summary>
    public void AddBits(ulong value, int count)
    {
        _accumulator |= (value & ((1UL << count) - 1)) << _bits;
        _bits += count;
        if (_bits >= 32)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(_destination[_offset..], (uint)_accumulator);
            _offset += 4;
            _accumulator >>= 32;
            _bits -= 32;
        }
    }

    /// <summary>Appends the final bit marker, pads the last byte with zeros and returns the size of the stream in bytes.</summary>
    public int Close()
    {
        AddBits(1, 1);
        return FlushPadded();
    }

    /// <summary>Pads the last byte with zeros, without a final marker, and returns the size written in bytes.</summary>
    public int FlushPadded()
    {
        while (_bits > 0)
        {
            _destination[_offset++] = (byte)_accumulator;
            _accumulator >>= 8;
            _bits -= 8;
        }

        return _offset;
    }
}
