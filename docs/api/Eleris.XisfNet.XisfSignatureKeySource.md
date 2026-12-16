# XisfSignatureKeySource Enum

**Namespace:** `Eleris.XisfNet`

Where the key that checked a signature came from.

```csharp
public enum XisfSignatureKeySource : int
```

## Members

| Name | Value | Description |
| --- | ---: | --- |
| <a id="eleris-xisfnet-xisfsignaturekeysource-none"></a>`None` | 0 | No key checked the signature. |
| <a id="eleris-xisfnet-xisfsignaturekeysource-caller"></a>`Caller` | 1 | [`XisfSignatureVerificationOptions.PublicKey`](Eleris.XisfNet.XisfSignatureVerificationOptions.md#eleris-xisfnet-xisfsignatureverificationoptions-publickey), given by the caller. |
| <a id="eleris-xisfnet-xisfsignaturekeysource-certificate"></a>`Certificate` | 2 | An X.509 certificate of `KeyInfo`. |
| <a id="eleris-xisfnet-xisfsignaturekeysource-keyvalue"></a>`KeyValue` | 3 | A `KeyValue` of `KeyInfo`. |
