# Compression

XISF data blocks can be compressed, optionally after a byte shuffling step. This page lists the codecs that exist so far. They are internal building blocks (namespace `Eleris.XisfNet.Compression`); the reading and writing API that uses them comes with the data blocks. Blocks compressed with zlib are already read (see [Data blocks](files.md#data-blocks)); a malformed compressed block raises an `XisfCompressionException`, which is an `XisfException`.

## Byte shuffling

The `+sh` variants of the XISF codecs shuffle the bytes of a block before compressing it. For items of `n` bytes, all the first bytes of the items come first, then all the second bytes, and so on. Numeric data such as 16-bit or 32-bit pixels then has long runs of similar bytes, which compress better.

- Any item size is supported (1, 2, 4, 8 and 16 in practice).
- When the block length is not a multiple of the item size, the trailing bytes that do not make a whole item are copied as they are, as PixInsight does.
- Shuffling and unshuffling work on spans and need an output buffer of the same length as the input.

## LZ4 and LZ4HC

XISF stores raw [LZ4 blocks](https://github.com/lz4/lz4/blob/dev/doc/lz4_Block_format.md), without the LZ4 frame, and the uncompressed size comes from the XISF header.

- **Decoder.** It needs the exact uncompressed size. It is written for untrusted input: a truncated block, a match offset of 0 or pointing before the start of the output, a match or a literal run that would cross the end of the input or of the output, and an output size that differs from the announced one all raise an `XisfCompressionException`. Nothing is read or written outside the buffers.
- **Fast encoder.** A single-probe hash search, for speed.
- **LZ4HC encoder.** Hash chains and lazy matching, with levels 1 (fastest) to 12 (smallest, slowest); the usual level is 9.
- **Compatibility.** Both encoders respect the end of block rules (the last 5 bytes are literals, the last match starts at least 12 bytes before the end), so their output can be read by any LZ4 block decoder. The decoder accepts any valid block, whatever the encoder.
- **Output buffer.** Encoders need a destination of at least `MaxCompressedLength(inputLength)` bytes, the worst case for incompressible data. The data is stored uncompressed by the caller when the result is not smaller.
