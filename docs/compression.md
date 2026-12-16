# Compression

XISF data blocks can be compressed, with the codecs `zlib`, `lz4`, `lz4hc` and `zstd`, optionally after a byte shuffling step (the `+sh` variants). The library reads all of them and writes all of them, with no native library. A malformed compressed block raises an `XisfCompressionException`, which is an `XisfException`.

## Writing compressed files

Set `Compression` in the `XisfWriteOptions` of the save: it applies to the pixels of every image and to the blocks of the properties (vectors, matrices, long strings).

<!-- example: compression-save -->
```csharp
file.Save("m42.xisf", new XisfWriteOptions { Compression = XisfCompression.Zstd });          // zstd, byte shuffling, default level
file.Save("m42.xisf", new XisfWriteOptions { Compression = new XisfCompression(XisfCompressionCodec.Zlib, Level: 90) });
```
<!-- /example -->

A single image can differ from the file with `XisfImage.Compression`: `image.Compression = XisfCompression.None` stores this image uncompressed whatever the file does, and a codec set on an image applies even when the options of the file have none. The setting is a choice for writing; an image that was read does not carry the compression of the file it came from (its `DataBlock.Compression` tells how it was stored, with the same type: `image.Compression = image.DataBlock?.Compression` writes it the same way, at the default level of the codec, since a file does not record the level). Blocks of unknown elements (an ICC profile, a thumbnail...) are copied as they were read.

`XisfCompression` has three parts:

| Part | Meaning |
| --- | --- |
| `Codec` | `Zlib`, `Lz4`, `Lz4Hc`, `Zstd`, or `None` |
| `Shuffle` | Byte shuffling before compressing (`+sh`). The ready-made `XisfCompression.Lz4`, `Lz4Hc` and `Zstd` turn it on, `XisfCompression.Zlib` does not |
| `Level` | 1 to 100, or `null` for the default level of the codec |

A block that does not get smaller is written uncompressed, with no `compression` attribute, so asking for compression never makes a file larger (apart from the time spent trying). Shuffling has no effect on data of 1-byte items, and then the plain codec is written.

### Choosing a codec

| Codec | Speed to write | Size | Use it for |
| --- | --- | --- | --- |
| `Lz4` | fastest | largest | Files written often, for which time matters more than disk space |
| `Lz4Hc` | slow at high levels | between LZ4 and zstd | Files read by software that supports LZ4 only; reading is as fast as `Lz4` |
| `Zstd` | fast to medium | small | The best general choice |
| `Zlib` | slow | small | Maximum compatibility: every XISF reader supports it |

Byte shuffling nearly always helps with 16-bit, 32-bit and floating point pixels and costs little: keep it on for those, as PixInsight does. The software that reads the file must support the codec: the reader of the specification supports all four, but some readers support only some of them, so use `Zlib` when the file goes to unknown software.

### Levels

The level is on the codec-independent scale of XISF (1 for the fastest, 100 for the smallest output). It is mapped linearly onto the range of each codec and rounded:

| Codec | Range of the codec | Default (no level) | Level 1 | Level 50 | Level 100 |
| --- | --- | --- | --- | --- | --- |
| `Zlib` | 1 to 9 | 6 | 1 | 5 | 9 |
| `Lz4Hc` | 1 to 12 | 9 | 1 | 6 | 12 |
| `Zstd` | 1 to 9 | 3 | 1 | 5 | 9 |
| `Lz4` | none | none | the level is ignored | | |

The compression is recorded in the metadata of the file: `XISF:CompressionCodecs` (the codecs of the blocks that were compressed, such as `zstd+sh`) and, when the compressed blocks share one codec and one level and the codec has levels, `XISF:CompressionLevel` on the scale of 1 to 100. The default level of a codec is recorded as its equivalent on that scale (63 for zlib, 73 for lz4hc, 26 for zstd).

### Sub-blocks

A block over 1 GiB is divided into compression sub-blocks, each compressed on its own and listed in the `subblocks` attribute (`compressed,uncompressed:...`). A sub-block that does not get smaller is stored as it is; its two sizes are then equal. With byte shuffling, the whole block is shuffled first and the shuffled bytes are then divided, at multiples of the item size, as the specification says.

## Reading compressed files

All the codecs of XISF 1.0 are read, with or without `+sh`, in one piece or in sub-blocks:

- The `compression` attribute is `codec:uncompressed-size` or `codec+sh:uncompressed-size:item-size`; the item size of a shuffled block is the size of a sample (an image) or of an element (a vector or a matrix). An item size of 1 to 1024 is accepted; when the block is not a multiple of the item size, the trailing bytes are not shuffled, as in PixInsight.
- Sub-blocks may have any layout. A sub-block whose compressed and uncompressed sizes are equal is stored uncompressed (revision 2 of the specification, section 10.6.1); so is a block without `subblocks` attribute whose stored size equals its uncompressed size, which is one sub-block. Older writers could compress a sub-block to that very size, so for `zlib` and `zstd`, whose data can be recognized, the data is decoded first and copied if it does not decode; an `lz4` sub-block of equal sizes is always copied.
- The shuffling is undone once the sub-blocks are joined.
- The `compression` and `subblocks` attributes of an embedded block are on its `Data` child element (section 10.6), where the writer puts them; on the element of the block, they are read too.
- The `compression` attribute names the codec of the whole block. A codec that XISF 1.0 does not define makes the data of its block unavailable (`XisfCompressionException` when the pixels are read), not the file: the rest is read, and a save copies the block as it was stored.

### Untrusted files

A compressed block is checked before anything is allocated for it: the uncompressed size it announces must be possible for the codec and the compressed size (a decompression bomb is refused with an `XisfCompressionException`), and must not exceed `MaxBlockSize` (`XisfLimitExceededException`). The most a codec can expand data is:

| Codec | Largest uncompressed size for `n` compressed bytes |
| --- | --- |
| `zlib` | about 1032 times `n` |
| `lz4`, `lz4hc` | 255 times `n` |
| `zstd` | 32768 times `n`, plus 128 KiB (a run-length block of 4 bytes stands for 128 KiB) |

These are theoretical bounds, not plausibility checks. `MaxDecompressionRatio` (1000 by default) is the plausibility check: a block of more than 16 MiB once decompressed may not announce more than 1000 times its stored size (an `XisfLimitExceededException`). A small file can still announce a size up to that, which is allocated before the data is decoded. For files you do not control, read with `XisfReadOptions.Untrusted`, which also lowers `MaxBlockSize` (see [Files you do not control](untrusted-files.md)).

Data that does not decode to exactly the announced size, in any codec, is an `XisfCompressionException`; so is a Zstandard frame whose content size differs from the announced size. A stored checksum is verified on the compressed bytes.

## How the codecs are implemented

The codecs are written in C#, from their specifications, and are internal: they are used through `XisfWriteOptions.Compression` and the reading of blocks, not called directly. They are described here for reference.

### Byte shuffling

The `+sh` variants of the XISF codecs shuffle the bytes of a block before compressing it. For items of `n` bytes, all the first bytes of the items come first, then all the second bytes, and so on. Numeric data such as 16-bit or 32-bit pixels then has long runs of similar bytes, which compress better.

- Any item size is supported (1, 2, 4, 8 and 16 in practice).
- When the block length is not a multiple of the item size, the trailing bytes that do not make a whole item are copied as they are.
- Shuffling and unshuffling work on spans and need an output buffer of the same length as the input.
- Items of 2, 4 and 8 bytes are shuffled with vector instructions (SSSE3 and SSE2 on x86-64, AdvSimd on 64-bit Arm), several GB/s; other sizes go through a scalar path that works on cache-sized tiles. See [Performance](performance.md).

### LZ4 and LZ4HC

XISF stores raw [LZ4 blocks](https://github.com/lz4/lz4/blob/dev/doc/lz4_Block_format.md), without the LZ4 frame, and the uncompressed size comes from the XISF header.

- **Decoder.** It needs the exact uncompressed size. It is written for untrusted input: a truncated block, a match offset of 0 or pointing before the start of the output, a match or a literal run that would cross the end of the input or of the output, and an output size that differs from the announced one all raise an `XisfCompressionException`. Nothing is read or written outside the buffers.
- **Fast encoder.** A single-probe hash search, for speed. In data without matches the search step grows by one byte every 64 failed searches, as in the reference encoder, so that noisy data costs little without skipping the matches that follow it.
- **LZ4HC encoder.** Hash chains and lazy matching, with levels 1 (fastest) to 12 (smallest, slowest); the usual level is 9.
- **Compatibility.** Both encoders respect the end of block rules (the last 5 bytes are literals, the last match starts at least 12 bytes before the end), so their output can be read by any LZ4 block decoder. The decoder accepts any valid block, whatever the encoder.
- **Incompressible data.** The output of the encoders is bounded by the worst case for incompressible data; the block is stored uncompressed when the result is not smaller.

### Zstandard

XISF stores Zstandard data as complete frames ([RFC 8878](https://www.rfc-editor.org/rfc/rfc8878)); the uncompressed size comes from the XISF header. The codec is written from the RFC, with no native library.

- **Decoder.** It decodes every frame of a block into a buffer of the announced size. It reads all of the format: every frame header variant (content size on 0 to 8 bytes, single segment or window descriptor), raw, RLE and compressed blocks, raw, RLE and Huffman literals (one or four streams, tree weights written directly or compressed with FSE, treeless blocks that reuse the previous tree), the predefined, RLE, FSE and repeat modes of the sequence tables, repeat offsets, the XXH64 content checksum, several frames one after the other and skippable frames.
- **Dictionaries.** A frame that needs a dictionary (a dictionary ID other than 0) is refused with an `XisfCompressionException` that gives the ID: XISF does not use dictionaries.
- **Untrusted input.** Corrupt or truncated data, a checksum that does not match, a content size that differs from the blocks, a match offset before the start of the frame, a table or a Huffman tree that is not valid, and output that would not fit in the buffer all raise an `XisfCompressionException` with the reason. Nothing is read or written outside the buffers, and the memory used does not depend on sizes declared in the data: a frame that declares more than the buffer holds is refused before decoding, and a frame never writes past the size it declares. Like libzstd, the decoder is lenient on two limits that do not affect safety: in a frame with a window descriptor, match offsets are checked against the start of the frame rather than the window size, and in a single-segment frame blocks may be up to 128 KiB whatever the content size (the content size is still checked at the end).
- **Encoder.** It writes one frame with the content size in its header. Levels go from 1 (fastest) to 9 (smallest), 3 by default. Matches are found with the strategies of libzstd for the same level: the repeat offsets are tried first, then one hash table (levels 1 and 2), two hash tables of 8-byte and 5-byte sequences (levels 3 and 4), or hash chains searched 8 to 32 deep (levels 5 to 9, with a lazy search one or two bytes ahead from level 6); the tables are sized to stay in the processor caches, and in data without matches the search step grows. The compression ratios are within a fraction of a percent of libzstd at the same level ([Performance](performance.md)); sequences are coded with the predefined FSE tables or, from level 2, with tables fitted to each block when they are smaller; literals are Huffman-coded when that is smaller. A block that does not shrink is stored raw, a block of one repeated byte as an RLE block.
- **Window.** Inputs up to the window of the level (512 KiB at level 1, 2 MiB at levels 3 to 8, 4 MiB at level 9) are written as a single segment; larger ones get a window descriptor and matches stay within the window, so that streaming decoders need at most 4 MiB, below the 8 MiB RFC 8878 recommends.
- **Compatibility.** The tests decode frames written by libzstd (the reference implementation) at levels -7 to 22, with long distance matching, small windows, all its match strategies, checksums and without a content size, and check that libzstd decodes the frames of every level of the encoder.
- **Incompressible data.** The output is bounded by the input plus the frame and block headers (raw blocks); the block is stored uncompressed when the result is not smaller.
