# Changelog

## Unreleased

- Repository set up: library project (`Eleris.XisfNet`, net10.0, no dependency), tests, documentation site, CI and release workflows.
- Byte shuffling (the `+sh` codecs): shuffle and unshuffle for any item size, trailing bytes that do not make an item copied as they are (#8).
- LZ4 block decoder, hardened against malformed input, and fast LZ4 encoder (#9).
- LZ4HC encoder with levels 1 to 12 (#10).
