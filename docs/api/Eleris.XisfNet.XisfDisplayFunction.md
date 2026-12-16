# XisfDisplayFunction Record

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfDisplayFunction`

How an image is to be shown (a `DisplayFunction` element): a screen transfer function per channel, as PixInsight stores it. The values are on a scale of 0 (the lowest sample value) to 1 (the highest).

```csharp
public sealed record XisfDisplayFunction : IEquatable<XisfDisplayFunction>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfDisplayFunction(XisfChannelValues, XisfChannelValues, XisfChannelValues, XisfChannelValues, XisfChannelValues, string)`](#eleris-xisfnet-xisfdisplayfunction-ctor-eleris-xisfnet-xisfchannelvalues-eleris-xisfnet-xisfchannelvalues-eleris-xisfnet-xisfchannelvalues-eleris-xisfnet-xisfchannelvalues-eleris-xisfnet-xisfchannelvalues-system-string) | Creates a display function. |

## Properties

| Member | Description |
| --- | --- |
| [`HighRange`](#eleris-xisfnet-xisfdisplayfunction-highrange) | The high end of the dynamic range of each channel (`r`). |
| [`Highlights`](#eleris-xisfnet-xisfdisplayfunction-highlights) | The highlights clipping point of each channel (`h`). |
| [`Identity`](#eleris-xisfnet-xisfdisplayfunction-identity) | A function that changes nothing: midtones 0.5, shadows 0, highlights 1, range 0 to 1. |
| [`LowRange`](#eleris-xisfnet-xisfdisplayfunction-lowrange) | The low end of the dynamic range of each channel (`l`). |
| [`Midtones`](#eleris-xisfnet-xisfdisplayfunction-midtones) | The midtones balance of each channel (`m`). |
| [`Name`](#eleris-xisfnet-xisfdisplayfunction-name) | A name for the function, or null. |
| [`Shadows`](#eleris-xisfnet-xisfdisplayfunction-shadows) | The shadows clipping point of each channel (`s`). |

## Constructor details

<a id="eleris-xisfnet-xisfdisplayfunction-ctor-eleris-xisfnet-xisfchannelvalues-eleris-xisfnet-xisfchannelvalues-eleris-xisfnet-xisfchannelvalues-eleris-xisfnet-xisfchannelvalues-eleris-xisfnet-xisfchannelvalues-system-string"></a>
### `XisfDisplayFunction(XisfChannelValues, XisfChannelValues, XisfChannelValues, XisfChannelValues, XisfChannelValues, string)`

Creates a display function.

```csharp
public XisfDisplayFunction(XisfChannelValues midtones, XisfChannelValues shadows, XisfChannelValues highlights, XisfChannelValues lowRange, XisfChannelValues highRange, string? name = null)
```

**Parameters**

- `midtones` — The midtones balance of each channel, from 0 to 1 (0.5 changes nothing).
- `shadows` — The shadows clipping point of each channel, from 0 to 1.
- `highlights` — The highlights clipping point of each channel, from 0 to 1.
- `lowRange` — The low end of the dynamic range of each channel, usually 0.
- `highRange` — The high end of the dynamic range of each channel, usually 1.
- `name` — A name for the function, or null.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) — A value is not finite or is out of its range, or the shadows are above the highlights.

## Property details

<a id="eleris-xisfnet-xisfdisplayfunction-highrange"></a>
### `HighRange`

The high end of the dynamic range of each channel (`r`).

```csharp
public XisfChannelValues HighRange { get; }
```

<a id="eleris-xisfnet-xisfdisplayfunction-highlights"></a>
### `Highlights`

The highlights clipping point of each channel (`h`).

```csharp
public XisfChannelValues Highlights { get; }
```

<a id="eleris-xisfnet-xisfdisplayfunction-identity"></a>
### `Identity`

A function that changes nothing: midtones 0.5, shadows 0, highlights 1, range 0 to 1.

```csharp
public static XisfDisplayFunction Identity { get; }
```

<a id="eleris-xisfnet-xisfdisplayfunction-lowrange"></a>
### `LowRange`

The low end of the dynamic range of each channel (`l`).

```csharp
public XisfChannelValues LowRange { get; }
```

<a id="eleris-xisfnet-xisfdisplayfunction-midtones"></a>
### `Midtones`

The midtones balance of each channel (`m`).

```csharp
public XisfChannelValues Midtones { get; }
```

<a id="eleris-xisfnet-xisfdisplayfunction-name"></a>
### `Name`

A name for the function, or null.

```csharp
public string? Name { get; }
```

<a id="eleris-xisfnet-xisfdisplayfunction-shadows"></a>
### `Shadows`

The shadows clipping point of each channel (`s`).

```csharp
public XisfChannelValues Shadows { get; }
```
