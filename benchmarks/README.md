# Eleris.XisfNet benchmarks

[BenchmarkDotNet](https://benchmarkdotnet.org) projects. Always run them in **Release** and, for stable numbers, with nothing else heavy
running on the machine. The figures and the method are in [docs/performance.md](../docs/performance.md).

| Project | What it measures | Data |
|---|---|---|
| `Eleris.XisfNet.Benchmarks` | The codecs: LZ4, LZ4HC, Zstandard, zlib and byte shuffling, alone and on the block path of the reader and the writer; throughput, allocations and compression ratio, with native references (liblz4, libzstd, zlib) | Pixels of a real PixInsight master light (or a synthetic one), a synthetic raw frame, random and repetitive bytes |
| `Eleris.XisfNet.Benchmarks.IO` | Reading and writing files: open and read pixels, whole reads, channels, rows, saves (monolithic, distributed, asynchronous), copies of a file, the XML header alone; time, allocations and peak working set | Synthetic images written once by the library, and optionally a real PixInsight file |

## Eleris.XisfNet.Benchmarks.IO

The synthetic files (a UInt16 mono frame of 6248 x 4176 and a Float32 RGB master of 4144 x 2822, uncompressed, zlib and zstd+sh, with and
without SHA-1 checksums, about 1 GB in all) are written the first time they are needed, in `XISFNET_BENCH_DATA` (by default
`%TEMP%/xisfnet-bench`). Writing the compressed ones takes a few minutes. A real file can be added with `XISFNET_BENCH_SAMPLE`; it is only
read, never written. Without it, the real-file benchmarks read a synthetic file with a header of the same size (1.2 MB).

```powershell
$env:XISFNET_BENCH_DATA = "D:\xisf-bench"                      # optional
$env:XISFNET_BENCH_SAMPLE = "D:\images\masterLight_OH_RGB.xisf"  # optional

# everything (about an hour)
dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks.IO -- --filter "*"

# one class, quicker and less accurate
dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks.IO -- --filter "*ReadBenchmarks*" --job short

# peak working set: each operation once, in its own process; only those whose name holds every word given
dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks.IO -- --peak read Rgb32
```

| Class | Operations |
|---|---|
| `ReadBenchmarks` | `Open` + `ReadPixels` (planar, normal, async), `Read` and `ReadAsync` of the whole file, `ReadChannel`, `ReadRows` of 256 rows; per image, codec and checksum |
| `WriteBenchmarks` | `Save`, `SaveAsync` and `SaveDistributed` of an image in memory, and `Open` + `Save` (a copy that streams the pixels); uncompressed, with and without a checksum |
| `RealFileBenchmarks` | `Open` of a file with a 1.2 MB header (the header alone), and the read and copy of a real master light |

The peak mode prints a Markdown table: the time of one run (including the first-call compilation, so slower than BenchmarkDotNet's), the
managed bytes allocated, and the highest working set seen during the operation (sampled every millisecond) minus the working set before
it. The compressed saves are measured only there: they take seconds, the time of the codec. `open-bands` reads a whole channel 256 rows
at a time, the case of the cost of a compressed block read by rows (#47).

Results (Markdown, CSV, HTML) are written to `BenchmarkDotNet.Artifacts/` in the directory you run from; it is not committed.

## Against the Python xisf package

`Eleris.XisfNet.Benchmarks.IO/comparison/bench_python_xisf.py` runs the same reads and saves with the [xisf](https://pypi.org/project/xisf/)
package, on the files written by the .NET benchmarks:

```powershell
pip install xisf numpy lz4 zstandard
python benchmarks/Eleris.XisfNet.Benchmarks.IO/comparison/bench_python_xisf.py $env:XISFNET_BENCH_DATA $env:XISFNET_BENCH_SAMPLE
```

## Eleris.XisfNet.Benchmarks

| Class | What it measures |
|---|---|
| `Lz4Benchmarks` | LZ4 encoder and decoder, 1 MiB, 16 MiB and the full image |
| `Lz4HcBenchmarks` | LZ4HC encoder, levels 1, 3, 6, 9 and 12 |
| `ZstdCompressBenchmarks` | Zstandard encoder, levels 1 to 9 |
| `ZstdDecompressBenchmarks` | Zstandard decoder, on frames of levels 1, 3 and 9, with and without the content checksum |
| `ZlibBenchmarks` | zlib (the deflate of the runtime) through the codec of the library, levels 1, 6 and 9 |
| `ShuffleBenchmarks` | Byte shuffling and unshuffling, item sizes 2, 4, 8, 16 and 3 |
| `BlockBenchmarks` | The block path of the writer and the reader (shuffle + compress, decompress + unshuffle), default levels |

### Data

Four kinds of data, built deterministically by `BenchmarkSupport.cs`, in three sizes (1 MiB, 16 MiB, and `Full`: 140,332,416 bytes):

* `Float32Rgb`: the pixels of a PixInsight master light, 4144 x 2822 x 3 Float32. The real file
  `temp/samples/masterLight_OH_RGB.xisf` is read when it is found above the program directory (or named by the
  `XISFNET_BENCH_SAMPLE` environment variable); otherwise a synthetic image of the same geometry is used (sky gradient, stars,
  Gaussian noise). The file is only read. The smaller sizes are its first bytes.
* `UInt16Raw`: a synthetic one-shot-colour raw frame, 12-bit values in 16 bits, Bayer pattern, bias, sky, shot and read noise, stars.
* `Random`: random bytes, which do not compress.
* `Repetitive`: a 1000-byte text repeated, one byte in 997 changed.

The codecs get the data as the library gives it to them by default: shuffled by item (`+sh`) for the pixel data.

### Running

```powershell
# one class (each class takes from a few minutes to about an hour)
dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks -- --filter "*Lz4Benchmarks*"

# a quick, less accurate pass
dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks -- --filter "*ShuffleBenchmarks*" --job short

# what exists
dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks -- --list flat

# two versions side by side (as in docs/performance.md): fewer iterations, in process (BenchmarkDotNet cannot build one of two
# copies of this project under one directory)
$env:XISFNET_BENCH_ITERATIONS = "6"; $env:XISFNET_BENCH_IN_PROCESS = "1"

# the compression ratio of every codec and level (no timing)
dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks -- ratios MiB16
```

Results (Markdown, CSV, HTML) are written to `BenchmarkDotNet.Artifacts/` in the directory you run from; it is ignored by git.

### Reading the numbers

* `MB/s` is the throughput of the uncompressed data in 10^6 bytes per second, for compression and decompression alike, the unit
  the LZ4 and Zstandard projects use.
* `Allocated` is the managed memory allocated per operation. The codec classes write into buffers allocated once, so they show the
  allocations of the codec itself; `BlockBenchmarks` includes the arrays the block path returns.

### Native references

`reference/` measures the same data with native libraries, for context (they are not dependencies of the library):

```powershell
dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks -- dump temp/bench-data MiB16
python benchmarks/reference/bench_native.py temp/bench-data MiB16      # liblz4, libzstd, zlib, numpy shuffle (pip install lz4 zstandard numpy)
node benchmarks/reference/bench_node_zstd.mjs temp/bench-data MiB16    # the libzstd of Node.js
```
