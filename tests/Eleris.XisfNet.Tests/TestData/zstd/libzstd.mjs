// Runs libzstd (built into Node.js 22.15 or later) for the interoperability tests of Eleris.XisfNet.
//
//   node libzstd.mjs check                      exit code 0 when zstd is available
//   node libzstd.mjs decompress <dir>           <name>.zst -> <name>.out, for every .zst file of <dir>
//   node libzstd.mjs compress <dir> <levels>    <name>.bin -> <name>.l<level>.zst, and <name>.l<level>c.zst with a checksum
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import zlib from 'node:zlib';

const [command, dir, levels] = process.argv.slice(2);
const C = zlib.constants;

if (command === 'check') {
  process.exit(typeof zlib.zstdCompressSync === 'function' ? 0 : 1);
} else if (command === 'decompress') {
  for (const f of readdirSync(dir).filter((f) => f.endsWith('.zst'))) {
    const out = zlib.zstdDecompressSync(readFileSync(join(dir, f)), {
      params: { [C.ZSTD_d_windowLogMax]: 31 },
      maxOutputLength: 256 * 1024 * 1024,
    });
    writeFileSync(join(dir, f.replace(/\.zst$/, '.out')), out);
  }
} else if (command === 'compress') {
  for (const f of readdirSync(dir).filter((f) => f.endsWith('.bin'))) {
    const data = readFileSync(join(dir, f));
    for (const level of levels.split(',').map(Number)) {
      for (const checksum of [0, 1]) {
        const zst = zlib.zstdCompressSync(data, {
          params: { [C.ZSTD_c_compressionLevel]: level, [C.ZSTD_c_checksumFlag]: checksum },
        });
        writeFileSync(join(dir, f.replace(/\.bin$/, `.l${level}${checksum ? 'c' : ''}.zst`)), zst);
      }
    }
  }
} else {
  console.error(`unknown command: ${command}`);
  process.exit(2);
}
