# Eleris.XisfNet benchmarks

[BenchmarkDotNet](https://benchmarkdotnet.org) projects. Always run them in **Release** and, for stable numbers, with nothing else heavy
running on the machine. The figures and the method are in [docs/performance.md](../docs/performance.md).

| Project | What it measures | Data |
|---|---|---|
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
it. The compressed saves are measured only there: they take seconds, the time of the codec.

Results (Markdown, CSV, HTML) are written to `BenchmarkDotNet.Artifacts/` in the directory you run from; it is not committed.

## Against the Python xisf package

`Eleris.XisfNet.Benchmarks.IO/comparison/bench_python_xisf.py` runs the same reads and saves with the [xisf](https://pypi.org/project/xisf/)
package, on the files written by the .NET benchmarks:

```powershell
pip install xisf numpy lz4 zstandard
python benchmarks/Eleris.XisfNet.Benchmarks.IO/comparison/bench_python_xisf.py $env:XISFNET_BENCH_DATA $env:XISFNET_BENCH_SAMPLE
```
