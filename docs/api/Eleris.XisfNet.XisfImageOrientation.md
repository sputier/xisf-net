# XisfImageOrientation Enum

**Namespace:** `Eleris.XisfNet`

The orientation of an image (the `orientation` attribute): the rotation, then the horizontal flip, to apply to the stored pixels to show the image as intended.

```csharp
public enum XisfImageOrientation : int
```

## Members

| Name | Value | Description |
| --- | ---: | --- |
| <a id="eleris-xisfnet-xisfimageorientation-none"></a>`None` | 0 | As stored (`0`, or no attribute). |
| <a id="eleris-xisfnet-xisfimageorientation-flip"></a>`Flip` | 1 | A horizontal flip (`flip`). |
| <a id="eleris-xisfnet-xisfimageorientation-rotate90"></a>`Rotate90` | 2 | A rotation of +90 degrees (`90`). |
| <a id="eleris-xisfnet-xisfimageorientation-rotate90flip"></a>`Rotate90Flip` | 3 | A rotation of +90 degrees, then a horizontal flip (`90;flip`). |
| <a id="eleris-xisfnet-xisfimageorientation-rotateminus90"></a>`RotateMinus90` | 4 | A rotation of -90 degrees (`-90`). |
| <a id="eleris-xisfnet-xisfimageorientation-rotateminus90flip"></a>`RotateMinus90Flip` | 5 | A rotation of -90 degrees, then a horizontal flip (`-90;flip`). |
| <a id="eleris-xisfnet-xisfimageorientation-rotate180"></a>`Rotate180` | 6 | A rotation of 180 degrees (`180`). |
| <a id="eleris-xisfnet-xisfimageorientation-rotate180flip"></a>`Rotate180Flip` | 7 | A rotation of 180 degrees, then a horizontal flip (`180;flip`). |
