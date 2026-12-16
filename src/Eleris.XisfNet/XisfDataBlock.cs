namespace Eleris.XisfNet;

/// <summary>Where the bytes of a data block are stored.</summary>
public enum XisfBlockLocation
{
    /// <summary>In the text of the element, encoded in base64 or hexadecimal (<c>location="inline:base64"</c>).</summary>
    Inline,

    /// <summary>In a <c>Data</c> child element, encoded in base64 or hexadecimal (<c>location="embedded"</c>).</summary>
    Embedded,

    /// <summary>After the XML header of a monolithic file, at a position and with a size (<c>location="attachment:position:size"</c>).</summary>
    Attachment,

    /// <summary>
    /// In an external resource given by a URL (<c>location="url(...)"</c>), part of a distributed unit. It is fetched only through
    /// <see cref="XisfReadOptions.UrlResolver"/>.
    /// </summary>
    Url,

    /// <summary>
    /// In an external file given by a path (<c>location="path(...)"</c>), part of a distributed unit: a whole file, or a block of an XISF
    /// data blocks file (<c>.xisb</c>) when an index id follows.
    /// </summary>
    Path,
}

/// <summary>The byte order of the items of a data block.</summary>
public enum XisfByteOrder
{
    /// <summary>Least significant byte first: the default of XISF and the order every block is written in.</summary>
    LittleEndian,

    /// <summary>Most significant byte first (<c>byteOrder="big"</c>).</summary>
    BigEndian,
}

/// <summary>A checksum algorithm of XISF 1.0.</summary>
public enum XisfChecksumAlgorithm
{
    /// <summary>No checksum.</summary>
    None,

    /// <summary>SHA-1 (<c>sha-1</c>, or <c>sha1</c>).</summary>
    Sha1,

    /// <summary>SHA-256 (<c>sha-256</c>, or <c>sha256</c>).</summary>
    Sha256,

    /// <summary>SHA-512 (<c>sha-512</c>, or <c>sha512</c>).</summary>
    Sha512,

    /// <summary>SHA3-256 (<c>sha3-256</c>). Computed by the system when it can, by the library otherwise.</summary>
    Sha3_256,

    /// <summary>SHA3-512 (<c>sha3-512</c>). Computed by the system when it can, by the library otherwise.</summary>
    Sha3_512,
}

/// <summary>
/// How a data block is stored in the file it was read from: its location, byte order, checksum and compression, as the attributes of its
/// element say. It describes the file; changing an image or a property does not change it, and a save chooses its own layout.
/// </summary>
public sealed class XisfDataBlock
{
    internal XisfDataBlock(XisfBlockLocation location, long position, long size, string? encoding, XisfByteOrder byteOrder,
        XisfChecksumAlgorithm checksumAlgorithm, string? checksum, XisfCompression? compression, string? compressionAttribute,
        string? subblocksAttribute, string? reference, ulong? blockIndexId = null)
    {
        Location = location;
        Position = position;
        Size = size;
        Encoding = encoding;
        ByteOrder = byteOrder;
        ChecksumAlgorithm = checksumAlgorithm;
        Checksum = checksum;
        Compression = compression;
        CompressionAttribute = compressionAttribute;
        SubblocksAttribute = subblocksAttribute;
        Reference = reference;
        BlockIndexId = blockIndexId;
    }

    /// <summary>Where the bytes are stored.</summary>
    public XisfBlockLocation Location { get; }

    /// <summary>
    /// The position of an attached block from the start of the file, in bytes; 0 for the other locations, including the blocks of a
    /// distributed unit, whose place is in their own file.
    /// </summary>
    public long Position { get; }

    /// <summary>The number of bytes stored: after decoding the base64 or hexadecimal text, before decompression. -1 when unknown (<see cref="XisfBlockLocation.Url"/>, <see cref="XisfBlockLocation.Path"/>).</summary>
    public long Size { get; }

    /// <summary>The encoding of an inline or embedded block: <c>base64</c> or <c>hex</c>; null for the other locations.</summary>
    public string? Encoding { get; }

    /// <summary>The byte order of the items of the block.</summary>
    public XisfByteOrder ByteOrder { get; }

    /// <summary>The algorithm of the checksum of the block, or <see cref="XisfChecksumAlgorithm.None"/>.</summary>
    public XisfChecksumAlgorithm ChecksumAlgorithm { get; }

    /// <summary>The digest of the stored bytes, in lowercase hexadecimal, or null.</summary>
    public string? Checksum { get; }

    /// <summary>
    /// How the block is compressed: its codec and whether its bytes are shuffled, with a null <see cref="XisfCompression.Level"/> (a file
    /// does not record the level). Null when the block is not compressed, and when its codec is not one of XISF 1.0: then only
    /// <see cref="CompressionAttribute"/> says how it is stored. It is the type of <see cref="XisfImage.Compression"/>: an image can be
    /// written as it was stored with <c>image.Compression = image.DataBlock?.Compression</c>.
    /// </summary>
    public XisfCompression? Compression { get; }

    /// <summary>
    /// The <c>compression</c> attribute as written (<c>codec:uncompressed-size[:item-size]</c>), or null when the block is not compressed.
    /// It is set for every compressed block, including one whose codec this version does not know.
    /// </summary>
    public string? CompressionAttribute { get; }

    /// <summary>The <c>subblocks</c> attribute of a compressed block as written, or null.</summary>
    public string? SubblocksAttribute { get; }

    /// <summary>The URL or path of a block of a distributed unit, as written between the parentheses, or null.</summary>
    public string? Reference { get; }

    /// <summary>
    /// The unique id of the block in the block index of an XISF data blocks file (<c>.xisb</c>), written after the parentheses as an
    /// unsigned integer, in hexadecimal with <c>0x</c> (<c>path(@header_dir/m42.xisb):0x1f</c>) or in decimal; null when the reference is the block itself, or for the other locations.
    /// </summary>
    public ulong? BlockIndexId { get; }

    /// <summary>A text for display: the location, and the position and size of the block or its reference.</summary>
    public override string ToString() => Location switch
    {
        XisfBlockLocation.Attachment => $"attachment at {Position}, {Size} bytes",
        XisfBlockLocation.Url or XisfBlockLocation.Path =>
            $"{Location.ToString().ToLowerInvariant()}({Reference})" + (BlockIndexId is { } id ? ":0x" + id.ToString("x", System.Globalization.CultureInfo.InvariantCulture) : ""),
        _ => $"{Location.ToString().ToLowerInvariant()} {Encoding}, {Size} bytes",
    };
}
