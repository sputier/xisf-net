"""The same operations as the I/O benchmarks of Eleris.XisfNet, with the Python xisf package, as a reference point.

    pip install xisf numpy lz4 zstandard
    python bench_python_xisf.py <data directory> [real file]

The data directory is the one of the .NET benchmarks (XISFNET_BENCH_DATA): run them once first, they write the synthetic files.
Each operation runs once to warm up, then five times; the median is printed in milliseconds, with the peak of the traced Python
allocations (tracemalloc, which numpy reports to) of one more run, in MB.
"""
import gc
import os
import statistics
import sys
import time
import tracemalloc

import numpy as np
from xisf import XISF

RUNS = 5


def measure(name, operation):
    operation()
    times = []
    for _ in range(RUNS):
        gc.collect()
        start = time.perf_counter()
        result = operation()
        times.append((time.perf_counter() - start) * 1000)
        del result
    gc.collect()
    tracemalloc.start()
    result = operation()
    _, peak = tracemalloc.get_traced_memory()
    tracemalloc.stop()
    del result
    print(f"| {name} | {statistics.median(times):.0f} | {peak / 1e6:.0f} |", flush=True)


def read_pixels(path, n=0):
    # Planar files are returned as (channels, height, width), their order in the file: no conversion, as ReadPixels(Planar).
    return np.array(XISF(path).read_image(n, data_format="channels_first"))


def main():
    data = sys.argv[1]
    real = sys.argv[2] if len(sys.argv) > 2 else None
    out = os.path.join(data, "python-out.xisf")
    print("| Operation | Time (ms) | Peak traced (MB) |")
    print("|---|---:|---:|")
    for set_name in ("Mono16", "Rgb32"):
        for codec in ("None", "Zlib", "Lz4Sh", "ZstdSh"):
            for checksum in ("nosum", "sha1"):
                path = os.path.join(data, f"{set_name}-{codec}-{checksum}.xisf")
                if not os.path.exists(path):
                    continue
                measure(f"open-pixels:{set_name}:{codec}:{checksum}", lambda: XISF(path).read_image(0, data_format="channels_first"))
        pixels = read_pixels(os.path.join(data, f"{set_name}-None-nosum.xisf"))
        for codec, args in (("None", {}), ("Zlib", {"codec": "zlib"}), ("Lz4Sh", {"codec": "lz4", "shuffle": True}),
                            ("ZstdSh", {"codec": "zstd", "shuffle": True})):
            for checksum in ("nosum", "sha1"):
                measure(f"save:{set_name}:{codec}:{checksum}",
                        lambda: XISF.write(out, pixels, pixel_storage="planar", checksum="sha-1" if checksum == "sha1" else None, **args))
    if real:
        measure("real-open", lambda: XISF(real).get_images_metadata())
        measure("real-open-pixels", lambda: [XISF(real).read_image(i, data_format="channels_first") for i in range(3)])
    if os.path.exists(out):
        os.remove(out)


if __name__ == "__main__":
    main()
