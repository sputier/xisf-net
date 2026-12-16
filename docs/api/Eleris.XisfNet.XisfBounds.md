# XisfBounds Struct

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `ValueType` → `XisfBounds`

The range of the sample values of an image (the `bounds` attribute), required for floating point images.

```csharp
public readonly struct XisfBounds : IEquatable<XisfBounds>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfBounds(double, double)`](#eleris-xisfnet-xisfbounds-ctor-system-double-system-double) | The range of the sample values of an image (the `bounds` attribute), required for floating point images. |

## Properties

| Member | Description |
| --- | --- |
| [`Lower`](#eleris-xisfnet-xisfbounds-lower) | The smallest value. |
| [`Upper`](#eleris-xisfnet-xisfbounds-upper) | The largest value. |

## Constructor details

<a id="eleris-xisfnet-xisfbounds-ctor-system-double-system-double"></a>
### `XisfBounds(double, double)`

The range of the sample values of an image (the `bounds` attribute), required for floating point images.

```csharp
public XisfBounds(double Lower, double Upper)
```

**Parameters**

- `Lower` — The smallest value.
- `Upper` — The largest value.

## Property details

<a id="eleris-xisfnet-xisfbounds-lower"></a>
### `Lower`

The smallest value.

```csharp
public double Lower { get; init; }
```

<a id="eleris-xisfnet-xisfbounds-upper"></a>
### `Upper`

The largest value.

```csharp
public double Upper { get; init; }
```
