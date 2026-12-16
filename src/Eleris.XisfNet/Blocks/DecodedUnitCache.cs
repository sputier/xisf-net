namespace Eleris.XisfNet.Blocks;

/// <summary>
/// The one decoded unit (a compressed block, or a sub-block of one) that a file keeps between two reads of rows, so that reading an image
/// band by band decodes each unit once, not once per band. At most one array is held for the whole file, never more than
/// <see cref="XisfReadOptions.MaxBlockSize"/> bytes (a unit is never larger than its block); it is freed when the file is disposed.
/// A unit is only held for good when it is asked for a second time in a row after a miss: one read of a few rows leaves nothing held
/// but a weak reference, which spares the second decoding when the collector has not run in between.
/// </summary>
internal sealed class DecodedUnitCache
{
    private readonly object _gate = new();
    private StoredBlock? _owner;
    private int _unit;
    private byte[]? _data;
    private StoredBlock? _missOwner;
    private int _missUnit;
    private WeakReference<byte[]>? _missData;
    private bool _closed;

    /// <summary>The decoded unit, or null when it is not the one held.</summary>
    public byte[]? TryGet(StoredBlock block, int unit)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_owner, block) && _unit == unit) return _data;
            // The unit decoded by the last miss, if the collector has not taken it: this is its second request, so it is held now.
            if (!_closed && ReferenceEquals(_missOwner, block) && _missUnit == unit && _missData is { } weak && weak.TryGetTarget(out var data))
            {
                _owner = block;
                _unit = unit;
                _data = data;
                _missData = null;
                return data;
            }
            return null;
        }
    }

    /// <summary>Drops what is held, before a unit is decoded: the unit being decoded and the one held are never in memory together.</summary>
    public void Evict()
    {
        lock (_gate)
        {
            _owner = null;
            _data = null;
        }
    }

    /// <summary>Offers a unit that was just decoded after a miss: it is kept if the last miss was for the same unit.</summary>
    public void Offer(StoredBlock block, int unit, byte[] data)
    {
        lock (_gate)
        {
            if (_closed) return;
            if (ReferenceEquals(_missOwner, block) && _missUnit == unit)
            {
                _owner = block;
                _unit = unit;
                _data = data;
                _missData = null;
                return;
            }
            _missOwner = block;
            _missUnit = unit;
            _missData = new WeakReference<byte[]>(data);
        }
    }

    /// <summary>Frees what is held and keeps nothing more: the file is closed.</summary>
    public void Close()
    {
        lock (_gate)
        {
            _closed = true;
            _owner = null;
            _data = null;
            _missOwner = null;
            _missData = null;
        }
    }
}
