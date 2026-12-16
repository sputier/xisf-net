# XisfRgbWorkingSpace Record

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfRgbWorkingSpace`

The RGB working space of an image (an `RGBWorkingSpace` element): the chromaticity coordinates of its primaries, the luminance coefficients and the gamma.

```csharp
public sealed record XisfRgbWorkingSpace : IEquatable<XisfRgbWorkingSpace>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfRgbWorkingSpace(XisfRgbValues, XisfRgbValues, XisfRgbValues, XisfGamma, string)`](#eleris-xisfnet-xisfrgbworkingspace-ctor-eleris-xisfnet-xisfrgbvalues-eleris-xisfnet-xisfrgbvalues-eleris-xisfnet-xisfrgbvalues-eleris-xisfnet-xisfgamma-system-string) | Creates a working space. |

## Properties

| Member | Description |
| --- | --- |
| [`Gamma`](#eleris-xisfnet-xisfrgbworkingspace-gamma) | The gamma (`gamma`). |
| [`Luminance`](#eleris-xisfnet-xisfrgbworkingspace-luminance) | The luminance coefficients of the red, green and blue primaries (`Y`), as given or read. |
| [`Name`](#eleris-xisfnet-xisfrgbworkingspace-name) | The name of the space, or null. |
| [`Srgb`](#eleris-xisfnet-xisfrgbworkingspace-srgb) | The sRGB working space, the default of XISF, with the values of the specification (section 11.8): the primaries of sRGB adapted from D65 to the D50 reference white with the Bradford transform, the luminance coefficients relative to D50, and the sRGB gamma. |
| [`X`](#eleris-xisfnet-xisfrgbworkingspace-x) | The CIE x chromaticity coordinates of the red, green and blue primaries (`x`). |
| [`Y`](#eleris-xisfnet-xisfrgbworkingspace-y) | The CIE y chromaticity coordinates of the red, green and blue primaries (`y`). |

## Methods

| Member | Description |
| --- | --- |
| [`FromPrimaries(XisfRgbValues, XisfRgbValues, XisfGamma, string)`](#eleris-xisfnet-xisfrgbworkingspace-fromprimaries-eleris-xisfnet-xisfrgbvalues-eleris-xisfnet-xisfrgbvalues-eleris-xisfnet-xisfgamma-system-string) | Creates a working space from the chromaticity coordinates of its primaries, relative to D50: the luminance coefficients are derived from them, as section 8.5.4.1 requires of an encoder. |

## Constructor details

<a id="eleris-xisfnet-xisfrgbworkingspace-ctor-eleris-xisfnet-xisfrgbvalues-eleris-xisfnet-xisfrgbvalues-eleris-xisfnet-xisfrgbvalues-eleris-xisfnet-xisfgamma-system-string"></a>
### `XisfRgbWorkingSpace(XisfRgbValues, XisfRgbValues, XisfRgbValues, XisfGamma, string)`

Creates a working space.

```csharp
public XisfRgbWorkingSpace(XisfRgbValues x, XisfRgbValues y, XisfRgbValues luminance, XisfGamma gamma, string? name = null)
```

**Parameters**

- `x` — The CIE x chromaticity coordinate of the red, green and blue primaries, each from 0 to 1.
- `y` — The CIE y chromaticity coordinate of the red, green and blue primaries, each from 0 to 1.
- `luminance` — The luminance coefficients (CIE Y) of the red, green and blue primaries, each from 0 to 1.
- `gamma` — The gamma.
- `name` — The name of the space, such as `sRGB IEC61966-2.1`, or null.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A coordinate or coefficient is not finite or is out of its range.

## Property details

<a id="eleris-xisfnet-xisfrgbworkingspace-gamma"></a>
### `Gamma`

The gamma (`gamma`).

```csharp
public XisfGamma Gamma { get; }
```

<a id="eleris-xisfnet-xisfrgbworkingspace-luminance"></a>
### `Luminance`

The luminance coefficients of the red, green and blue primaries (`Y`), as given or read. A save writes the coefficients derived from [`XisfRgbWorkingSpace.X`](#eleris-xisfnet-xisfrgbworkingspace-x) and [`XisfRgbWorkingSpace.Y`](#eleris-xisfnet-xisfrgbworkingspace-y) (section 8.5.4.1), which are the same for a consistent space.

```csharp
public XisfRgbValues Luminance { get; }
```

<a id="eleris-xisfnet-xisfrgbworkingspace-name"></a>
### `Name`

The name of the space, or null.

```csharp
public string? Name { get; }
```

<a id="eleris-xisfnet-xisfrgbworkingspace-srgb"></a>
### `Srgb`

The sRGB working space, the default of XISF, with the values of the specification (section 11.8): the primaries of sRGB adapted from D65 to the D50 reference white with the Bradford transform, the luminance coefficients relative to D50, and the sRGB gamma.

```csharp
public static XisfRgbWorkingSpace Srgb { get; }
```

<a id="eleris-xisfnet-xisfrgbworkingspace-x"></a>
### `X`

The CIE x chromaticity coordinates of the red, green and blue primaries (`x`).

```csharp
public XisfRgbValues X { get; }
```

<a id="eleris-xisfnet-xisfrgbworkingspace-y"></a>
### `Y`

The CIE y chromaticity coordinates of the red, green and blue primaries (`y`).

```csharp
public XisfRgbValues Y { get; }
```

## Method details

<a id="eleris-xisfnet-xisfrgbworkingspace-fromprimaries-eleris-xisfnet-xisfrgbvalues-eleris-xisfnet-xisfrgbvalues-eleris-xisfnet-xisfgamma-system-string"></a>
### `FromPrimaries(XisfRgbValues, XisfRgbValues, XisfGamma, string)`

Creates a working space from the chromaticity coordinates of its primaries, relative to D50: the luminance coefficients are derived from them, as section 8.5.4.1 requires of an encoder.

```csharp
public static XisfRgbWorkingSpace FromPrimaries(XisfRgbValues x, XisfRgbValues y, XisfGamma gamma, string? name = null)
```

**Parameters**

- `x` — The CIE x chromaticity coordinate of the red, green and blue primaries.
- `y` — The CIE y chromaticity coordinate of the red, green and blue primaries.
- `gamma` — The gamma.
- `name` — The name of the space, or null.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A coordinate is out of its range, or the primaries do not define a valid RGB working space.
