#!/usr/bin/env python3
"""Native references for the codec benchmarks: liblz4 (lz4 package), libzstd (zstandard package), zlib and numpy byte shuffling.

Not a dependency of the library: the figures give the speed and the ratio that the managed codecs are compared with.

    pip install lz4 zstandard numpy
    dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks -- dump <dir> MiB16
    python benchmarks/reference/bench_native.py <dir> [MiB16] [--json results.json]

The inputs are the files written by the "dump" command: <kind>-<size>.sh.bin (what a codec sees, shuffled by item as the library
does by default) and <kind>-<size>.raw (the data, for shuffling). Each operation is repeated for at least a second (and at least 5
times); the median time is reported, as MB/s of uncompressed data (10^6 bytes per second), with the compression ratio.
"""
from __future__ import annotations

import json
import os
import statistics
import sys
import time
import zlib
from pathlib import Path

import lz4
import lz4.block
import numpy as np
import zstandard

KINDS = ["Float32Rgb", "UInt16Raw", "Random", "Repetitive"]
ITEM_SIZES = {"Float32Rgb": 4, "UInt16Raw": 2, "Random": 1, "Repetitive": 1}


def measure(operation, minimum_seconds: float = 1.0, minimum_runs: int = 5) -> float:
    """Median seconds per call."""
    operation()  # warm-up
    times = []
    start = time.perf_counter()
    while len(times) < minimum_runs or time.perf_counter() - start < minimum_seconds:
        t0 = time.perf_counter()
        operation()
        times.append(time.perf_counter() - t0)
        if len(times) >= 200:
            break
    return statistics.median(times)


def mbps(length: int, seconds: float) -> float:
    return length / seconds / 1e6


def codecs(data: bytes) -> list[dict]:
    n = len(data)
    rows = []

    def add(codec: str, level, compress, decompress):
        compressed = compress()
        assert decompress(compressed) == data, f"{codec} {level} does not round-trip"
        rows.append({
            "codec": codec,
            "level": level,
            "ratio": n / len(compressed),
            "compress_mbps": mbps(n, measure(compress)),
            "decompress_mbps": mbps(n, measure(lambda: decompress(compressed))),
        })

    add("lz4", None, lambda: lz4.block.compress(data, mode="default", store_size=False),
        lambda c: lz4.block.decompress(c, uncompressed_size=n))
    for level in (1, 3, 6, 9, 12):
        add("lz4hc", level, lambda level=level: lz4.block.compress(data, mode="high_compression", compression=level, store_size=False),
            lambda c: lz4.block.decompress(c, uncompressed_size=n))
    decompressor = zstandard.ZstdDecompressor()
    for level in range(1, 10):
        compressor = zstandard.ZstdCompressor(level=level, write_checksum=False, write_content_size=True)
        add("zstd", level, lambda compressor=compressor: compressor.compress(data),
            lambda c: decompressor.decompress(c, max_output_size=n))
    for level in (1, 6, 9):
        add("zlib", level, lambda level=level: zlib.compress(data, level), zlib.decompress)
    return rows


def shuffles(raw: bytes) -> list[dict]:
    rows = []
    array = np.frombuffer(raw, dtype=np.uint8)
    for item in (2, 4, 8, 16, 3):
        whole = len(array) // item * item
        items = array[:whole].reshape(-1, item)
        shuffled = np.ascontiguousarray(items.T)
        planes = shuffled.reshape(item, -1)
        assert np.array_equal(np.ascontiguousarray(planes.T).reshape(-1), array[:whole])
        rows.append({
            "item_size": item,
            "shuffle_mbps": mbps(whole, measure(lambda: np.ascontiguousarray(items.T))),
            "unshuffle_mbps": mbps(whole, measure(lambda: np.ascontiguousarray(planes.T))),
        })
    return rows


def raise_priority() -> None:
    """Runs at high priority, as BenchmarkDotNet does: other work on the machine disturbs the figures less."""
    if sys.platform == "win32":
        import ctypes

        kernel32 = ctypes.windll.kernel32
        kernel32.SetPriorityClass(kernel32.GetCurrentProcess(), 0x80)  # HIGH_PRIORITY_CLASS

        # Opt out of power throttling (EcoQoS): Windows may otherwise run a window-less process on efficiency cores at low clock.
        class PowerThrottlingState(ctypes.Structure):
            _fields_ = [("Version", ctypes.c_ulong), ("ControlMask", ctypes.c_ulong), ("StateMask", ctypes.c_ulong)]

        state = PowerThrottlingState(1, 1, 0)  # PROCESS_POWER_THROTTLING_EXECUTION_SPEED controlled, and off
        kernel32.SetProcessInformation(kernel32.GetCurrentProcess(), 4, ctypes.byref(state), ctypes.sizeof(state))
    else:
        try:
            os.nice(-10)
        except OSError:
            pass


def main() -> int:
    raise_priority()
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    if not args:
        print(__doc__, file=sys.stderr)
        return 2
    directory = Path(args[0])
    size = args[1] if len(args) > 1 else "MiB16"
    json_path = sys.argv[sys.argv.index("--json") + 1] if "--json" in sys.argv else None

    versions = {
        "python": sys.version.split()[0],
        "liblz4": lz4.library_version_string(),
        "libzstd": zstandard.ZSTD_VERSION,
        "zstandard": zstandard.__version__,
        "zlib": zlib.ZLIB_RUNTIME_VERSION,
        "numpy": np.__version__,
    }
    print("Versions:", versions)
    results = {"versions": versions, "size": size, "codecs": {}, "shuffle": []}
    for kind in KINDS:
        data = (directory / f"{kind}-{size}.sh.bin").read_bytes()
        results["codecs"][kind] = codecs(data)
        print(f"\n## {kind} ({len(data)} bytes)\n")
        print("| Codec | Level | Ratio | Compress MB/s | Decompress MB/s |")
        print("| --- | ---: | ---: | ---: | ---: |")
        for r in results["codecs"][kind]:
            print(f"| {r['codec']} | {r['level'] or '-'} | {r['ratio']:.3f} | {r['compress_mbps']:,.0f} | {r['decompress_mbps']:,.0f} |")
    results["shuffle"] = shuffles((directory / f"Float32Rgb-{size}.raw").read_bytes())
    print("\n## Byte shuffling (numpy transpose)\n")
    print("| Item size | Shuffle MB/s | Unshuffle MB/s |")
    print("| ---: | ---: | ---: |")
    for r in results["shuffle"]:
        print(f"| {r['item_size']} | {r['shuffle_mbps']:,.0f} | {r['unshuffle_mbps']:,.0f} |")
    if json_path:
        Path(json_path).write_text(json.dumps(results, indent=2))
    return 0


if __name__ == "__main__":
    sys.exit(main())
