# XisfByteOrder Enum

**Namespace:** `Eleris.XisfNet`

The byte order of the items of a data block.

```csharp
public enum XisfByteOrder : int
```

## Members

| Name | Value | Description |
| --- | ---: | --- |
| <a id="eleris-xisfnet-xisfbyteorder-littleendian"></a>`LittleEndian` | 0 | Least significant byte first: the default of XISF and the order every block is written in. |
| <a id="eleris-xisfnet-xisfbyteorder-bigendian"></a>`BigEndian` | 1 | Most significant byte first (`byteOrder="big"`). |
