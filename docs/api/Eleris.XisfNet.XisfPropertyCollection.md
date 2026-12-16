# XisfPropertyCollection Class

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfPropertyCollection`

The properties of a file, of its metadata or of an image, in order. [`XisfPropertyCollection.Set`](#eleris-xisfnet-xisfpropertycollection-set-1-system-string-0-system-string) replaces the property of the same identifier or adds one; a file can hold the same identifier twice, and both are kept when it is read.

```csharp
public sealed class XisfPropertyCollection : IReadOnlyList<XisfProperty>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfPropertyCollection()`](#eleris-xisfnet-xisfpropertycollection-ctor) | Creates an empty collection. |

## Properties

| Member | Description |
| --- | --- |
| [`Count`](#eleris-xisfnet-xisfpropertycollection-count) | The number of properties. |
| [`this[int]`](#eleris-xisfnet-xisfpropertycollection-item-system-int32) | The property at a zero-based index. |

## Methods

| Member | Description |
| --- | --- |
| [`Clear()`](#eleris-xisfnet-xisfpropertycollection-clear) | Removes every property. |
| [`Contains(string)`](#eleris-xisfnet-xisfpropertycollection-contains-system-string) | Whether a property has the identifier. |
| [`Find(string)`](#eleris-xisfnet-xisfpropertycollection-find-system-string) | Returns the first property with an identifier, or null. |
| [`GetEnumerator()`](#eleris-xisfnet-xisfpropertycollection-getenumerator) | Enumerates the properties, in order. |
| [`GetValue<T>(string)`](#eleris-xisfnet-xisfpropertycollection-getvalue-1-system-string) | The value of the first property with an identifier, as a `T` (see [`XisfProperty.GetValue`](Eleris.XisfNet.XisfProperty.md#eleris-xisfnet-xisfproperty-getvalue-1)). |
| [`Remove(string)`](#eleris-xisfnet-xisfpropertycollection-remove-system-string) | Removes every property with an identifier; returns whether there was one. |
| [`Set(XisfProperty)`](#eleris-xisfnet-xisfpropertycollection-set-eleris-xisfnet-xisfproperty) | Sets a property: the first property with its identifier is replaced in place, or it is added at the end. |
| [`Set<T>(string, T, string)`](#eleris-xisfnet-xisfpropertycollection-set-1-system-string-0-system-string) | Sets a property whose type follows from the .NET type of the value (see [`XisfProperty`](Eleris.XisfNet.XisfProperty.md#eleris-xisfnet-xisfproperty-ctor-system-string-system-object-system-string-system-string)): the first property with the identifier is replaced in place, or a new one is added at the end. |
| [`TryGetValue<T>(string, T)`](#eleris-xisfnet-xisfpropertycollection-trygetvalue-1-system-string-0) | The value of the first property with an identifier, as a `T`, if there is one and it can be converted. |

## Constructor details

<a id="eleris-xisfnet-xisfpropertycollection-ctor"></a>
### `XisfPropertyCollection()`

Creates an empty collection.

```csharp
public XisfPropertyCollection()
```

## Property details

<a id="eleris-xisfnet-xisfpropertycollection-count"></a>
### `Count`

The number of properties.

```csharp
public int Count { get; }
```

<a id="eleris-xisfnet-xisfpropertycollection-item-system-int32"></a>
### `this[int]`

The property at a zero-based index.

```csharp
public XisfProperty this[int index] { get; }
```

**Parameters**

- `index` — The zero-based index.

## Method details

<a id="eleris-xisfnet-xisfpropertycollection-clear"></a>
### `Clear()`

Removes every property.

```csharp
public void Clear()
```

<a id="eleris-xisfnet-xisfpropertycollection-contains-system-string"></a>
### `Contains(string)`

Whether a property has the identifier.

```csharp
public bool Contains(string id)
```

**Parameters**

- `id` — The identifier.

<a id="eleris-xisfnet-xisfpropertycollection-find-system-string"></a>
### `Find(string)`

Returns the first property with an identifier, or null.

```csharp
public XisfProperty? Find(string id)
```

**Parameters**

- `id` — The identifier, compared exactly (it is case-sensitive).

<a id="eleris-xisfnet-xisfpropertycollection-getenumerator"></a>
### `GetEnumerator()`

Enumerates the properties, in order.

```csharp
public IEnumerator<XisfProperty> GetEnumerator()
```

<a id="eleris-xisfnet-xisfpropertycollection-getvalue-1-system-string"></a>
### `GetValue<T>(string)`

The value of the first property with an identifier, as a `T` (see [`XisfProperty.GetValue`](Eleris.XisfNet.XisfProperty.md#eleris-xisfnet-xisfproperty-getvalue-1)).

```csharp
public T? GetValue<T>(string id)
```

**Type parameters**

- `T` — The type asked for.

**Parameters**

- `id` — The identifier.

**Exceptions**

- [`KeyNotFoundException`](https://learn.microsoft.com/dotnet/api/system.collections.generic.keynotfoundexception) — No property has the identifier.
- [`InvalidCastException`](https://learn.microsoft.com/dotnet/api/system.invalidcastexception) — The value cannot be given as a `T`.

<a id="eleris-xisfnet-xisfpropertycollection-remove-system-string"></a>
### `Remove(string)`

Removes every property with an identifier; returns whether there was one.

```csharp
public bool Remove(string id)
```

**Parameters**

- `id` — The identifier.

<a id="eleris-xisfnet-xisfpropertycollection-set-eleris-xisfnet-xisfproperty"></a>
### `Set(XisfProperty)`

Sets a property: the first property with its identifier is replaced in place, or it is added at the end. Returns the collection, so calls can be chained.

```csharp
public XisfPropertyCollection Set(XisfProperty property)
```

**Parameters**

- `property` — The property.

<a id="eleris-xisfnet-xisfpropertycollection-set-1-system-string-0-system-string"></a>
### `Set<T>(string, T, string)`

Sets a property whose type follows from the .NET type of the value (see [`XisfProperty`](Eleris.XisfNet.XisfProperty.md#eleris-xisfnet-xisfproperty-ctor-system-string-system-object-system-string-system-string)): the first property with the identifier is replaced in place, or a new one is added at the end. Returns the collection, so calls can be chained.

```csharp
public XisfPropertyCollection Set<T>(string id, T value, string? comment = null)
```

**Type parameters**

- `T` — The .NET type of the value, which gives the type of the property.

**Parameters**

- `id` — The identifier.
- `value` — The value.
- `comment` — An optional comment.

<a id="eleris-xisfnet-xisfpropertycollection-trygetvalue-1-system-string-0"></a>
### `TryGetValue<T>(string, T)`

The value of the first property with an identifier, as a `T`, if there is one and it can be converted.

```csharp
public bool TryGetValue<T>(string id, out T value)
```

**Type parameters**

- `T` — The type asked for.

**Parameters**

- `id` — The identifier.
- `value` — The value, or the default of `T`.
