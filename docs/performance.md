# Performance

What reading and writing a file costs: time, managed allocations and memory at the peak, measured on realistic files, before and after
the work of issue #28, with the Python [xisf](https://pypi.org/project/xisf/) package as a reference point. The speed of the codecs
themselves (zlib, LZ4, Zstandard, byte shuffling) is measured in [Codecs](#codecs).

## Machine and method

| | |
|---|---|
| Processor | Intel Core Ultra 7 258V: 4 performance cores and 4 low-power efficiency cores, 8 threads |
| Memory | 32 GB |
| Disk | NVMe SSD |
| System | Windows 11 (10.0.26200), x64 |
| .NET | .NET 10.0.15 runtime, Release build |
| Python | CPython 3.12.10, numpy 2.5, xisf 1.0.1 |

The benchmarks are those of `benchmarks/Eleris.XisfNet.Benchmarks.IO` (see `benchmarks/README.md` in the repository):

* **Files.** A UInt16 monochrome frame of 6248 x 4176 (52 MB, a sky background with noise and stars) and a Float32 RGB master of
  4144 x 2822, planar (140 MB, as PixInsight writes an integration), each stored uncompressed, with zlib and with zstd+sh, with and without
  a SHA-1 checksum. A real PixInsight master light, three Float32 RGB images of 4144 x 2822 with a 1.2 MB XML header (422 MB), is read as
  well. LZ4 is left out: it finds nothing to compress in noisy pixels, and the writer then stores the block uncompressed.
* **Time and allocations.** BenchmarkDotNet, `--job short --inProcess` (3 warm-up and 3 measured iterations), with its memory
  diagnoser. The files are in the system cache: the figures are those of the library and the memory, not of the disk, except for the
  saves, which flush the file to the disk before they return.
* **Peak memory.** Each operation once in a fresh process, while a thread samples the working set every millisecond; the figure is the
  highest working set minus the one just before the operation (`--peak` mode).
* **Before and after** were run back to back, with the same benchmark binary built against the library before and after the change.
  Other programs were running on the machine, and the efficiency cores of this processor make runs vary: differences under about 15 %
  are noise.

## Reading

Median times and managed allocations per operation, before and after. `Open + ReadPixels` opens the file and reads the pixels of its
image into a new array; `Read` reads the whole file into memory.

**Float32 RGB, 4144 x 2822, planar (140 MB)**

| Operation | Stored as | Before | After | Allocated before | Allocated after |
|---|---|---:|---:|---:|---:|
| `Open` + `ReadPixels` | uncompressed | 65 ms | 54 ms | 134 MB | 134 MB |
| `Open` + `ReadPixels(Normal)` | uncompressed | 174 ms | 89 ms | 134 MB | 134 MB |
| `Open` + `ReadChannel` | uncompressed | 20 ms | 18 ms | 45 MB | 45 MB |
| `Open` + `ReadRows`, 256 rows | uncompressed | 2.4 ms | 2.1 ms | 4 MB | 4 MB |
| `Read` | uncompressed | 65 ms | 53 ms | 134 MB | 134 MB |
| `ReadAsync` | uncompressed | 85 ms | 65 ms | 268 MB | 134 MB |
| `Open` + `ReadPixels` | uncompressed, SHA-1 | 290 ms | 277 ms | 134 MB | 134 MB |
| `Read` | zstd+sh | 440 ms | 399 ms | 489 MB | 356 MB |
| `ReadAsync` | zstd+sh | 462 ms | 397 ms | 623 MB | 356 MB |
| `Open` + `ReadPixels(Normal)` | zstd+sh | 543 ms | 457 ms | 489 MB | 489 MB |
| `Read` | zlib | 514 ms | 470 ms | 483 MB | 349 MB |
| `ReadAsync` | zlib | 535 ms | 473 ms | 617 MB | 349 MB |

**UInt16 mono, 6248 x 4176 (52 MB)**

| Operation | Stored as | Before | After | Allocated before | Allocated after |
|---|---|---:|---:|---:|---:|
| `Open` + `ReadPixels` | uncompressed | 23 ms | 19 ms | 50 MB | 50 MB |
| `Read` | uncompressed | 23 ms | 19 ms | 50 MB | 50 MB |
| `ReadAsync` | uncompressed | 32 ms | 23 ms | 100 MB | 50 MB |
| `Open` + `ReadPixels` | uncompressed, SHA-1 | 104 ms | 100 ms | 50 MB | 50 MB |
| `Read` | zstd+sh | 238 ms | 228 ms | 172 MB | 122 MB |
| `ReadAsync` | zstd+sh | 246 ms | 234 ms | 222 MB | 122 MB |
| `Read` | zlib | 230 ms | 207 ms | 149 MB | 99 MB |

**The real master light (three images, 422 MB, 1.2 MB header)**

| Operation | Before | After | Allocated before | Allocated after |
|---|---:|---:|---:|---:|
| `Open` (the header alone) | 6.6 ms | 4.8 ms | 4.3 MB | 4.3 MB |
| `Open`, synthetic file with a 1.2 MB header | 5.6 ms | 3.6 ms | 7.7 MB | 7.7 MB |
| `Open` + `ReadPixels` of the three images | 189 ms | 154 ms | 406 MB | 406 MB |
| `Read` | 183 ms | 156 ms | 406 MB | 406 MB |

The other combinations (channels, rows and normal order of compressed blocks, the mono frame with zlib and checksums) move by less
than the noise: their time is that of the codec or of the hash.

## Writing

The saves write to a temporary file, flush it to the disk and move it in place: their time is mostly the disk's.

| Operation | Image | Checksum | Before | After |
|---|---|---|---:|---:|
| `Save` from memory | Float32 RGB | none | 197 ms | 209 ms |
| `Save` from memory | Float32 RGB | SHA-1 | 399 ms | 389 ms |
| `SaveDistributed` from memory | Float32 RGB | SHA-1 | 423 ms | 420 ms |
| `Open` + `Save` (a copy) | Float32 RGB | none | 181 ms | 177 ms |
| `Open` + `Save` (a copy) | Float32 RGB | SHA-1 | 647 ms | 430 ms |
| `Open` + `Save` (a copy) | UInt16 mono | SHA-1 | 261 ms | 173 ms |
| `Open` + `Save` (a copy), real file | 3 x Float32 RGB | none | 542 ms | 507 ms |

A save from memory allocates about 120 KB (the header): the pixels are written from the image's own array. The copy of a file streams
its pixels in 1 MiB chunks (about 170 KB allocated whatever the size). The asynchronous saves take the time of the synchronous ones.

## Memory at the peak

The working set added by one operation, in MB (`--peak` mode). Only the rows that changed are shown; for the others (an uncompressed
`Open` + `ReadPixels`, saves from memory, uncompressed copies) the peak is the size of the result, or a few MB.

| Operation | Image | Stored as | Before | After |
|---|---|---|---:|---:|
| `Read` | Float32 RGB | zstd+sh | 525 | 384 |
| `Read` | Float32 RGB | zlib | 516 | 375 |
| `ReadAsync` | Float32 RGB | uncompressed | 290 | 149 |
| `ReadAsync` | Float32 RGB | zstd+sh | 667 | 385 |
| `Read` | UInt16 mono | zstd+sh | 193 | 140 |
| `ReadAsync` | UInt16 mono | uncompressed | 113 | 61 |
| `Open` + `Save` with zlib (a copy) | Float32 RGB | zlib | 883 | 742 |
| `Open` + `Save` with zlib (a copy) | UInt16 mono | zlib | 254 | 200 |

What remains above the size of the image is the codec's: reading a compressed block holds its stored bytes, the decompressed bytes
and, for `+sh`, the unshuffled ones; `Open` + `ReadPixels` of a compressed block then copies them into the array returned. Compressing
holds the shuffled bytes and the compressed output.

### Rows of a compressed block

Reading an image band by band (`ReadRows`, 256 rows of the last channel at a time, the whole channel) used to decompress the whole
block for every band, so that the time and the memory allocated grew with the number of bands (`--peak open-bands`, no checksum
unless said; the 140 MB image is read in 12 bands, the 52 MB one in 17):

| Operation | Image | Stored as | Time before | Time after | Allocated before | Allocated after | Peak before | Peak after |
|---|---|---|---:|---:|---:|---:|---:|---:|
| bands, `ReadRows` | UInt16 mono | uncompressed | 72 ms | 74 ms | 52 MB | 52 MB | 10 | 10 |
| bands, `ReadRows` | UInt16 mono | zlib | 3306 ms | 265 ms | 1814 MB | 156 MB | 487 | 164 |
| bands, `ReadRows` | UInt16 mono | zstd+sh | 918 ms | 156 ms | 2241 MB | 181 MB | 670 | 193 |
| bands, `ReadRows` | Float32 RGB | uncompressed | 63 ms | 63 ms | 47 MB | 47 MB | 20 | 20 |
| bands, `ReadRows` | Float32 RGB | zlib | 5698 ms | 510 ms | 4443 MB | 413 MB | 1006 | 422 |
| bands, `ReadRows` | Float32 RGB | zstd+sh | 1866 ms | 284 ms | 4512 MB | 419 MB | 2122 | 430 |
| bands, `ReadRows` | Float32 RGB | zlib, SHA-1 | 6086 ms | 713 ms | 4443 MB | 413 MB | 1006 | 424 |
| bands, `ReadRowsAsync` | Float32 RGB | zlib | 9276 ms | 603 ms | 4448 MB | 415 MB | 2123 | 425 |
| bands, `ReadRowsAsync` | Float32 RGB | zstd+sh | 2078 ms | 322 ms | 4517 MB | 421 MB | 2131 | 432 |

The time after is about that of decoding the block once (`Open` + one `ReadRows` of the same image takes 606 ms for zlib and 316 ms
for zstd+sh, first-call compilation included). The peak is now the decoded block, kept, and the stored bytes while it is decoded. A single `ReadRows` is unchanged (it decodes the block, keeps nothing
but a weak reference). Files whose writer divides the block into sub-blocks (this library does above 1 GiB) read only the sub-blocks
that cover the rows: the memory is one sub-block, and the time of a read of a few rows no longer depends on the size of the block.

## Against the Python xisf package

The same files read and written with the Python [xisf](https://pypi.org/project/xisf/) package 1.0.1 (numpy, zlib, zstandard), by
`comparison/bench_python_xisf.py`: median of five runs after one to warm up. `XISF.read_image` returns a read-only view on the bytes
read, the planar order kept (`channels_first`), without the copy into an array of its own that the .NET methods return; `Read` of the
real file is given with that copy (`np.array`). These runs had other programs beside them and varied by up to two times from one run to
the next: they place the two libraries, no more.

| Operation | Image | Stored as | Python xisf | Eleris.XisfNet, after |
|---|---|---|---:|---:|
| open and read the pixels | UInt16 mono | uncompressed | 31 ms | 19 ms |
| open and read the pixels | UInt16 mono | uncompressed, SHA-1 | 65 ms | 100 ms |
| open and read the pixels | UInt16 mono | zlib | 296 ms | 225 ms |
| open and read the pixels | UInt16 mono | zstd+sh | 334 ms | 233 ms |
| open and read the pixels | Float32 RGB | uncompressed | 282 ms | 54 ms |
| open and read the pixels | Float32 RGB | uncompressed, SHA-1 | 560 ms | 277 ms |
| open and read the pixels | Float32 RGB | zlib | 2 507 ms | 498 ms |
| open and read the pixels | Float32 RGB | zstd+sh | 2 752 ms | 423 ms |
| save, uncompressed | UInt16 mono | none | 490 ms | 77 ms |
| save, uncompressed | Float32 RGB | none | 1 483 ms | 209 ms |
| save, uncompressed | Float32 RGB | SHA-1 | 1 812 ms | 389 ms |
| open, the header alone | real file | | 81 ms | 4.8 ms |
| read the three images | real file | | 1 834 ms (views), 3 350 ms (copies) | 154 ms |

Where Python comes out ahead, it is on SHA-1 on Windows (see below): it hashes with OpenSSL. The peak memory of a Python read is about
the same as the .NET one: the stored bytes, then the decompressed bytes, which the view returned keeps.

## What changed

* **Uncompressed pixels are read straight into the array returned**, chunk by chunk, instead of through a buffer and a copy, when they
  are stored in the order asked for (or one channel of a planar image, or rows of it). The byte order of a big-endian block is fixed on
  each chunk while it is in the processor cache, not in a pass over the whole image at the end.
* **Planar to normal and normal to planar**, and the channels of a normal image, are placed with running indices instead of a division
  and a modulo per sample: twice as fast.
* **`ReadAsync`, `ReadPixelsAsync` on a file opened for reading, and asynchronous saves of such a file** no longer read the image into a
  typed array and then copy it into an array of bytes: they fill the array of bytes directly. The peak memory of `ReadAsync` is halved.
* **A decompressed block is the pixels.** `Read` (and a save that needs the pixels of a compressed file) keeps the array the codec
  returns, its byte order fixed in place, instead of copying it into another one.
* **Checksums are computed as the block is read**, chunk by chunk, not in a second pass over it once it is in memory. The array the
  stored bytes are read into is not cleared first (`GC.AllocateUninitializedArray`): every byte of it is written, or the read fails and
  the array is dropped.
* **The XML header is parsed in one pass.** `MaxXmlDepth` used to be checked by a first pass that read the whole header; it is now
  checked by the reader that builds the tree, as it reaches each node.
* **Copying a file with checksums** (`Open` then `Save` with the same algorithm) verifies the checksum of each block once, while reading
  it through, and writes that digest, instead of verifying it and computing the same digest again. The digest is reused only when it
  was verified during the save, so it always describes the bytes copied.

* **Rows of a compressed block** are decoded by unit (a sub-block, or the block) and the last unit is kept once it is requested twice,
  so reading a compressed image band by band takes the time of decoding it once instead of once per band (see above).

Measured and kept as they were: chunks of 4 MiB instead of 1 MiB read no faster (the 1 MiB chunk stays in the cache while it is
swapped or hashed). Computing the checksum on another thread while a block is decompressed was tried and dropped: on this processor the
hashing thread can land on an efficiency core and the read becomes slower.

## Checksums on Windows

On Windows, .NET computes hashes with the system (CNG). On this machine it runs SHA-1 at about 590 MB/s but SHA-256 at about 2.8 GB/s
(SHA-256 is accelerated there, SHA-1 is not); SHA-512 runs at about 470 MB/s. Python, through OpenSSL, runs
SHA-1 at 2 GB/s. Verifying a SHA-1 checksum therefore costs more than reading an uncompressed image: 225 ms for 140 MB. When you write
files with checksums for programs on Windows, prefer `XisfChecksumAlgorithm.Sha256`. On Linux and macOS, .NET uses OpenSSL and SHA-1
is fast.

## Codecs

The speed of the codecs themselves, before and after the work of issue #27, on the same machine, with libzstd, liblz4 and zlib as
reference points.

### Codec benchmarks

* **Benchmarks.** `benchmarks/Eleris.XisfNet.Benchmarks` (see `benchmarks/README.md` in the repository): BenchmarkDotNet 0.15.8 with
  its memory diagnoser, in process, at high priority, 2 warm-up and 6 measured iterations. The figures are medians, in MB/s of
  uncompressed data (10^6 bytes per second), for compression and decompression alike, as the LZ4 and Zstandard projects count them.
* **Data.** The Float32 RGB pixels of the real master light above (4144 x 2822 x 3, 140 MB), a synthetic UInt16 one-shot-colour raw
  frame (12-bit values, Bayer pattern, sky, noise and stars), random bytes and a repetitive text. A codec gets the data as the library
  gives it by default: shuffled by item (`+sh`) for the pixels. The tables give 16 MiB of data unless they say `Full` (140 MB).
* **Before and after** were run back to back, class by class, with the same benchmark code built against the library before and after
  the change. Other programs were running (builds and benchmarks of other work, and for part of the time an image processing program
  on 3 to 4 cores): differences under about 10 % are noise. A decoder is measured on the frames its own version writes.
* **Native references.** `benchmarks/reference/bench_node_zstd.mjs` measures libzstd 1.5.7 as built into Node.js 26 (its decompression
  goes through the stream machinery of Node, which costs it some speed); `benchmarks/reference/bench_native.py` measures liblz4 1.9.4,
  libzstd through the `zstandard` package, zlib 1.3.1 and numpy, at high priority. The Python bindings allocate a new output for every
  call and were the most disturbed by the other programs: their speeds are lower bounds, and they are given for their compression ratios.

### Compression ratio

Uncompressed size divided by compressed size, 16 MiB of shuffled pixels. The ratios of the library's encoders are now those of the
reference libraries at the same level; the LZ4 encoder used to find almost nothing in shuffled image data.

| Codec | Float32 RGB before | after | reference | UInt16 raw before | after | reference |
|---|---:|---:|---:|---:|---:|---:|
| `lz4` | 0.996 | 1.378 | 1.337 (liblz4) | 0.996 | 1.976 | 1.976 |
| `lz4hc` 9 | 1.470 | 1.470 | 1.472 | 1.979 | 1.979 | 1.982 |
| `zstd` 1 | 1.437 | 1.485 | 1.486 (libzstd) | 2.182 | 2.184 | 2.188 |
| `zstd` 3 (default) | 1.559 | 1.529 | 1.529 | 2.192 | 2.186 | 2.186 |
| `zstd` 5 | 1.564 | 1.555 | 1.561 | 2.211 | 2.186 | 2.186 |
| `zstd` 9 | 1.568 | 1.562 | 1.567 | 2.225 | 2.187 | 2.188 |
| `zlib` 6 | 1.547 | 1.547 | 1.547 (zlib) | 2.187 | 2.187 | 2.187 |

The Zstandard encoder used to search deep hash chains at every level: up to 2 % smaller at levels 3 to 9, for 10 to 100 times the time
(below). It now uses the strategies of libzstd for each level.

### Byte shuffling

MB/s, the whole image (140 MB). numpy is a transposition (`np.ascontiguousarray(a.reshape(-1, n).T)`).

| Item size | Shuffle before | after | Unshuffle before | after |
|---:|---:|---:|---:|---:|
| 2 (UInt16) | 1,949 | 10,897 | 1,926 | 10,298 |
| 4 (UInt32, Float32) | 1,939 | 10,149 | 1,875 | 10,087 |
| 8 (Float64) | 1,737 | 11,663 | 1,351 | 10,399 |
| 16 (Complex64) | 1,198 | 2,655 | 742 | 2,192 |
| 3 (any other size) | 1,974 | 2,890 | 1,906 | 2,547 |

Items of 2, 4 and 8 bytes are shuffled 16 bytes at a time with one byte shuffle (SSSE3 or AdvSimd), and 8-byte items 64 bytes at a
time with SSE2 unpacks; the other sizes go through a scalar loop on tiles of 2048 items that stay in the cache.

### LZ4

MB/s. Before, the encoder found nothing in pixel data (ratio 0.996): its speed was that of a copy, and so was the decoder's.

| Data | Compress before | after | liblz4 | Decompress before | after |
|---|---:|---:|---:|---:|---:|
| Float32 RGB | 16,895 (no compression) | 1,051 | 919 | 16,904 | 4,854 |
| UInt16 raw | 17,098 (no compression) | 10,924 | 318 | 16,965 | 12,798 |
| Random | 17,021 | 11,810 | 207 | 16,787 | 16,887 |
| Repetitive | 7,978 | 7,714 | 902 | 10,875 | 10,982 |

The figures of liblz4 come from the Python binding, which allocates its output on every call: a lower bound.

### Zstandard

Compression, MB/s, 16 MiB. "Before" stopped at level 6 of the random data: BenchmarkDotNet gave up on an operation of more than 30 seconds.

| Level | Float32 RGB before | after | libzstd | UInt16 raw before | after | libzstd | Random before | after | libzstd |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | 48 | 282 | 869 | 57 | 495 | 1,058 | 35 | 877 | 1,039 |
| 3 (default) | 6.6 | 64 | 248 | 8.4 | 368 | 728 | 4.2 | 407 | 886 |
| 5 | 1.7 | 22 | 111 | 2.4 | 120 | 687 | 1.1 | 110 | 571 |
| 7 | 1.1 | 27 | 50 | 2.6 | 47 | 469 | - | 107 | 538 |
| 9 | 0.8 | 11 | 29 | 3.9 | 82 | 375 | - | 63 | 424 |

On the repetitive text, levels 1 to 4 reach 1,800 to 2,750 MB/s (libzstd: 2,000 to 4,700) and levels 5 to 9 about 200 (libzstd: 500
to 2,000).

Decompression, MB/s, 16 MiB, without and with the content checksum (XXH64).

| Data | Level | Before | After | With checksum, before | after | libzstd (Node) |
|---|---:|---:|---:|---:|---:|---:|
| Float32 RGB | 1 | 740 | 2,784 | 690 | 2,205 | 775 |
| Float32 RGB | 3 | 656 | 1,329 | 609 | 1,173 | 783 |
| Float32 RGB | 9 | 552 | 825 | 519 | 745 | 581 |
| UInt16 raw | 3 | 371 | 985 to 1,546 | 359 | 1,546 | 887 |
| UInt16 raw | 9 | 221 | 943 to 1,555 | 219 | 1,555 | 783 |
| Random | 3 | 10,206 | 10,063 | 5,014 | 5,113 | 1,486 |
| Repetitive | 3 | 9,514 | 7,868 | 4,870 | 4,502 | 1,568 |

The UInt16 rows varied between runs from the low to the high figure (other programs). Random data is stored in raw blocks: its
decoding is a copy, and with the checksum, the hash.

### The block path

What the writer and the reader of the library run for a block, at the default level of each codec, with shuffling, on the whole image
(140 MB): MB/s and managed memory allocated per block (the result included).

| Codec | Image | Write before | after | Read before | after | Allocated, write | read |
|---|---|---:|---:|---:|---:|---:|---:|
| `zstd` 3 | Float32 RGB | 7 | 111 | 475 | 916 | 374 → 355 MB | 268 MB |
| `zstd` 3 | UInt16 raw | 8 | 392 | 297 | 1,455 | 381 → 332 MB | 268 MB |
| `lz4` | Float32 RGB | stored uncompressed | 747 | - | 2,618 | 362 MB | 268 MB |
| `lz4` | UInt16 raw | stored uncompressed | 3,772 | - | 5,454 | 336 MB | 268 MB |
| `lz4hc` 9 | Float32 RGB | 18 | 21 | 770 | 2,729 | 356 MB | 268 MB |
| `lz4hc` 9 | UInt16 raw | 43 | 60 | 1,085 | 4,576 | 336 MB | 268 MB |
| `zlib` 6 | Float32 RGB | 44 | 44 | 528 | 793 | 473 MB | 351 MB |
| `zlib` 6 | UInt16 raw | 61 | 61 | 425 | 564 | 323 MB | 329 MB |

Reading a shuffled block allocates twice the image: the decompressed bytes and the unshuffled ones, which become the pixels. Writing
allocates the shuffled copy, the worst-case output of the codec and the compressed block. zlib is the runtime's (zlib-ng): its speed did
not change; its read is faster because of the unshuffling.

### What changed in the codecs

* **Byte shuffling** is vectorised for 2, 4 and 8-byte items, with a scalar reference implementation kept for the tests, which check
  that both give the same bytes for every length around the vector sizes.
* **LZ4 and Zstandard decoders** copy literals and matches in chunks of 16 or 8 bytes ("wild" copies) when the buffers have room past
  the copy; a helper checks its own bounds before any unchecked access, and the bytes written past a copy are always ahead of the decoder
  and overwritten by what follows. A Zstandard frame never writes past the size it declares.
* **Huffman literals of Zstandard** are decoded five per load of 8 bytes, and the four streams of a block in one interleaved loop;
  the table holds the symbol and the length of each code in one entry.
* **The LZ4 encoder** grows its search step like the reference encoder (one byte every 64 failed searches since the last match);
  it used to grow it in proportion to the distance since the last match, which skipped every match after a few hundred noisy bytes.
* **The Zstandard encoder** uses the strategies of libzstd per level: one hash table (levels 1 and 2), two hash tables of 8-byte and
  5-byte sequences (3 and 4), hash chains searched 8 to 32 deep (5 to 9, lazy matching from level 6). Hashes cover 5 or 6 bytes,
  the tables stay in the processor caches, positions inside matches are hashed sparsely at the fast levels, and the search step grows in
  data without matches. Matches are measured 8 bytes at a time. The Huffman codes are built without a priority queue.
* **Allocations.** Arrays that are entirely written before use (decompressed blocks, shuffled copies, the worst-case outputs of the
  encoders) are not cleared first (`GC.AllocateUninitializedArray`). The pooled literals buffer of the Zstandard decoder is cleared when it
  is rented and when it is returned, so that the bytes a wild copy reads past the literals are never another user's data.
* **XXH64** reads its input without slicing it.

### What remains for the codecs

* Zstandard compression is 2 to 5 times slower than libzstd on pixel data, and more at the high levels of easily compressed data:
  libzstd uses a "row" match finder with SIMD tag comparisons and prefetching where this library follows hash chains.
* LZ4HC was not changed: about 20 to 60 MB/s on pixel data.
* Reading a shuffled block allocates the decompressed bytes and the unshuffled ones; unshuffling in place, or a streaming decoder that
  unshuffles as it goes, would save one copy of the image. The peak working set of `Read` is unchanged by this work (`--peak` mode
  of the I/O benchmarks: 383 MB for the Float32 RGB image in zstd+sh, 140 MB for the UInt16 frame, before and after).
* zlib is the runtime's; its compression copies its output once more than needed (the stream grows, then is copied to an array).
