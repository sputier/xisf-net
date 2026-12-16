# XisfRgbValues Struct

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `ValueType` → `XisfRgbValues`

Three values, one for each of the red, green and blue primaries.

```csharp
public readonly struct XisfRgbValues : IEquatable<XisfRgbValues>
```

## Constructors

| Member | Description |
| --- | --- |
| [`XisfRgbValues(double, double, double)`](#eleris-xisfnet-xisfrgbvalues-ctor-system-double-system-double-system-double) | Three values, one for each of the red, green and blue primaries. |

## Properties

| Member | Description |
| --- | --- |
| [`Blue`](#eleris-xisfnet-xisfrgbvalues-blue) | The value for blue. |
| [`Green`](#eleris-xisfnet-xisfrgbvalues-green) | The value for green. |
| [`Red`](#eleris-xisfnet-xisfrgbvalues-red) | The value for red. |

## Constructor details

<a id="eleris-xisfnet-xisfrgbvalues-ctor-system-double-system-double-system-double"></a>
### `XisfRgbValues(double, double, double)`

Three values, one for each of the red, green and blue primaries.

```csharp
public XisfRgbValues(double Red, double Green, double Blue)
```

**Parameters**

- `Red` — The value for red.
- `Green` — The value for green.
- `Blue` — The value for blue.

## Property details

<a id="eleris-xisfnet-xisfrgbvalues-blue"></a>
### `Blue`

The value for blue.

```csharp
public double Blue { get; init; }
```

<a id="eleris-xisfnet-xisfrgbvalues-green"></a>
### `Green`

The value for green.

```csharp
public double Green { get; init; }
```

<a id="eleris-xisfnet-xisfrgbvalues-red"></a>
### `Red`

The value for red.

```csharp
public double Red { get; init; }
```
