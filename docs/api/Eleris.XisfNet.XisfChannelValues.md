# XisfChannelValues Struct

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `ValueType` → `XisfChannelValues`

Four values, one for each of the red, green and blue channels of an image and one for its luminance (CIE L\*).

```csharp
public readonly struct XisfChannelValues : IEquatable<XisfChannelValues>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfChannelValues(double)`](#eleris-xisfnet-xisfchannelvalues-ctor-system-double) | The same value for the four channels. |
| [`XisfChannelValues(double, double, double, double)`](#eleris-xisfnet-xisfchannelvalues-ctor-system-double-system-double-system-double-system-double) | Four values, one for each of the red, green and blue channels of an image and one for its luminance (CIE L\*). |

## Properties

| Member | Description |
| --- | --- |
| [`Blue`](#eleris-xisfnet-xisfchannelvalues-blue) | The value for the blue channel. |
| [`Green`](#eleris-xisfnet-xisfchannelvalues-green) | The value for the green channel. |
| [`Luminance`](#eleris-xisfnet-xisfchannelvalues-luminance) | The value for the luminance, and for the only channel of a grayscale image. |
| [`Red`](#eleris-xisfnet-xisfchannelvalues-red) | The value for the red channel. |

## Constructor details

<a id="eleris-xisfnet-xisfchannelvalues-ctor-system-double"></a>
### `XisfChannelValues(double)`

The same value for the four channels.

```csharp
public XisfChannelValues(double value)
```

**Parameters**

- `value` — The value.

<a id="eleris-xisfnet-xisfchannelvalues-ctor-system-double-system-double-system-double-system-double"></a>
### `XisfChannelValues(double, double, double, double)`

Four values, one for each of the red, green and blue channels of an image and one for its luminance (CIE L\*).

```csharp
public XisfChannelValues(double Red, double Green, double Blue, double Luminance)
```

**Parameters**

- `Red` — The value for the red channel.
- `Green` — The value for the green channel.
- `Blue` — The value for the blue channel.
- `Luminance` — The value for the luminance, and for the only channel of a grayscale image.

## Property details

<a id="eleris-xisfnet-xisfchannelvalues-blue"></a>
### `Blue`

The value for the blue channel.

```csharp
public double Blue { get; init; }
```

<a id="eleris-xisfnet-xisfchannelvalues-green"></a>
### `Green`

The value for the green channel.

```csharp
public double Green { get; init; }
```

<a id="eleris-xisfnet-xisfchannelvalues-luminance"></a>
### `Luminance`

The value for the luminance, and for the only channel of a grayscale image.

```csharp
public double Luminance { get; init; }
```

<a id="eleris-xisfnet-xisfchannelvalues-red"></a>
### `Red`

The value for the red channel.

```csharp
public double Red { get; init; }
```
