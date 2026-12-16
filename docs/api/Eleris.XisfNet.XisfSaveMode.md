# XisfSaveMode Enum

**Namespace:** `Eleris.XisfNet`

What a save to a path does when a file already exists there.

```csharp
public enum XisfSaveMode : int
```

## Members

| Name | Value | Description |
| --- | ---: | --- |
| <a id="eleris-xisfnet-xisfsavemode-overwrite"></a>`Overwrite` | 0 | Replace an existing file; create the file otherwise. |
| <a id="eleris-xisfnet-xisfsavemode-createnew"></a>`CreateNew` | 1 | Never replace anything: fail with [`XisfFileExistsException`](Eleris.XisfNet.XisfFileExistsException.md) if something exists at the path, including when it appears while the file is being written. |
