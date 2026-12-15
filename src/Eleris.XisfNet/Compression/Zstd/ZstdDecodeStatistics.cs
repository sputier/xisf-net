namespace Eleris.XisfNet.Compression;

/// <summary>The parts of the Zstandard format met while decoding, counted by <see cref="ZstdDecodeStatistics"/>.</summary>
internal enum ZstdFeature
{
    /// <summary>A Zstandard frame.</summary>
    Frame,
    /// <summary>A skippable frame.</summary>
    SkippableFrame,
    /// <summary>A frame header without Frame_Content_Size.</summary>
    UnknownContentSize,
    /// <summary>A frame header with the Single_Segment_Flag.</summary>
    SingleSegment,
    /// <summary>A content checksum, verified.</summary>
    Checksum,
    /// <summary>A Raw_Block.</summary>
    RawBlock,
    /// <summary>An RLE_Block.</summary>
    RleBlock,
    /// <summary>A Compressed_Block.</summary>
    CompressedBlock,
    /// <summary>A Raw_Literals_Block.</summary>
    RawLiterals,
    /// <summary>An RLE_Literals_Block.</summary>
    RleLiterals,
    /// <summary>A Compressed_Literals_Block.</summary>
    CompressedLiterals,
    /// <summary>A Treeless_Literals_Block.</summary>
    TreelessLiterals,
    /// <summary>Huffman literals in a single stream.</summary>
    OneStream,
    /// <summary>Huffman literals in four streams.</summary>
    FourStreams,
    /// <summary>Huffman weights written directly, 4 bits each.</summary>
    DirectHuffmanWeights,
    /// <summary>Huffman weights compressed with FSE.</summary>
    FseHuffmanWeights,
    /// <summary>A sequences section without sequences.</summary>
    NoSequences,
    /// <summary>A sequences section whose count takes 3 bytes (0x7F00 sequences or more).</summary>
    LargeSequenceCount,
    /// <summary>A sequence table in Predefined_Mode.</summary>
    PredefinedTable,
    /// <summary>A sequence table in RLE_Mode.</summary>
    RleTable,
    /// <summary>A sequence table in FSE_Compressed_Mode.</summary>
    FseTable,
    /// <summary>A sequence table in Repeat_Mode.</summary>
    RepeatTable,
    /// <summary>A sequence that uses a repeat offset.</summary>
    RepeatOffset,
}

/// <summary>Counts the parts of the format the decoder met, so that tests can check what a set of frames exercises.</summary>
internal sealed class ZstdDecodeStatistics
{
    private readonly long[] _counts = new long[Enum.GetValues<ZstdFeature>().Length];

    /// <summary>Counts one more <paramref name="feature"/>.</summary>
    public void Count(ZstdFeature feature) => _counts[(int)feature]++;

    /// <summary>How many times <paramref name="feature"/> was met.</summary>
    public long this[ZstdFeature feature] => _counts[(int)feature];
}
