using System.Collections;

namespace Eleris.XisfNet;

/// <summary>
/// The properties of a file, of its metadata or of an image, in order. <see cref="Set{T}(string, T, string?)"/> replaces the property of
/// the same identifier or adds one; a file can hold the same identifier twice, and both are kept when it is read.
/// </summary>
public sealed class XisfPropertyCollection : IReadOnlyList<XisfProperty>
{
    private readonly List<XisfProperty> _items = [];

    /// <summary>Creates an empty collection.</summary>
    public XisfPropertyCollection() { }

    /// <summary>The number of properties.</summary>
    public int Count => _items.Count;

    /// <summary>The property at a zero-based index.</summary>
    /// <param name="index">The zero-based index.</param>
    public XisfProperty this[int index] => _items[index];

    /// <summary>Returns the first property with an identifier, or null.</summary>
    /// <param name="id">The identifier, compared exactly (it is case-sensitive).</param>
    public XisfProperty? Find(string id) => _items.Find(p => p.Id == id);

    /// <summary>Whether a property has the identifier.</summary>
    /// <param name="id">The identifier.</param>
    public bool Contains(string id) => _items.Exists(p => p.Id == id);

    /// <summary>The value of the first property with an identifier, as a <typeparamref name="T"/> (see <see cref="XisfProperty.GetValue{T}"/>).</summary>
    /// <typeparam name="T">The type asked for.</typeparam>
    /// <param name="id">The identifier.</param>
    /// <exception cref="KeyNotFoundException">No property has the identifier.</exception>
    /// <exception cref="InvalidCastException">The value cannot be given as a <typeparamref name="T"/>.</exception>
    public T GetValue<T>(string id) =>
        (Find(id) ?? throw new KeyNotFoundException($"There is no property '{id}'.")).GetValue<T>();

    /// <summary>The value of the first property with an identifier, as a <typeparamref name="T"/>, if there is one and it can be converted.</summary>
    /// <typeparam name="T">The type asked for.</typeparam>
    /// <param name="id">The identifier.</param>
    /// <param name="value">The value, or the default of <typeparamref name="T"/>.</param>
    public bool TryGetValue<T>(string id, out T value)
    {
        var property = Find(id);
        if (property is not null)
        {
            try
            {
                value = property.GetValue<T>();
                return true;
            }
            catch (InvalidCastException)
            {
            }
        }
        value = default!;
        return false;
    }

    /// <summary>
    /// Sets a property whose type follows from the .NET type of the value (see <see cref="XisfProperty(string, object, string?, string?)"/>):
    /// the first property with the identifier is replaced in place, or a new one is added at the end. Returns the collection, so calls
    /// can be chained.
    /// </summary>
    /// <typeparam name="T">The .NET type of the value, which gives the type of the property.</typeparam>
    /// <param name="id">The identifier.</param>
    /// <param name="value">The value.</param>
    /// <param name="comment">An optional comment.</param>
    public XisfPropertyCollection Set<T>(string id, T value, string? comment = null) where T : notnull =>
        Set(new XisfProperty(id, value, comment));

    /// <summary>
    /// Sets a property: the first property with its identifier is replaced in place, or it is added at the end. Returns the collection,
    /// so calls can be chained.
    /// </summary>
    /// <param name="property">The property.</param>
    public XisfPropertyCollection Set(XisfProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);
        int index = _items.FindIndex(p => p.Id == property.Id);
        if (index >= 0) _items[index] = property;
        else _items.Add(property);
        return this;
    }

    /// <summary>Adds a property at the end, even when another one has the same identifier (as a file may do).</summary>
    internal void AddRaw(XisfProperty property) => _items.Add(property);

    /// <summary>Removes every property with an identifier; returns whether there was one.</summary>
    /// <param name="id">The identifier.</param>
    public bool Remove(string id) => _items.RemoveAll(p => p.Id == id) > 0;

    /// <summary>Removes every property.</summary>
    public void Clear() => _items.Clear();

    /// <summary>Enumerates the properties, in order.</summary>
    public IEnumerator<XisfProperty> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
