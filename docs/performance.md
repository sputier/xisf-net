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
