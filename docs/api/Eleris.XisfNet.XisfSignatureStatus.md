# XisfSignatureStatus Enum

**Namespace:** `Eleris.XisfNet`

The outcome of the verification of a signature.

```csharp
public enum XisfSignatureStatus : int
```

## Members

| Name | Value | Description |
| --- | ---: | --- |
| <a id="eleris-xisfnet-xisfsignaturestatus-notsigned"></a>`NotSigned` | 0 | The header has no signature. |
| <a id="eleris-xisfnet-xisfsignaturestatus-valid"></a>`Valid` | 1 | Every reference and the signature value were checked and match, the data blocks outside the header have checksums that the reading verifies, and the key was trusted: given by the caller, or accepted by [`XisfSignatureVerificationOptions.TrustValidator`](Eleris.XisfNet.XisfSignatureVerificationOptions.md#eleris-xisfnet-xisfsignatureverificationoptions-trustvalidator). |
| <a id="eleris-xisfnet-xisfsignaturestatus-untrusted"></a>`Untrusted` | 2 | The signature checks with a key the file carries, but nothing said that key is trusted: anyone can sign a header with a key of their own. |
| <a id="eleris-xisfnet-xisfsignaturestatus-invalid"></a>`Invalid` | 3 | The header, the signature or the data blocks do not match: the file was changed after it was signed, or the key is wrong. |
| <a id="eleris-xisfnet-xisfsignaturestatus-cannotverify"></a>`CannotVerify` | 4 | The signature could not be checked: an algorithm or transform the library does not implement, no usable key, a malformed `Signature` element. |
