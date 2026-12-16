# XisfGamma Struct

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `ValueType` → `XisfGamma`

The gamma of an RGB working space: the exponent of a power-law transfer function, or the sRGB transfer function. The default value is sRGB.

```csharp
public readonly struct XisfGamma : IEquatable<XisfGamma>
```

## Properties

| Member | Description |
| --- | --- |
| [`Exponent`](#eleris-xisfnet-xisfgamma-exponent) | The exponent of a power-law function, or null for sRGB. |
| [`IsSrgb`](#eleris-xisfnet-xisfgamma-issrgb) | Whether the function is sRGB. |
| [`Srgb`](#eleris-xisfnet-xisfgamma-srgb) | The sRGB transfer function (`gamma="sRGB"`). |

## Methods

| Member | Description |
| --- | --- |
| [`FromExponent(double)`](#eleris-xisfnet-xisfgamma-fromexponent-system-double) | A power-law transfer function. |
| [`ToString()`](#eleris-xisfnet-xisfgamma-tostring) | The gamma as written in the `gamma` attribute: the exponent, or `sRGB`. |

## Property details

<a id="eleris-xisfnet-xisfgamma-exponent"></a>
### `Exponent`

The exponent of a power-law function, or null for sRGB.

```csharp
public double? Exponent { get; }
```

<a id="eleris-xisfnet-xisfgamma-issrgb"></a>
### `IsSrgb`

Whether the function is sRGB.

```csharp
public bool IsSrgb { get; }
```

<a id="eleris-xisfnet-xisfgamma-srgb"></a>
### `Srgb`

The sRGB transfer function (`gamma="sRGB"`).

```csharp
public static XisfGamma Srgb { get; }
```

## Method details

<a id="eleris-xisfnet-xisfgamma-fromexponent-system-double"></a>
### `FromExponent(double)`

A power-law transfer function.

```csharp
public static XisfGamma FromExponent(double exponent)
```

**Parameters**

- `exponent` — The exponent, finite and greater than 0, such as 2.2.

**Exceptions**

- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — The exponent is not finite and greater than 0.

<a id="eleris-xisfnet-xisfgamma-tostring"></a>
### `ToString()`

The gamma as written in the `gamma` attribute: the exponent, or `sRGB`.

```csharp
public override string ToString()
```
