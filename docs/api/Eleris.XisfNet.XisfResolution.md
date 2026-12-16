# XisfResolution Record

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfResolution`

The spatial resolution of an image (a `Resolution` element): the number of pixels per unit, horizontally and vertically.

```csharp
public sealed record XisfResolution : IEquatable<XisfResolution>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfResolution(double, double, XisfResolutionUnit)`](#eleris-xisfnet-xisfresolution-ctor-system-double-system-double-eleris-xisfnet-xisfresolutionunit) | Creates a resolution. |

## Properties

| Member | Description |
| --- | --- |
| [`Horizontal`](#eleris-xisfnet-xisfresolution-horizontal) | The pixels per unit along the first dimension. |
| [`Unit`](#eleris-xisfnet-xisfresolution-unit) | The unit of [`XisfResolution.Horizontal`](#eleris-xisfnet-xisfresolution-horizontal) and [`XisfResolution.Vertical`](#eleris-xisfnet-xisfresolution-vertical). |
| [`Vertical`](#eleris-xisfnet-xisfresolution-vertical) | The pixels per unit along the second dimension. |

## Constructor details

<a id="eleris-xisfnet-xisfresolution-ctor-system-double-system-double-eleris-xisfnet-xisfresolutionunit"></a>
### `XisfResolution(double, double, XisfResolutionUnit)`

Creates a resolution.

```csharp
public XisfResolution(double horizontal, double vertical, XisfResolutionUnit unit = XisfResolutionUnit.Inch)
```

**Parameters**

- `horizontal` — The pixels per unit along the first dimension: finite and greater than 0.
- `vertical` — The pixels per unit along the second dimension: finite and greater than 0.
- `unit` — The unit, inch by default.

**Exceptions**

- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — A resolution is not finite and greater than 0, or the unit is not defined.

## Property details

<a id="eleris-xisfnet-xisfresolution-horizontal"></a>
### `Horizontal`

The pixels per unit along the first dimension.

```csharp
public double Horizontal { get; }
```

<a id="eleris-xisfnet-xisfresolution-unit"></a>
### `Unit`

The unit of [`XisfResolution.Horizontal`](#eleris-xisfnet-xisfresolution-horizontal) and [`XisfResolution.Vertical`](#eleris-xisfnet-xisfresolution-vertical).

```csharp
public XisfResolutionUnit Unit { get; }
```

<a id="eleris-xisfnet-xisfresolution-vertical"></a>
### `Vertical`

The pixels per unit along the second dimension.

```csharp
public double Vertical { get; }
```
