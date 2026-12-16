# XisfFitsKeyword Record

**Namespace:** `Eleris.XisfNet`

**Inheritance:** `object` → `XisfFitsKeyword`

A FITS header keyword kept with an image (a `FITSKeyword` element). The value and the comment are kept as text, exactly as written: a string value keeps its single quotes (`'M42'`), a number keeps its digits.

```csharp
public sealed record XisfFitsKeyword : IEquatable<XisfFitsKeyword>
```

**Remarks**

The value and the comment are never null: an empty text means none, as in a FITS header, and the `value` and `comment` attributes are always written. The optional texts of the other types ([`XisfProperty.Comment`](Eleris.XisfNet.XisfProperty.md#eleris-xisfnet-xisfproperty-comment), [`XisfProperty.Format`](Eleris.XisfNet.XisfProperty.md#eleris-xisfnet-xisfproperty-format), [`XisfTableField.Header`](Eleris.XisfNet.XisfTableField.md#eleris-xisfnet-xisftablefield-header), [`XisfTableField.Format`](Eleris.XisfNet.XisfTableField.md#eleris-xisfnet-xisftablefield-format)) are null when absent, since their attributes are then not written.

## Constructors

| Member | Description |
| --- | --- |
| [`XisfFitsKeyword(string, string, string)`](#eleris-xisfnet-xisffitskeyword-ctor-system-string-system-string-system-string) | Creates a keyword. |

## Properties

| Member | Description |
| --- | --- |
| [`Comment`](#eleris-xisfnet-xisffitskeyword-comment) | The comment, or empty. |
| [`Name`](#eleris-xisfnet-xisffitskeyword-name) | The name of the keyword, such as `EXPTIME`. |
| [`UnquotedValue`](#eleris-xisfnet-xisffitskeyword-unquotedvalue) | The value without the quotes of a FITS string (`'M42'` gives `M42`, a doubled quote gives one, trailing spaces are removed); other values are returned as written. |
| [`Value`](#eleris-xisfnet-xisffitskeyword-value) | The value as written: `'text'` with quotes for a string, digits for a number, empty for none. |

## Constructor details

<a id="eleris-xisfnet-xisffitskeyword-ctor-system-string-system-string-system-string"></a>
### `XisfFitsKeyword(string, string, string)`

Creates a keyword.

```csharp
public XisfFitsKeyword(string name, string value = "", string comment = "")
```

**Parameters**

- `name` — The name of the keyword, such as `EXPTIME`.
- `value` — The value as FITS writes it: `'text'` with quotes for a string, digits for a number, empty for none.
- `comment` — The comment, or empty.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) — `name`, `value` or `comment` is null.

## Property details

<a id="eleris-xisfnet-xisffitskeyword-comment"></a>
### `Comment`

The comment, or empty.

```csharp
public string Comment { get; }
```

<a id="eleris-xisfnet-xisffitskeyword-name"></a>
### `Name`

The name of the keyword, such as `EXPTIME`.

```csharp
public string Name { get; }
```

<a id="eleris-xisfnet-xisffitskeyword-unquotedvalue"></a>
### `UnquotedValue`

The value without the quotes of a FITS string (`'M42'` gives `M42`, a doubled quote gives one, trailing spaces are removed); other values are returned as written.

```csharp
public string UnquotedValue { get; }
```

<a id="eleris-xisfnet-xisffitskeyword-value"></a>
### `Value`

The value as written: `'text'` with quotes for a string, digits for a number, empty for none.

```csharp
public string Value { get; }
```
