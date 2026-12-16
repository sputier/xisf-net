# XisfPixelStorage Enum

**Namespace:** `Eleris.XisfNet`

How the samples of an image with several channels are ordered (the `pixelStorage` attribute).

```csharp
public enum XisfPixelStorage : int
```

## Members

| Name | Value | Description |
| --- | ---: | --- |
| <a id="eleris-xisfnet-xisfpixelstorage-planar"></a>`Planar` | 0 | One plane per channel: all the samples of channel 0, then all those of channel 1, and so on. |
| <a id="eleris-xisfnet-xisfpixelstorage-normal"></a>`Normal` | 1 | Interleaved: the samples of the channels of pixel 0, then those of pixel 1, and so on. |
