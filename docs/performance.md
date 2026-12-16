# Performance

What reading and writing a file costs: time, managed allocations and memory at the peak, measured on realistic files, before and after
the work of issue #28, with the Python [xisf](https://pypi.org/project/xisf/) package as a reference point. The speed of the codecs
themselves (zlib, LZ4, Zstandard, byte shuffling) is a separate subject.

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

Measured and kept as they were: chunks of 4 MiB instead of 1 MiB read no faster (the 1 MiB chunk stays in the cache while it is
swapped or hashed). Computing the checksum on another thread while a block is decompressed was tried and dropped: on this processor the
hashing thread can land on an efficiency core and the read becomes slower.

## Checksums on Windows

On Windows, .NET computes hashes with the system (CNG). On this machine it runs SHA-1 at about 590 MB/s but SHA-256 at about 2.8 GB/s
(SHA-256 is accelerated there, SHA-1 is not); SHA-512 runs at about 470 MB/s. Python, through OpenSSL, runs
SHA-1 at 2 GB/s. Verifying a SHA-1 checksum therefore costs more than reading an uncompressed image: 225 ms for 140 MB. When you write
files with checksums for programs on Windows, prefer `XisfChecksumAlgorithm.Sha256`. On Linux and macOS, .NET uses OpenSSL and SHA-1
is fast.
