using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace Eleris.XisfNet.Blocks;

/// <summary>
/// The xoshiro256** generator of Blackman and Vigna, which section 9.4 recommends for the unique identifiers of the elements of a block
/// index. Each save seeds a new one from the cryptographic generator of the system, so that two files never share a sequence of ids.
/// The ids are not secrets: a header names them in clear.
/// </summary>
internal sealed class Xoshiro256StarStar
{
    private ulong _s0, _s1, _s2, _s3;

    /// <summary>A generator seeded from the cryptographic generator of the system.</summary>
    public Xoshiro256StarStar()
    {
        Span<byte> seed = stackalloc byte[32];
        do
        {
            RandomNumberGenerator.Fill(seed);
            _s0 = BinaryPrimitives.ReadUInt64LittleEndian(seed);
            _s1 = BinaryPrimitives.ReadUInt64LittleEndian(seed[8..]);
            _s2 = BinaryPrimitives.ReadUInt64LittleEndian(seed[16..]);
            _s3 = BinaryPrimitives.ReadUInt64LittleEndian(seed[24..]);
        }
        while ((_s0 | _s1 | _s2 | _s3) == 0); // The state must not be all zeros.
    }

    /// <summary>A generator of a given state, which must not be all zeros (for tests against the reference implementation).</summary>
    internal Xoshiro256StarStar(ulong s0, ulong s1, ulong s2, ulong s3)
    {
        if ((s0 | s1 | s2 | s3) == 0) throw new ArgumentException("The state of xoshiro256** cannot be all zeros.");
        (_s0, _s1, _s2, _s3) = (s0, s1, s2, s3);
    }

    /// <summary>The next 64-bit number.</summary>
    public ulong Next()
    {
        ulong result = BitOperations.RotateLeft(_s1 * 5, 7) * 9;
        ulong t = _s1 << 17;
        _s2 ^= _s0;
        _s3 ^= _s1;
        _s1 ^= _s2;
        _s0 ^= _s3;
        _s2 ^= t;
        _s3 = BitOperations.RotateLeft(_s3, 45);
        return result;
    }
}
