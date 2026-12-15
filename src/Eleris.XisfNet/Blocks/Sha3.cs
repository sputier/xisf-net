using System.Buffers.Binary;
using System.Numerics;

namespace Eleris.XisfNet.Blocks;

/// <summary>
/// SHA3-256 and SHA3-512 (FIPS 202), in managed code: used where the system has no SHA-3 (macOS, older Windows and OpenSSL), so that the
/// checksums of XISF can always be verified and written.
/// </summary>
internal sealed class Sha3
{
    private static readonly ulong[] RoundConstants =
    [
        0x0000000000000001UL, 0x0000000000008082UL, 0x800000000000808AUL, 0x8000000080008000UL,
        0x000000000000808BUL, 0x0000000080000001UL, 0x8000000080008081UL, 0x8000000000008009UL,
        0x000000000000008AUL, 0x0000000000000088UL, 0x0000000080008009UL, 0x000000008000000AUL,
        0x000000008000808BUL, 0x800000000000008BUL, 0x8000000000008089UL, 0x8000000000008003UL,
        0x8000000000008002UL, 0x8000000000000080UL, 0x000000000000800AUL, 0x800000008000000AUL,
        0x8000000080008081UL, 0x8000000000008080UL, 0x0000000080000001UL, 0x8000000080008008UL,
    ];

    // The rotation of lane (x, y), at index x + 5 y.
    private static readonly int[] Rotations =
    [
        0, 1, 62, 28, 27,
        36, 44, 6, 55, 20,
        3, 10, 43, 25, 39,
        41, 45, 15, 21, 8,
        18, 2, 61, 56, 14,
    ];

    private readonly ulong[] _state = new ulong[25];
    private readonly byte[] _block;
    private readonly int _rate;
    private readonly int _digestLength;
    private int _filled;

    /// <summary>Creates a hash of 256 or 512 bits.</summary>
    public Sha3(int bits)
    {
        if (bits is not (256 or 512)) throw new ArgumentOutOfRangeException(nameof(bits));
        _digestLength = bits / 8;
        _rate = 200 - 2 * _digestLength;
        _block = new byte[_rate];
    }

    public void Append(ReadOnlySpan<byte> data)
    {
        while (!data.IsEmpty)
        {
            int n = Math.Min(_rate - _filled, data.Length);
            data[..n].CopyTo(_block.AsSpan(_filled));
            _filled += n;
            data = data[n..];
            if (_filled == _rate)
            {
                Absorb();
                _filled = 0;
            }
        }
    }

    /// <summary>Returns the digest of everything appended, and starts again from an empty message.</summary>
    public byte[] GetHashAndReset()
    {
        _block.AsSpan(_filled).Clear();
        _block[_filled] ^= 0x06;
        _block[_rate - 1] ^= 0x80;
        Absorb();
        var digest = new byte[_digestLength];
        for (int i = 0; i < _digestLength / 8; i++)
            BinaryPrimitives.WriteUInt64LittleEndian(digest.AsSpan(i * 8), _state[i]);
        Array.Clear(_state);
        _filled = 0;
        return digest;
    }

    private void Absorb()
    {
        for (int i = 0; i < _rate / 8; i++)
            _state[i] ^= BinaryPrimitives.ReadUInt64LittleEndian(_block.AsSpan(i * 8));
        Permute(_state);
    }

    private static void Permute(ulong[] a)
    {
        Span<ulong> c = stackalloc ulong[5];
        Span<ulong> b = stackalloc ulong[25];
        for (int round = 0; round < 24; round++)
        {
            for (int x = 0; x < 5; x++)
                c[x] = a[x] ^ a[x + 5] ^ a[x + 10] ^ a[x + 15] ^ a[x + 20];
            for (int x = 0; x < 5; x++)
            {
                ulong d = c[(x + 4) % 5] ^ BitOperations.RotateLeft(c[(x + 1) % 5], 1);
                for (int y = 0; y < 25; y += 5)
                    a[x + y] ^= d;
            }
            for (int x = 0; x < 5; x++)
                for (int y = 0; y < 5; y++)
                    b[y + 5 * ((2 * x + 3 * y) % 5)] = BitOperations.RotateLeft(a[x + 5 * y], Rotations[x + 5 * y]);
            for (int y = 0; y < 25; y += 5)
                for (int x = 0; x < 5; x++)
                    a[x + y] = b[x + y] ^ (~b[(x + 1) % 5 + y] & b[(x + 2) % 5 + y]);
            a[0] ^= RoundConstants[round];
        }
    }
}
