namespace Eleris.XisfNet.Blocks;

/// <summary>
/// The bytes that the reading of one file may hold in memory, all blocks together (<see cref="XisfReadOptions.MaxTotalDecodedBytes"/>):
/// the values of the properties, and every block loaded by <c>Read</c> or before a save over the source. Shared by the blocks of the file.
/// </summary>
internal sealed class ReadBudget(long limit)
{
    private long _used;

    /// <summary>The decoded unit kept between two reads of rows; at most one for the file.</summary>
    public DecodedUnitCache DecodedUnits { get; } = new();

    /// <summary>Takes bytes from the budget, or throws an <see cref="XisfLimitExceededException"/> when they are not there.</summary>
    public void Charge(long bytes, string context)
    {
        if (bytes <= 0) return;
        long used = Interlocked.Add(ref _used, bytes);
        if (used < 0 || used > limit)
            throw new XisfLimitExceededException(
                $"{context}: the blocks of the file need more than MaxTotalDecodedBytes ({limit}) bytes in memory.", nameof(XisfReadOptions.MaxTotalDecodedBytes));
    }

    // ---- The decompression ratio of the file as a whole (#53) ----

    private readonly Lock _ratioGate = new();
    private HashSet<XisfDataBlock>? _admittedBlocks;
    private Dictionary<object, long>? _storedByResource;
    private long _admittedStored;
    private long _admittedData;

    /// <summary>The resource of the blocks held in the XML header (inline and embedded): their bytes count against <see cref="HeaderLength"/>.</summary>
    public object HeaderResource { get; } = new();

    /// <summary>The length of the XML header, set when it is read; 0 until then, which counts no stored byte of the header.</summary>
    public long HeaderLength { get; set; }

    /// <summary>
    /// Admits a compressed block before anything is allocated for its output: the compressed blocks of the file admitted so far, this one
    /// included, may not decompress to more than <c>max(16 MiB, ratio x their stored bytes)</c> together. Each block element is counted
    /// once, however often it is read, so reading an image again costs nothing here; a block refused is not counted. The stored bytes of a
    /// resource (the file, an external file whatever the link it is reached by, the header) count at most its length: blocks that share
    /// bytes (References, overlapping regions of an external file, links to one file) add their decompressed sizes, not stored bytes the
    /// unit does not have. A URL is a resource of its own: its bytes are fetched for it. Thread-safe: the reads of one file may run
    /// concurrently.
    /// </summary>
    /// <param name="block">The block, as read from the header: the copies of a block in memory share it.</param>
    /// <param name="resource">What holds the stored bytes: the file, an external resource, or <see cref="HeaderResource"/>.</param>
    /// <param name="resourceLength">The length of <paramref name="resource"/>: the most stored bytes it can count for.</param>
    /// <param name="stored">The number of bytes stored.</param>
    /// <param name="data">The number of bytes once decompressed.</param>
    /// <param name="ratio">The ratio, <see cref="XisfReadOptions.MaxDecompressionRatio"/>; 0 admits everything.</param>
    /// <param name="codec">The codec, for the message.</param>
    /// <param name="context">Names the block in the message.</param>
    public void AdmitDecompression(XisfDataBlock block, object resource, long resourceLength, long stored, long data, long ratio, string codec, string context)
    {
        if (ratio <= 0) return;
        lock (_ratioGate)
        {
            _admittedBlocks ??= new HashSet<XisfDataBlock>(ReferenceEqualityComparer.Instance);
            if (_admittedBlocks.Contains(block)) return;
            // By equality: the identity of a file is a value, the same for every link to it; the other resources are compared by reference.
            _storedByResource ??= [];
            _storedByResource.TryGetValue(resource, out long held);
            long counted = Math.Clamp(Math.Max(0, resourceLength) - held, 0, Math.Max(0, stored));
            // Saturated: the sums are only ever compared, and stay far from overflowing (stored bytes are bounded by the resources).
            long totalStored = counted > long.MaxValue - _admittedStored ? long.MaxValue : _admittedStored + counted;
            long totalData = data > long.MaxValue - _admittedData ? long.MaxValue : _admittedData + data;
            // The blocks hold at least the decompressed size divided by the ratio, rounded up: the comparison cannot overflow.
            if (totalData > XisfReadOptions.RatioFloor && totalStored < totalData / ratio + (totalData % ratio == 0 ? 0 : 1))
                throw new XisfLimitExceededException(
                    $"{context}: the compressed blocks of the file, this {codec} block included, decompress to {totalData} bytes from {totalStored} bytes stored, a ratio above MaxDecompressionRatio ({ratio}).",
                    nameof(XisfReadOptions.MaxDecompressionRatio));
            _admittedBlocks.Add(block);
            _storedByResource[resource] = held + counted;
            _admittedStored = totalStored;
            _admittedData = totalData;
        }
    }

    private long _cells;

    /// <summary>Counts cells of tables, all tables of the file together, or throws when they are more than <paramref name="maxCells"/>.</summary>
    public void CountCells(long cells, long maxCells, string context)
    {
        long count = Interlocked.Add(ref _cells, cells);
        if (count > maxCells)
            throw new XisfLimitExceededException(
                $"{context}: the tables of the file have more than MaxTableCells ({maxCells}) cells.", nameof(XisfReadOptions.MaxTableCells));
    }
}
