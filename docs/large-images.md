# Large images

A master light of PixInsight is often more than a gigabyte, and a mosaic can hold more samples than a .NET array. This page shows how to read such images without loading them, and what a save does with them.

## Open, do not read

`XisfFile.Open` reads the header and keeps the file open: the pixels are read only when you ask for them, and only the bytes asked for. `XisfFile.Read` loads every block into memory, so it cannot load an image of more than 2 GB (the size of a .NET array). Use `Open` for large files.

A file can hold several images (`file.Images`; PixInsight writes an integration and its rejection maps in one). With `Open`, reading the pixels of one image reads nothing of the others: each block is read from its own position in the file. `ReadChannel` of a planar, uncompressed image reads only the bytes of that channel.

## Read by rows

A .NET array or span holds at most 2 147 483 591 items. An image with more samples than that (a 50 000 x 50 000 mosaic of 8-bit samples has 2.5 billion) cannot be read with `ReadPixels`, nor even with `ReadChannel` when one channel has more: they throw an `InvalidOperationException`. Read it by rows instead. A row is a run of `Width` samples; `RowCount` is `PixelCount / Width` (for more than two dimensions, the rows of every plane follow each other).

<!-- example: large-rows -->
```csharp
// The limit of samples is raised on purpose: the default (MaxPixelCount = 2 147 483 591) refuses such an image when the header is read.
using var file = XisfFile.Open("mosaic.xisf", new XisfReadOptions { MaxPixelCount = 1L << 40 });
XisfImage image = file.Images[0];

double sum = 0;
var band = new byte[64 * image.Width];
for (long row = 0; row < image.RowCount; row += 64)
{
    int rows = (int)Math.Min(64, image.RowCount - row);
    image.CopyRows<byte>(channel: 0, firstRow: row, rowCount: rows, band);   // or ReadRows, CopyRowsAsync, ReadRowsAsync
    foreach (byte value in band.AsSpan(0, rows * image.Width))
        sum += value;
}
Console.WriteLine($"Mean of the first channel: {sum / image.PixelCount}");
```
<!-- /example -->

`CopyRows`, `ReadRows`, `CopyRowsAsync` and `ReadRowsAsync` read the rows of one channel, whatever the order of the samples in the file (planar or normal), with the byte order converted. Positions and sizes are computed in 64 bits and checked before the first byte is read.

## What a read of rows costs

It depends on how the block of the image is stored:

| Block | What a read of rows reads |
| --- | --- |
| Attached, uncompressed | Only the bytes of the rows, in chunks of 1 MiB: the image is never in memory |
| Attached, uncompressed, with a checksum | The first read of the block reads the whole block once, in chunks, to verify it (a mismatch throws an `XisfChecksumException`); the reads that follow go straight to the rows |
| Inline or embedded | Nothing more: the block is in memory already (it is small) |
| Compressed in sub-blocks, not shuffled | Only the sub-blocks that cover the rows, each decoded whole |
| Compressed in one piece, or byte-shuffled | The whole block, decoded once |

A compressed block is decoded one *unit* at a time, within `MaxBlockSize`: a unit is a sub-block when the block is divided into several (the `subblocks` attribute) and not byte-shuffled; otherwise it is the whole block. Byte shuffling (`+sh`) is applied to the whole block before it is divided, so one row needs a byte from every part of it: a shuffled block is always decoded whole.

To read an image band by band without decoding the same unit for every band, the file keeps **one** decoded unit, and only once it is asked for twice in a row: a read of a few rows leaves nothing held, and a run of bands decodes each unit twice at most (once when the garbage collector has not run in between), whatever the number of bands. The unit kept is at most `MaxBlockSize` bytes, one per file whatever the number of images, and is freed when the file is disposed. When the first read of a block that has a checksum reads its stored bytes to verify them, a mismatch is found whichever sub-blocks the rows are in.

For the fastest reads of a large image, write it uncompressed, or compressed without byte shuffling: PixInsight writes its masters uncompressed. [Performance](performance.md) gives the measures.

## Save a large image

A save copies the pixels of an image of a file opened with `Open` from its file, in chunks, when they can be written as they are stored: attached, uncompressed, in the same pixel storage, and not compressed by the save. Such an image is never loaded, whatever its size.

<!-- example: large-copy -->
```csharp
using var source = XisfFile.Open("mosaic.xisf", new XisfReadOptions { MaxPixelCount = 1L << 40 });
source.Metadata.Set("XISF:Title", "Mosaic of the Cygnus Wall");
source.Save("mosaic-titled.xisf", new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
```
<!-- /example -->

Anything else is done in memory, within the 2 GB of an array per block: compressing a block, changing its pixel storage, or writing pixels set with `SetPixels`. An image in memory (`XisfImage.Create`) holds at most 2 GB of samples. To write a larger image, divide it into several images, or write it uncompressed from a file opened with `Open`.

## Limits

The default `XisfReadOptions` accept images of up to 2 147 483 591 samples (`MaxPixelCount`) and blocks of up to the same number of bytes held in memory (`MaxBlockSize`). Raise `MaxPixelCount` for a larger image read by rows, as above; the uncompressed pixels read by rows are bound by the size of the file, not by `MaxBlockSize`. For files you do not control, keep the limits low: see [Files you do not control](untrusted-files.md).
