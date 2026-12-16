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
