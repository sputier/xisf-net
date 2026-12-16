# XisfCompressionCodec Enum

**Namespace:** `Eleris.XisfNet`

The compression codecs of XISF 1.0, written in the `compression` attribute of a data block.

```csharp
public enum XisfCompressionCodec : int
```

## Members

| Name | Value | Description |
| --- | ---: | --- |
| <a id="eleris-xisfnet-xisfcompressioncodec-none"></a>`None` | 0 | No compression. |
| <a id="eleris-xisfnet-xisfcompressioncodec-zlib"></a>`Zlib` | 1 | zlib (RFC 1950), the deflate algorithm. |
| <a id="eleris-xisfnet-xisfcompressioncodec-lz4"></a>`Lz4` | 2 | LZ4, the fast mode. |
| <a id="eleris-xisfnet-xisfcompressioncodec-lz4hc"></a>`Lz4Hc` | 3 | LZ4 high compression (`lz4hc`): the same format as [`XisfCompressionCodec.Lz4`](#eleris-xisfnet-xisfcompressioncodec-lz4), read as fast, but slower to write and smaller. |
| <a id="eleris-xisfnet-xisfcompressioncodec-zstd"></a>`Zstd` | 4 | Zstandard. |
