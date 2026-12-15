// Generates the Zstandard test vectors of this directory with libzstd, the reference implementation built into Node.js (22.15 or later).
//
//   node tests/Eleris.XisfNet.Tests/TestData/zstd/generate.mjs
//
// Each vector is a .zst file; manifest.json gives, for each one, the size and SHA-256 of the data it decompresses to (the original
// data is not stored: it is generated here from a seeded generator, so the vectors are reproducible with the same libzstd version).
import { createHash } from 'node:crypto';
import { writeFileSync, readdirSync, unlinkSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import zlib from 'node:zlib';

const here = dirname(fileURLToPath(import.meta.url));
const C = zlib.constants;

// mulberry32: a small seeded generator, so that the data is the same on every run.
function rng(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function gaussian(next) {
  return Math.sqrt(-2 * Math.log(next() + 1e-12)) * Math.cos(2 * Math.PI * next());
}

function text(size, seed) {
  const words = ('the of and to in is that for it as was with be by on not he this are or his from at which but have an they you were ' +
    'her she there been one all would their we him has when who will no more if out so said what up its about into than them can only ' +
    'other new some could time these two may then do first any my now such like our over man me even most made after also did many ' +
    'before must through back years where much your way well down should because each just those people how too little state good ' +
    'very make world still own see men work long get here between both life being under never day same another know while last might ' +
    'nebula exposure telescope pixel calibration flat dark bias frame stack integration star galaxy cluster filter luminance').split(' ');
  const next = rng(seed);
  let out = '';
  while (out.length < size) {
    let sentence = '';
    const n = 4 + Math.floor(next() * 14);
    for (let i = 0; i < n; i++) sentence += (i ? ' ' : '') + words[Math.floor(next() * words.length)];
    out += sentence[0].toUpperCase() + sentence.slice(1) + (next() < 0.1 ? '.\n' : '. ');
  }
  return Buffer.from(out.slice(0, size), 'latin1');
}

function random(size, seed) {
  const next = rng(seed);
  const b = Buffer.alloc(size);
  for (let i = 0; i < size; i++) b[i] = Math.floor(next() * 256);
  return b;
}

function skewed(size, seed) {
  // Bytes with a geometric distribution: no long matches, but Huffman coding pays.
  const next = rng(seed);
  const b = Buffer.alloc(size);
  for (let i = 0; i < size; i++) b[i] = Math.min(255, Math.floor(-Math.log(next() + 1e-12) * 12)) ^ 0x20;
  return b;
}

function pattern(size, seed) {
  const next = rng(seed);
  const unit = Buffer.from('XISF-pattern:0123456789abcdef;');
  const b = Buffer.alloc(size);
  for (let i = 0; i < size; i++) b[i] = unit[i % unit.length];
  for (let i = 0; i < size / 500; i++) b[Math.floor(next() * size)] = Math.floor(next() * 256);
  return b;
}

function image16(width, height, seed, noise, stars) {
  // A 16-bit little-endian image: a sky gradient, Gaussian noise and a few stars, like a calibrated sub-exposure.
  const next = rng(seed);
  const b = Buffer.alloc(width * height * 2);
  const starList = [];
  for (let i = 0; i < stars; i++) starList.push([next() * width, next() * height, 2000 + next() * 40000, 0.8 + next() * 2]);
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      let v = 1000 + x * 0.8 + y * 0.3 + gaussian(next) * noise;
      for (const [sx, sy, flux, sigma] of starList) {
        const d2 = (x - sx) ** 2 + (y - sy) ** 2;
        if (d2 < 100) v += flux * Math.exp(-d2 / (2 * sigma * sigma));
      }
      b.writeUInt16LE(Math.max(0, Math.min(65535, Math.round(v))), 2 * (y * width + x));
    }
  }
  return b;
}

function ramp16(width, height) {
  const b = Buffer.alloc(width * height * 2);
  for (let i = 0; i < width * height; i++) b.writeUInt16LE(((i % width) * 37) & 0xffff, 2 * i);
  return b;
}

function float32(width, height, seed) {
  const next = rng(seed);
  const b = Buffer.alloc(width * height * 4);
  for (let y = 0; y < height; y++)
    for (let x = 0; x < width; x++)
      b.writeFloatLE(0.1 + 0.0001 * x + 0.00005 * y + gaussian(next) * 0.001, 4 * (y * width + x));
  return b;
}

function compress(data, params) {
  const p = { [C.ZSTD_c_compressionLevel]: params.level ?? 3 };
  if (params.checksum) p[C.ZSTD_c_checksumFlag] = 1;
  if (params.noContentSize) p[C.ZSTD_c_contentSizeFlag] = 0;
  if (params.windowLog) p[C.ZSTD_c_windowLog] = params.windowLog;
  if (params.ldm) p[C.ZSTD_c_enableLongDistanceMatching] = 1;
  if (params.strategy) p[C.ZSTD_c_strategy] = params.strategy;
  return zlib.zstdCompressSync(data, { params: p, maxOutputLength: 64 * 1024 * 1024 });
}

function skippable(nibble, payload) {
  const header = Buffer.alloc(8);
  header.writeUInt32LE(0x184d2a50 + nibble, 0);
  header.writeUInt32LE(payload.length, 4);
  return Buffer.concat([header, payload]);
}

const vectors = [];
function add(name, data, params, frames) {
  const zst = frames ?? compress(data, params);
  const check = zlib.zstdDecompressSync(zst, { params: { [C.ZSTD_d_windowLogMax]: 31 }, maxOutputLength: 64 * 1024 * 1024 });
  if (!check.equals(data)) throw new Error(`${name}: libzstd does not round-trip`);
  writeFileSync(join(here, `${name}.zst`), zst);
  vectors.push({ file: `${name}.zst`, size: data.length, sha256: createHash('sha256').update(data).digest('hex'), compressed: zst.length });
}

for (const f of readdirSync(here)) if (f.endsWith('.zst')) unlinkSync(join(here, f));

const levels = [-5, 1, 3, 9, 19, 22];
const sets = {
  empty: Buffer.alloc(0),
  byte: Buffer.from('A'),
  short: Buffer.from('XISF: Extensible Image Serialization Format.'),
  text40k: text(40000, 1),
  random2k: random(2000, 2),
  skewed30k: skewed(30000, 3),
  zeros: Buffer.alloc(300000),
  pattern100k: pattern(100000, 4),
  ramp16: ramp16(256, 128),
  image16: image16(128, 128, 5, 12, 40),
  float32: float32(96, 80, 6),
};

for (const [name, data] of Object.entries(sets)) {
  for (const level of levels) add(`${name}-l${level}`, data, { level });
}

// Frame header and block variants.
add('text40k-l3-checksum', sets.text40k, { level: 3, checksum: true });
add('text40k-l19-checksum', sets.text40k, { level: 19, checksum: true });
add('image16-l9-checksum', sets.image16, { level: 9, checksum: true });
add('text40k-l3-nosize', sets.text40k, { level: 3, noContentSize: true });
add('image16-l19-nosize-checksum', sets.image16, { level: 19, noContentSize: true, checksum: true });
add('short-l1-nosize', sets.short, { level: 1, noContentSize: true });
add('empty-nosize', sets.empty, { level: 3, noContentSize: true });
add('text40k-w10', sets.text40k, { level: 3, windowLog: 10, noContentSize: true });
add('image16-w10-l19', sets.image16, { level: 19, windowLog: 10, noContentSize: true });
add('text200k-l19', text(200000, 7), { level: 19 });
add('text200k-l1-checksum', text(200000, 8), { level: 1, checksum: true });
add('image16-large-l3', image16(256, 320, 9, 3, 100), { level: 3 });
add('image16-large-l22-checksum', image16(256, 320, 10, 3, 100), { level: 22, checksum: true });
add('zeros4m-l3', Buffer.alloc(4 * 1024 * 1024), { level: 3 });
for (const strategy of [C.ZSTD_fast, C.ZSTD_dfast, C.ZSTD_greedy, C.ZSTD_lazy, C.ZSTD_lazy2, C.ZSTD_btlazy2, C.ZSTD_btopt, C.ZSTD_btultra, C.ZSTD_btultra2]) {
  add(`mixed-strategy${strategy}`, Buffer.concat([text(30000, 11), skewed(10000, 12), image16(64, 64, 13, 8, 10), pattern(20000, 14)]),
    { level: 5, strategy });
}

// Long distance matching: the same random chunk 10 MB apart, beyond the default window.
{
  const chunk = random(40000, 15);
  const data = Buffer.concat([chunk, Buffer.alloc(10 * 1024 * 1024, 0x55), chunk, text(5000, 16)]);
  add('long-distance-ldm', data, { level: 19, ldm: true, windowLog: 24, checksum: true });
}

// RLE literals: the second block only copies excerpts of the first one, separated by the same byte.
{
  const first = text(131072, 18);
  const next = rng(19);
  const parts = [first];
  for (let i = 0; i < 2000; i++) {
    const start = Math.floor(next() * (first.length - 64));
    parts.push(Buffer.from('x'), first.subarray(start, start + 20 + Math.floor(next() * 40)));
  }
  add('rle-literals', Buffer.concat(parts), { level: 19 });
}

// Several frames, and skippable frames between them.
{
  const a = sets.text40k.subarray(0, 12345);
  const b = sets.image16.subarray(0, 20000);
  const frames = Buffer.concat([
    skippable(0, Buffer.from('leading metadata')),
    compress(a, { level: 3, checksum: true }),
    skippable(15, Buffer.alloc(0)),
    compress(b, { level: 19 }),
    compress(Buffer.alloc(0), { level: 1 }),
    skippable(7, random(100, 17)),
  ]);
  add('multiframe', Buffer.concat([a, b]), {}, frames);
  add('skippable-only', Buffer.alloc(0), {}, skippable(3, Buffer.from('nothing else')));
}

writeFileSync(join(here, 'manifest.json'), JSON.stringify(vectors, null, 2) + '\n');
const total = vectors.reduce((s, v) => s + v.compressed, 0);
console.log(`${vectors.length} vectors, ${total} bytes (libzstd ${process.versions.zstd})`);
