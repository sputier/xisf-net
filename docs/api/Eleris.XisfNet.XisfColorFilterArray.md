# XisfColorFilterArray Record

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfColorFilterArray`

The color filter array of a raw image (a `ColorFilterArray` element): the repeating pattern of filters over the pixels of the sensor, such as the 2 x 2 `RGGB` of a Bayer matrix.

```csharp
public sealed record XisfColorFilterArray : IEquatable<XisfColorFilterArray>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfColorFilterArray(string, int, int, string)`](#eleris-xisfnet-xisfcolorfilterarray-ctor-system-string-system-int32-system-int32-system-string) | Creates a color filter array. |

## Properties

| Member | Description |
| --- | --- |
| [`Height`](#eleris-xisfnet-xisfcolorfilterarray-height) | The number of rows of the pattern. |
| [`Name`](#eleris-xisfnet-xisfcolorfilterarray-name) | A name for the array, or null. |
| [`Pattern`](#eleris-xisfnet-xisfcolorfilterarray-pattern) | The filters row by row: [`XisfColorFilterArray.Width`](#eleris-xisfnet-xisfcolorfilterarray-width) times [`XisfColorFilterArray.Height`](#eleris-xisfnet-xisfcolorfilterarray-height) characters. |
| [`Width`](#eleris-xisfnet-xisfcolorfilterarray-width) | The number of columns of the pattern. |

## Methods

| Member | Description |
| --- | --- |
| [`FilterAt(int, int)`](#eleris-xisfnet-xisfcolorfilterarray-filterat-system-int32-system-int32) | The filter at a position of the pattern. |

## Constructor details

<a id="eleris-xisfnet-xisfcolorfilterarray-ctor-system-string-system-int32-system-int32-system-string"></a>
### `XisfColorFilterArray(string, int, int, string)`

Creates a color filter array.

```csharp
public XisfColorFilterArray(string pattern, int width, int height, string? name = null)
```

**Parameters**

- `pattern` — The filters row by row, `width` times `height` characters among `R`, `G`, `B`, `W`, `C`, `M`, `Y` and `0`; `RGGB` for a 2 x 2 Bayer pattern.
- `width` — The number of columns of the pattern, at least 1.
- `height` — The number of rows of the pattern, at least 1.
- `name` — A name for the array, such as `RGGB`, or null.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — The pattern does not have exactly `width` times `height` filters, or holds a character that is not a filter.
- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) — A size is less than 1.

## Property details

<a id="eleris-xisfnet-xisfcolorfilterarray-height"></a>
### `Height`

The number of rows of the pattern.

```csharp
public int Height { get; }
```

<a id="eleris-xisfnet-xisfcolorfilterarray-name"></a>
### `Name`

A name for the array, or null.

```csharp
public string? Name { get; }
```

<a id="eleris-xisfnet-xisfcolorfilterarray-pattern"></a>
### `Pattern`

The filters row by row: [`XisfColorFilterArray.Width`](#eleris-xisfnet-xisfcolorfilterarray-width) times [`XisfColorFilterArray.Height`](#eleris-xisfnet-xisfcolorfilterarray-height) characters.

```csharp
public string Pattern { get; }
```

<a id="eleris-xisfnet-xisfcolorfilterarray-width"></a>
### `Width`

The number of columns of the pattern.

```csharp
public int Width { get; }
```

## Method details

<a id="eleris-xisfnet-xisfcolorfilterarray-filterat-system-int32-system-int32"></a>
### `FilterAt(int, int)`

The filter at a position of the pattern.

```csharp
public char FilterAt(int column, int row)
```

**Parameters**

- `column` — The column, from 0 to [`XisfColorFilterArray.Width`](#eleris-xisfnet-xisfcolorfilterarray-width) - 1.
- `row` — The row, from 0 to [`XisfColorFilterArray.Height`](#eleris-xisfnet-xisfcolorfilterarray-height) - 1.
