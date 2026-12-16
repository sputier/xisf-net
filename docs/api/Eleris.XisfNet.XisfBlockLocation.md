# XisfBlockLocation Enum

**Namespace:** `Eleris.XisfNet`

Where the bytes of a data block are stored.

```csharp
public enum XisfBlockLocation : int
```

## Members

| Name | Value | Description |
| --- | ---: | --- |
| <a id="eleris-xisfnet-xisfblocklocation-inline"></a>`Inline` | 0 | In the text of the element, encoded in base64 or hexadecimal (`location="inline:base64"`). |
| <a id="eleris-xisfnet-xisfblocklocation-embedded"></a>`Embedded` | 1 | In a `Data` child element, encoded in base64 or hexadecimal (`location="embedded"`). |
| <a id="eleris-xisfnet-xisfblocklocation-attachment"></a>`Attachment` | 2 | After the XML header of a monolithic file, at a position and with a size (`location="attachment:position:size"`). |
| <a id="eleris-xisfnet-xisfblocklocation-url"></a>`Url` | 3 | In an external resource given by a URL (`location="url(...)"`), part of a distributed unit. |
| <a id="eleris-xisfnet-xisfblocklocation-path"></a>`Path` | 4 | In an external file given by a path (`location="path(...)"`), part of a distributed unit: a whole file, or a block of an XISF data blocks file (`.xisb`) when an index id follows. |
