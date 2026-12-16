using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Eleris.XisfNet.Blocks;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>
/// Issue #28: the optimised paths that read the pixels (straight into the destination, conversions between the planar and normal
/// orders with running indices, byte order fixed chunk by chunk, decompressed blocks kept as they are) give the samples a plain model of
/// the format gives, for every sample format, both orders, both byte orders, one or several channels, blocks attached, compressed or
/// inline, with or without a checksum, and images larger than a chunk, so that chunks end inside a pixel and inside a plane.
/// </summary>
public class PixelPathTests
{
    public enum Kind
    {
        Attached,
        Compressed,
        Inline,
    }

    public static IEnumerable<object[]> Cases()
    {
        foreach (var format in Enum.GetValues<XisfSampleFormat>())
            foreach (var storage in Enum.GetValues<XisfPixelStorage>())
                foreach (bool big in new[] { false, true })
                    foreach (int channels in new[] { 1, 3 })
                    {
                        foreach (var kind in new[] { Kind.Attached, Kind.Compressed })
                            foreach (bool checksum in new[] { false, true })
                                yield return [format, storage, big, channels, kind, checksum];
                        yield return [format, storage, big, channels, Kind.Inline, false];
                    }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public Task Every_path_gives_the_samples_of_the_model(XisfSampleFormat format, XisfPixelStorage storage, bool big, int channels, Kind kind, bool checksum) =>
        format switch
        {
            XisfSampleFormat.UInt8 => Check<byte>(format, storage, big, channels, kind, checksum),
            XisfSampleFormat.UInt16 => Check<ushort>(format, storage, big, channels, kind, checksum),
            XisfSampleFormat.UInt32 => Check<uint>(format, storage, big, channels, kind, checksum),
            XisfSampleFormat.UInt64 => Check<ulong>(format, storage, big, channels, kind, checksum),
            XisfSampleFormat.Float32 => Check<float>(format, storage, big, channels, kind, checksum),
            XisfSampleFormat.Float64 => Check<double>(format, storage, big, channels, kind, checksum),
            XisfSampleFormat.Complex32 => Check<XisfComplex32>(format, storage, big, channels, kind, checksum),
            _ => Check<Complex>(format, storage, big, channels, kind, checksum),
        };

    private static async Task Check<T>(XisfSampleFormat format, XisfPixelStorage storage, bool big, int channels, Kind kind, bool checksum) where T : unmanaged
    {
        var model = new Model(format, channels, kind == Kind.Inline);
        byte[] bytes = model.File(storage, big, kind, checksum);
        int w = model.Width, h = model.Height;

        // Read on demand, from a stream.
        using (var file = XisfFile.Open(new MemoryStream(bytes)))
        {
            var image = file.Images[0];
            Same(model.Planar, image.ReadPixels<T>());
            Same(model.Normal, image.ReadPixels<T>(XisfPixelStorage.Normal));
            Same(model.Planar, await image.ReadPixelsAsync<T>());
            Same(model.Normal, await image.ReadPixelsAsync<T>(XisfPixelStorage.Normal));
            var copy = new T[image.SampleCount + 3];
            image.CopyPixels<T>(copy, XisfPixelStorage.Normal);
            Same(model.Normal, copy.AsSpan(0, (int)image.SampleCount).ToArray());
            for (int k = 0; k < channels; k++)
            {
                Same(model.Channel(k), image.ReadChannel<T>(k));
                Same(model.Channel(k), await image.ReadChannelAsync<T>(k));
                Same(model.Rows(k, h / 3, h / 2), image.ReadRows<T>(k, h / 3, h / 2));
                Same(model.Rows(k, h / 3, h / 2), await image.ReadRowsAsync<T>(k, h / 3, h / 2));
                Same(model.Rows(k, 0, h), image.ReadRows<T>(k, 0, h));
            }

            // Saved from the file, in the other order: the pixels are converted on the way.
            image.PixelStorage = storage == XisfPixelStorage.Planar ? XisfPixelStorage.Normal : XisfPixelStorage.Planar;
            var saved = Seeds.Save(file, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
            using var again = Raw.Read(saved);
            Same(model.Planar, again.Images[0].ReadPixels<T>());
            Same(model.Normal, again.Images[0].ReadPixels<T>(XisfPixelStorage.Normal));
        }

        // Read into memory, synchronously and not.
        using (var file = Raw.Read(bytes))
        {
            var image = file.Images[0];
            Same(model.Planar, image.ReadPixels<T>());
            Same(model.Normal, image.ReadPixels<T>(XisfPixelStorage.Normal));
            for (int k = 0; k < channels; k++)
            {
                Same(model.Channel(k), image.ReadChannel<T>(k));
                Same(model.Rows(k, h / 3, h / 2), image.ReadRows<T>(k, h / 3, h / 2));
            }
        }
        using (var file = await XisfFile.ReadAsync(new MemoryStream(bytes)))
        {
            Same(model.Planar, file.Images[0].ReadPixels<T>());
            Same(model.Normal, file.Images[0].ReadPixels<T>(XisfPixelStorage.Normal));
            var saved = new MemoryStream();
            await file.SaveAsync(saved);
            Same(model.Planar, Raw.Read(saved.ToArray()).Images[0].ReadPixels<T>());
        }
        Assert.Equal(w * h * channels, model.Planar.Length / SampleFormats.Size(format));
    }

    [Fact]
    public void A_file_on_disk_is_read_straight_into_the_destination_and_verified()
    {
        var model = new Model(XisfSampleFormat.UInt16, 3, small: false);
        using var folder = new TempFolder();
        string path = folder.File("rgb.xisf");
        File.WriteAllBytes(path, model.File(XisfPixelStorage.Planar, big: true, Kind.Attached, checksum: true));
        using (var file = XisfFile.Open(path))
        {
            Same(model.Planar, file.Images[0].ReadPixels<ushort>());
            Same(model.Channel(2), file.Images[0].ReadChannel<ushort>(2));
        }

        // A damaged sample is found by the checksum, read straight into the destination as well.
        byte[] damaged = File.ReadAllBytes(path);
        damaged[^5] ^= 1;
        File.WriteAllBytes(path, damaged);
        using var opened = XisfFile.Open(path);
        Assert.Throws<XisfChecksumException>(() => opened.Images[0].ReadPixels<ushort>());
        Assert.Throws<XisfChecksumException>(() => XisfFile.Read(path));
    }

    [Fact]
    public void A_compressed_block_read_into_memory_becomes_the_pixels_without_a_copy()
    {
        var model = new Model(XisfSampleFormat.Float32, 3, small: false);
        using var file = Raw.Read(model.File(XisfPixelStorage.Normal, big: true, Kind.Compressed, checksum: true));
        var image = file.Images[0];
        // The decompressed array is kept, turned to the order of the machine in place.
        Assert.False(image.IsLazy);
        Assert.Equal(model.Planar.Length, image.MemoryData!.Length);
        Same(model.Planar, image.ReadPixels<float>());
        Same(model.Normal, image.ReadPixels<float>(XisfPixelStorage.Normal));
    }

    private static void Same<T>(byte[] expected, T[] actual) where T : unmanaged =>
        Assert.True(expected.AsSpan().SequenceEqual(MemoryMarshal.AsBytes(actual.AsSpan())), $"The {typeof(T).Name} samples differ from the model.");

    /// <summary>
    /// The samples of an image as random bytes, in the planar order and the byte order of the machine, and the files that store them.
    /// The large images span more than one chunk of <see cref="StoredBlock.ChunkSize"/> bytes, with an odd width.
    /// </summary>
    private sealed class Model
    {
        private readonly XisfSampleFormat _format;
        private readonly int _size;
        private readonly int _channels;

        public Model(XisfSampleFormat format, int channels, bool small)
        {
            _format = format;
            _size = SampleFormats.Size(format);
            _channels = channels;
            Width = small ? 7 : 613;
            Height = small ? 5 : (int)Math.Ceiling(1.3 * StoredBlock.ChunkSize / (Width * channels * _size));
            Planar = new byte[Width * Height * channels * _size];
            new Random((int)format * 10 + channels).NextBytes(Planar);
            Normal = Reorder(Planar, toNormal: true);
        }

        public int Width { get; }
        public int Height { get; }
        public byte[] Planar { get; }
        public byte[] Normal { get; }
        private int Pixels => Width * Height;

        public byte[] Channel(int k) => Planar.AsSpan(k * Pixels * _size, Pixels * _size).ToArray();

        public byte[] Rows(int k, int first, int count) => Planar.AsSpan((k * Pixels + first * Width) * _size, count * Width * _size).ToArray();

        private byte[] Reorder(byte[] planar, bool toNormal)
        {
            var result = new byte[planar.Length];
            for (int k = 0; k < _channels; k++)
                for (int p = 0; p < Pixels; p++)
                {
                    int planarIndex = k * Pixels + p, normalIndex = p * _channels + k;
                    int from = toNormal ? planarIndex : normalIndex, to = toNormal ? normalIndex : planarIndex;
                    planar.AsSpan(from * _size, _size).CopyTo(result.AsSpan(to * _size));
                }
            return result;
        }

        public byte[] File(XisfPixelStorage storage, bool big, Kind kind, bool checksum)
        {
            byte[] data = (byte[])(storage == XisfPixelStorage.Planar ? Planar : Normal).Clone();
            if (big) Endian.SwapInPlace(data, SampleFormats.ComponentSize(_format));
            string attributes = $"geometry=\"{Width}:{Height}:{_channels}\" sampleFormat=\"{_format}\" pixelStorage=\"{storage}\""
                + (big ? " byteOrder=\"big\"" : "") + (_format is XisfSampleFormat.Float32 or XisfSampleFormat.Float64 ? " bounds=\"0:1\"" : "");
            byte[] stored = data;
            if (kind == Kind.Compressed)
            {
                using var output = new MemoryStream();
                using (var zlib = new ZLibStream(output, CompressionLevel.Fastest)) zlib.Write(data);
                stored = output.ToArray();
                attributes += $" compression=\"zlib:{data.Length}\"";
            }
            if (checksum) attributes += $" checksum=\"sha-1:{Convert.ToHexStringLower(SHA1.HashData(stored))}\"";
            if (kind == Kind.Inline)
                return Raw.File($"<Image {attributes} location=\"inline:base64\">{Convert.ToBase64String(stored)}</Image>");
            return Raw.File($"<Image {attributes} location=\"attachment:4096:{stored.Length}\"/>", (4096, stored));
        }
    }
}
