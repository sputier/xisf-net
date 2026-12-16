# XisfSampleFormat Enum

**Namespace:** `Eleris.XisfNet`

The type of the samples of an image (the `sampleFormat` attribute), with the .NET type that reads them.

```csharp
public enum XisfSampleFormat : int
```

## Members

| Name | Value | Description |
| --- | ---: | --- |
| <a id="eleris-xisfnet-xisfsampleformat-uint8"></a>`UInt8` | 0 | 8-bit unsigned integers: [`Byte`](https://learn.microsoft.com/dotnet/api/system.byte). |
| <a id="eleris-xisfnet-xisfsampleformat-uint16"></a>`UInt16` | 1 | 16-bit unsigned integers: [`UInt16`](https://learn.microsoft.com/dotnet/api/system.uint16). |
| <a id="eleris-xisfnet-xisfsampleformat-uint32"></a>`UInt32` | 2 | 32-bit unsigned integers: [`UInt32`](https://learn.microsoft.com/dotnet/api/system.uint32). |
| <a id="eleris-xisfnet-xisfsampleformat-uint64"></a>`UInt64` | 3 | 64-bit unsigned integers: [`UInt64`](https://learn.microsoft.com/dotnet/api/system.uint64). |
| <a id="eleris-xisfnet-xisfsampleformat-float32"></a>`Float32` | 4 | 32-bit IEEE 754 floating point: [`Single`](https://learn.microsoft.com/dotnet/api/system.single). |
| <a id="eleris-xisfnet-xisfsampleformat-float64"></a>`Float64` | 5 | 64-bit IEEE 754 floating point: [`Double`](https://learn.microsoft.com/dotnet/api/system.double). |
| <a id="eleris-xisfnet-xisfsampleformat-complex32"></a>`Complex32` | 6 | Complex numbers of two 32-bit floating point values: [`XisfComplex32`](Eleris.XisfNet.XisfComplex32.md). |
| <a id="eleris-xisfnet-xisfsampleformat-complex64"></a>`Complex64` | 7 | Complex numbers of two 64-bit floating point values: [`Complex`](https://learn.microsoft.com/dotnet/api/system.numerics.complex). |
