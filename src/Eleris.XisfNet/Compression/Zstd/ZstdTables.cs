using System.Numerics;

namespace Eleris.XisfNet.Compression;

/// <summary>The constants and fixed tables of the Zstandard format (RFC 8878), shared by the decoder and the encoder.</summary>
internal static class ZstdTables
{
    /// <summary>The magic number of a Zstandard frame (little-endian, section 3.1.1).</summary>
    public const uint FrameMagic = 0xFD2FB528;

    /// <summary>The magic numbers of skippable frames are <c>0x184D2A50</c> to <c>0x184D2A5F</c> (section 3.1.2).</summary>
    public const uint SkippableMagicBase = 0x184D2A50;

    /// <summary>The largest block, compressed or not (128 KiB, section 3.1.1.2.4).</summary>
    public const int MaxBlockSize = 128 * 1024;

    /// <summary>The largest offset code the decoder accepts (the reference decoder's limit, section 3.1.1.3.2.1.1).</summary>
    public const int MaxOffsetCode = 31;

    /// <summary>The largest literals length code.</summary>
    public const int MaxLiteralsLengthCode = 35;

    /// <summary>The largest match length code.</summary>
    public const int MaxMatchLengthCode = 52;

    /// <summary>The largest accuracy log of a literals length or match length table.</summary>
    public const int MaxLengthAccuracyLog = 9;

    /// <summary>The largest accuracy log of an offset table.</summary>
    public const int MaxOffsetAccuracyLog = 8;

    /// <summary>The largest accuracy log of the FSE table that compresses Huffman weights (section 4.2.1.2).</summary>
    public const int MaxHuffmanWeightAccuracyLog = 6;

    /// <summary>The longest Huffman prefix code (section 4.2.1).</summary>
    public const int MaxHuffmanBits = 11;

    /// <summary>The shortest match the format can express.</summary>
    public const int MinMatchLength = 3;

    /// <summary>Baselines of the literals length codes (table 16).</summary>
    public static readonly int[] LiteralsLengthBaseline =
    [
        0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
        16, 18, 20, 22, 24, 28, 32, 40, 48, 64, 128, 256, 512, 1024, 2048, 4096,
        8192, 16384, 32768, 65536,
    ];

    /// <summary>Additional bits of the literals length codes (table 16).</summary>
    public static readonly byte[] LiteralsLengthBits =
    [
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        1, 1, 1, 1, 2, 2, 3, 3, 4, 6, 7, 8, 9, 10, 11, 12,
        13, 14, 15, 16,
    ];

    /// <summary>Baselines of the match length codes (table 17).</summary>
    public static readonly int[] MatchLengthBaseline =
    [
        3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18,
        19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34,
        35, 37, 39, 41, 43, 47, 51, 59, 67, 83, 99, 131, 259, 515, 1027, 2051,
        4099, 8195, 16387, 32771, 65539,
    ];

    /// <summary>Additional bits of the match length codes (table 17).</summary>
    public static readonly byte[] MatchLengthBits =
    [
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        1, 1, 1, 1, 2, 2, 3, 3, 4, 4, 5, 7, 8, 9, 10, 11,
        12, 13, 14, 15, 16,
    ];

    /// <summary>The predefined literals length distribution (section 3.1.1.3.2.2.1), accuracy log 6.</summary>
    public static readonly short[] PredefinedLiteralsLength =
    [
        4, 3, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 1, 1, 1,
        2, 2, 2, 2, 2, 2, 2, 2, 2, 3, 2, 1, 1, 1, 1, 1,
        -1, -1, -1, -1,
    ];

    /// <summary>The accuracy log of <see cref="PredefinedLiteralsLength"/>.</summary>
    public const int PredefinedLiteralsLengthLog = 6;

    /// <summary>The predefined match length distribution (section 3.1.1.3.2.2.2), accuracy log 6.</summary>
    public static readonly short[] PredefinedMatchLength =
    [
        1, 4, 3, 2, 2, 2, 2, 2, 2, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, -1, -1,
        -1, -1, -1, -1, -1,
    ];

    /// <summary>The accuracy log of <see cref="PredefinedMatchLength"/>.</summary>
    public const int PredefinedMatchLengthLog = 6;

    /// <summary>The predefined offset code distribution (section 3.1.1.3.2.2.3), accuracy log 5, codes 0 to 28.</summary>
    public static readonly short[] PredefinedOffset =
    [
        1, 1, 1, 1, 1, 1, 2, 2, 2, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, -1, -1, -1, -1, -1,
    ];

    /// <summary>The accuracy log of <see cref="PredefinedOffset"/>.</summary>
    public const int PredefinedOffsetLog = 5;

    /// <summary>The literals length code of a literals length (0 to 131071).</summary>
    public static int LiteralsLengthCode(int literalsLength)
    {
        if (literalsLength < 16) return literalsLength;
        if (literalsLength >= 64) return BitOperations.Log2((uint)literalsLength) + 19;
        int code = 16;
        while (code < 24 && LiteralsLengthBaseline[code + 1] <= literalsLength) code++;
        return code;
    }

    /// <summary>The match length code of a match length (3 to 131074).</summary>
    public static int MatchLengthCode(int matchLength)
    {
        int value = matchLength - MinMatchLength;
        if (value < 32) return value;
        if (value >= 128) return BitOperations.Log2((uint)value) + 36;
        int code = 32;
        while (code < 42 && MatchLengthBaseline[code + 1] <= matchLength) code++;
        return code;
    }
}
