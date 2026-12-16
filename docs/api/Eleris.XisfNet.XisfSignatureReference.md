# XisfSignatureReference Record

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfSignatureReference`

A reference of the `SignedInfo` of a signature: what it points to, how it is transformed and digested.

```csharp
public sealed record XisfSignatureReference : IEquatable<XisfSignatureReference>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfSignatureReference(string, IReadOnlyList<string>, string)`](#eleris-xisfnet-xisfsignaturereference-ctor-system-string-system-collections-generic-ireadonlylist-system-string-system-string) | A reference of the `SignedInfo` of a signature: what it points to, how it is transformed and digested. |

## Properties

| Member | Description |
| --- | --- |
| [`DigestMethod`](#eleris-xisfnet-xisfsignaturereference-digestmethod) | The algorithm identifier of its digest. |
| [`Transforms`](#eleris-xisfnet-xisfsignaturereference-transforms) | The algorithm identifiers of its transforms, in order. |
| [`Uri`](#eleris-xisfnet-xisfsignaturereference-uri) | The `URI` attribute: `#id` of the root element, or "" for the whole header; null when absent. |

## Constructor details

<a id="eleris-xisfnet-xisfsignaturereference-ctor-system-string-system-collections-generic-ireadonlylist-system-string-system-string"></a>
### `XisfSignatureReference(string, IReadOnlyList<string>, string)`

A reference of the `SignedInfo` of a signature: what it points to, how it is transformed and digested.

```csharp
public XisfSignatureReference(string? Uri, IReadOnlyList<string> Transforms, string? DigestMethod)
```

**Parameters**

- `Uri` — The `URI` attribute: `#id` of the root element, or "" for the whole header; null when absent.
- `Transforms` — The algorithm identifiers of its transforms, in order.
- `DigestMethod` — The algorithm identifier of its digest.

## Property details

<a id="eleris-xisfnet-xisfsignaturereference-digestmethod"></a>
### `DigestMethod`

The algorithm identifier of its digest.

```csharp
public string? DigestMethod { get; init; }
```

<a id="eleris-xisfnet-xisfsignaturereference-transforms"></a>
### `Transforms`

The algorithm identifiers of its transforms, in order.

```csharp
public IReadOnlyList<string> Transforms { get; init; }
```

<a id="eleris-xisfnet-xisfsignaturereference-uri"></a>
### `Uri`

The `URI` attribute: `#id` of the root element, or "" for the whole header; null when absent.

```csharp
public string? Uri { get; init; }
```
