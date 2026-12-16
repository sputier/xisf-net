# Files you do not control

A file that comes from elsewhere (an upload, a download, a shared folder, a header written by another program) is untrusted input. This page shows how to read one safely. [Reliability and limits](reliability.md) gives the guarantees in full, and how the reader is fuzzed.

## Read with the untrusted limits

The defaults of `XisfReadOptions` are safe: they cap what a few bytes can make a read allocate (the decompression ratio of the compressed blocks, each and all those of a file together, and the header), and keep the sizes of blocks and images as large as .NET allows, so that the masters of PixInsight open. For a file you do not control, also bound the sizes, with `XisfReadOptions.Untrusted`:

<!-- example: untrusted-open -->
```csharp
using var file = XisfFile.Open(path, XisfReadOptions.Untrusted);
```
<!-- /example -->

With `Untrusted`, an image fits when it has at most 128 Mi samples and its pixels take at most 256 MiB when they are compressed or loaded by `Read`: a monochrome image of 61 megapixels with 16 bits per sample, or a 4 096 by 4 096 colour image of 32-bit floats. Raise only what your application needs, with `with`; [Reading options](files.md#files-you-do-not-control) gives the values of every limit.

## Handle the errors

A damaged or hostile file fails with an `XisfException` or one of its subclasses, and nothing else: never an index, overflow or out-of-memory error. Catch `XisfLimitExceededException` first if you want to tell the user that a file is too large rather than invalid:

<!-- example: untrusted-errors -->
```csharp
try
{
    using var file = XisfFile.Open(path, XisfReadOptions.Untrusted);
    XisfImage image = file.Images[0];
    if (image.SampleFormat != XisfSampleFormat.UInt16)
        throw new NotSupportedException($"Only 16-bit images are accepted, not {image.SampleFormat}.");
    ushort[] pixels = image.ReadPixels<ushort>();
    Console.WriteLine($"{image.Width} x {image.Height}, {pixels.Length} samples");
}
catch (XisfLimitExceededException e)
{
    Console.WriteLine($"Too large: {e.LimitName}");   // the name of the limit, such as MaxPixelCount
}
catch (XisfException e)
{
    Console.WriteLine($"Not a valid XISF file: {e.Message}");
}
```
<!-- /example -->

An `InvalidOperationException` or an `ArgumentException` is a mistake of the calling code, not of the file: reading the pixels with a type that is not the one of the sample format, a channel out of range. Check `SampleFormat`, `ChannelCount` and `Width` before reading, as above.

Some errors come when the pixels are read, not when the file is opened: a checksum that does not match (`XisfChecksumException`), compressed data that does not decode (`XisfCompressionException`), a block of a distributed unit that cannot be reached (`XisfExternalBlockException`). They make one image unavailable, not the file.

## Streams

`Open` needs a stream that can seek, and keeps reading from it while the file is used. `Read` takes any readable stream: one that cannot seek (an upload being received) is copied into memory first, up to `MaxInputBytes` (256 MiB with `Untrusted`). For large uploads, write the stream to a temporary file and `Open` that file: only the header and the pixels asked for are then read.

## Headers of distributed units

A header file (`.xish`) points to its data blocks with `path(...)` and `url(...)` locations, which the author of the header chose:

- A `path(...)` must stay inside the directory of the header, or of a directory you allow in `AllowedBlockDirectories`. Paths that go up, absolute paths elsewhere, links that lead out, device paths and reserved names are refused. A header read from a stream has no directory: its relative paths are refused. See [Paths allowed](distributed.md#paths-allowed).
- A `url(...)` is never fetched by the library. It goes through the `UrlResolver` you give, which must check the scheme and the host. See [URLs](distributed.md#urls).
- At most `MaxExternalResources` files or resources are open at once (16).

## Signed files

When the files must come from a known publisher, require a valid signature: `Open` and `Read` then fail with an `XisfSignatureException` unless the header is signed with the key you give, before any data block is read.

<!-- example: untrusted-signed -->
```csharp
var options = XisfReadOptions.Untrusted with
{
    RequireValidSignature = true,
    SignatureVerification = new XisfSignatureVerificationOptions { PublicKey = publisherKey },
};
using var file = XisfFile.Open(path, options);
```
<!-- /example -->

The checksums of the blocks are verified when they are read, so a changed pixel throws an `XisfChecksumException` even after the signature was found valid. See [Signatures](signatures.md).

## What is left to you

- The values of the file: a property, a FITS keyword or an attribute can hold any text or number that its type allows. Check what you use before using it (an exposure time can be negative, an identifier can be long).
- The time: a file within the limits can still take seconds to decompress. Run reads of untrusted files with a `CancellationToken`, which the reads check between chunks, or in a process of their own. [Reliability and limits](reliability.md#memory-and-time) gives the bounds.
- Saving: a value read from a file that breaks the rules of the specification (an `Id` that is not an identifier, two images with one `Id`) makes a save throw an `InvalidOperationException` that names the attribute; correct it or set it to null before saving.
