// Native reference for the Zstandard benchmarks: the libzstd built into Node.js (22.15 or later), and its zlib for context.
// Not a dependency of the library.
//
//   dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks -- dump <dir> MiB16
//   node benchmarks/reference/bench_node_zstd.mjs <dir> [MiB16]
//
// Reads <kind>-<size>.sh.bin (what a codec sees, shuffled by item as the library does by default). Each operation is repeated for at
// least a second (and at least 5 times); the median time is reported, as MB/s of uncompressed data (10^6 bytes per second).
import { readFileSync } from "node:fs";
import { join } from "node:path";
import os from "node:os";
import zlib from "node:zlib";

const [directory, size = "MiB16"] = process.argv.slice(2);
if (!directory) {
  console.error("usage: node bench_node_zstd.mjs <dir> [MiB16]");
  process.exit(2);
}

// High priority, as BenchmarkDotNet does: other work on the machine disturbs the figures less.
try {
  os.setPriority(os.constants.priority.PRIORITY_HIGH);
} catch {
  // Not allowed: run at the normal priority.
}

function measure(operation) {
  operation();
  const times = [];
  const start = performance.now();
  while (times.length < 5 || performance.now() - start < 1000) {
    const t0 = performance.now();
    operation();
    times.push(performance.now() - t0);
    if (times.length >= 200) break;
  }
  times.sort((a, b) => a - b);
  return times[Math.floor(times.length / 2)] / 1000;
}

const mbps = (length, seconds) => Math.round(length / seconds / 1e6).toLocaleString("en-US");

console.log(`Node ${process.versions.node}, libzstd ${process.versions.zstd}, zlib ${process.versions.zlib}`);
for (const kind of ["Float32Rgb", "UInt16Raw", "Random", "Repetitive"]) {
  const data = readFileSync(join(directory, `${kind}-${size}.sh.bin`));
  console.log(`\n## ${kind} (${data.length} bytes)\n`);
  console.log("| Codec | Level | Ratio | Compress MB/s | Decompress MB/s |");
  console.log("| --- | ---: | ---: | ---: | ---: |");
  const row = (codec, level, compress, decompress) => {
    const compressed = compress();
    if (!decompress(compressed).equals(data)) throw new Error(`${codec} ${level} does not round-trip`);
    const ratio = (data.length / compressed.length).toFixed(3);
    console.log(`| ${codec} | ${level} | ${ratio} | ${mbps(data.length, measure(compress))} | ${mbps(data.length, measure(() => decompress(compressed)))} |`);
  };
  for (let level = 1; level <= 9; level++) {
    const params = { [zlib.constants.ZSTD_c_compressionLevel]: level, [zlib.constants.ZSTD_c_checksumFlag]: 0 };
    row("zstd", level, () => zlib.zstdCompressSync(data, { params }), (c) => zlib.zstdDecompressSync(c));
  }
  for (const level of [1, 6, 9]) row("zlib", level, () => zlib.deflateSync(data, { level }), (c) => zlib.inflateSync(c));
}
