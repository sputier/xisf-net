using System.Collections.ObjectModel;

namespace Eleris.XisfNet;

/// <summary>
/// The list behind the public lists of the model (<see cref="XisfFile.Images"/>, <see cref="XisfImage.FitsKeywords"/>, the unknown
/// elements): it refuses a null item when it is added or set, so that a mistake is reported where it is made, not by a later save.
/// </summary>
internal sealed class NonNullList<T> : Collection<T> where T : class
{
    protected override void InsertItem(int index, T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        base.InsertItem(index, item);
    }

    protected override void SetItem(int index, T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        base.SetItem(index, item);
    }
}
