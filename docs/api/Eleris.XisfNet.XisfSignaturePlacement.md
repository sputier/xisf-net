# XisfSignaturePlacement Enum

**Namespace:** `Eleris.XisfNet`

Where the `Signature` element of a signed header is.

```csharp
public enum XisfSignaturePlacement : int
```

## Members

| Name | Value | Description |
| --- | ---: | --- |
| <a id="eleris-xisfnet-xisfsignatureplacement-detached"></a>`Detached` | 0 | After the root element, as XISF 1.0 specifies (section 9.5): a detached signature whose reference points to the root element by its `id` attribute. |
| <a id="eleris-xisfnet-xisfsignatureplacement-enveloped"></a>`Enveloped` | 1 | A child of the root element: an enveloped signature, with the enveloped-signature transform. |
