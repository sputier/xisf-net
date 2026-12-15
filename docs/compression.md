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

## Zstandard

XISF stores Zstandard data as complete frames ([RFC 8878](https://www.rfc-editor.org/rfc/rfc8878)); the uncompressed size comes from the XISF header. The codec is written from the RFC, with no native library.

- **Decoder.** `ZstdDecoder.Decompress(source, destination)` decodes every frame of `source` into `destination` and returns the number of bytes written. It reads all of the format: every frame header variant (content size on 0 to 8 bytes, single segment or window descriptor), raw, RLE and compressed blocks, raw, RLE and Huffman literals (one or four streams, tree weights written directly or compressed with FSE, treeless blocks that reuse the previous tree), the predefined, RLE, FSE and repeat modes of the sequence tables, repeat offsets, the XXH64 content checksum, several frames one after the other and skippable frames.
- **Dictionaries.** A frame that needs a dictionary (a dictionary ID other than 0) is refused with an `XisfCompressionException` that gives the ID: XISF does not use dictionaries.
- **Untrusted input.** Corrupt or truncated data, a checksum that does not match, a content size that differs from the blocks, a match offset before the start of the frame, a table or a Huffman tree that is not valid, and output that would not fit in `destination` all raise an `XisfCompressionException` with the reason. Nothing is read or written outside the buffers, and the memory used does not depend on sizes declared in the data: a frame that declares more than `destination` holds is refused before decoding. Like libzstd, the decoder is lenient on two limits that do not affect safety: in a frame with a window descriptor, match offsets are checked against the start of the frame rather than the window size, and in a single-segment frame blocks may be up to 128 KiB whatever the content size (the content size is still checked at the end).
- **Encoder.** `ZstdEncoder.Compress(source, level, checksum)` writes one frame with the content size in its header and, optionally, the content checksum. Levels go from 1 (fastest) to 9 (smallest), 3 by default. Matches are found with hash chains (the repeat offsets are tried first, the chain depth grows with the level, from level 3 a lazy search looks one or two bytes ahead); sequences are coded with the predefined FSE tables or, from level 2, with tables fitted to each block when they are smaller; literals are Huffman-coded when that is smaller. A block that does not shrink is stored raw, a block of one repeated byte as an RLE block.
- **Window.** Inputs up to the window of the level (512 KiB at level 1, 8 MiB at levels 8 and 9) are written as a single segment; larger ones get a window descriptor and matches stay within the window, so that streaming decoders need at most 8 MiB, the limit RFC 8878 recommends.
- **Compatibility.** The tests decode frames written by libzstd (the reference implementation) at levels -7 to 22, with long distance matching, small windows, all its match strategies, checksums and without a content size, and check that libzstd decodes the frames of every level of the encoder.
- **Output buffer.** `ZstdEncoder.GetMaxCompressedLength(inputLength)` is enough for any input (raw blocks plus the frame and block headers).
