using System.Numerics;

namespace Eleris.XisfNet.Tests;

/// <summary>Issue #5: images, their geometry, sample formats, storage, attributes, FITS keywords and pixel access.</summary>
public class ImageTests
{
    private static T[] Samples<T>(int count, Func<int, T> make) => Enumerable.Range(0, count).Select(make).ToArray();

    private static void RoundTrip<T>(Func<int, T> make, XisfSampleFormat format) where T : unmanaged
    {
        T[] samples = Samples(4 * 3 * 2, make);
        var image = XisfImage.Create<T>(samples, [4, 3], 2);
        Assert.Equal(format, image.SampleFormat);
        var file = new XisfFile();
        file.Images.Add(image);
        foreach (var storage in new[] { XisfPixelStorage.Planar, XisfPixelStorage.Normal })
            foreach (int inline in new[] { 0, 3072 })
            {
                image.PixelStorage = storage;
                using var read = Raw.RoundTrip(file, new XisfWriteOptions { MaxInlineBlockSize = inline });
                var back = read.Images[0];
                Assert.Equal(format, back.SampleFormat);
                Assert.Equal(storage, back.PixelStorage);
                Assert.Equal(samples, back.ReadPixels<T>());
                Assert.Equal(samples[12..], back.ReadChannel<T>(1));
            }
    }

    [Fact] public void UInt8_images_round_trip() => RoundTrip(i => (byte)(i * 11), XisfSampleFormat.UInt8);
    [Fact] public void UInt16_images_round_trip() => RoundTrip(i => (ushort)(i * 2711), XisfSampleFormat.UInt16);
    [Fact] public void UInt32_images_round_trip() => RoundTrip(i => (uint)i * 178_956_970u, XisfSampleFormat.UInt32);
    [Fact] public void UInt64_images_round_trip() => RoundTrip(i => (ulong)i * 768_614_336_404_564_650UL, XisfSampleFormat.UInt64);
    [Fact] public void Float32_images_round_trip() => RoundTrip(i => i / 23f, XisfSampleFormat.Float32);
    [Fact] public void Float64_images_round_trip() => RoundTrip(i => Math.Sqrt(i), XisfSampleFormat.Float64);
    [Fact] public void Complex32_images_round_trip() => RoundTrip(i => new XisfComplex32(i, -i / 2f), XisfSampleFormat.Complex32);
    [Fact] public void Complex64_images_round_trip() => RoundTrip(i => new Complex(i, Math.PI * i), XisfSampleFormat.Complex64);

    [Fact]
    public async Task Samples_are_given_in_the_order_asked_whatever_the_order_stored()
    {
        // Two pixels, three channels: planar is R0 R1 G0 G1 B0 B1, normal is R0 G0 B0 R1 G1 B1.
        ushort[] planar = [10, 11, 20, 21, 30, 31];
        ushort[] normal = [10, 20, 30, 11, 21, 31];
        var fromPlanar = XisfImage.Create<ushort>(planar, [2], 3);
        var fromNormal = XisfImage.Create<ushort>(normal, [2], 3, XisfPixelStorage.Normal);
        foreach (var image in new[] { fromPlanar, fromNormal })
        {
            Assert.Equal(planar, image.ReadPixels<ushort>());
            Assert.Equal(normal, image.ReadPixels<ushort>(XisfPixelStorage.Normal));
            Assert.Equal(new ushort[] { 20, 21 }, image.ReadChannel<ushort>(1));
            var span = new ushort[8];
            image.CopyPixels<ushort>(span, XisfPixelStorage.Normal);
            Assert.Equal(normal, span[..6]);
            var channel = new ushort[2];
            image.CopyChannel<ushort>(2, channel);
            Assert.Equal(new ushort[] { 30, 31 }, channel);
        }
        Assert.Equal(XisfPixelStorage.Normal, fromNormal.PixelStorage);

        // From a file, attached: the same, lazily and with asynchronous I/O.
        var file = new XisfFile();
        file.Images.Add(fromNormal);
        using var opened = XisfFile.Open(new MemoryStream(Raw.Save(file, new XisfWriteOptions { MaxInlineBlockSize = 0 })));
        Assert.Equal(planar, opened.Images[0].ReadPixels<ushort>());
        Assert.Equal(new ushort[] { 20, 21 }, await opened.Images[0].ReadChannelAsync<ushort>(1));
        Assert.Equal(normal, await opened.Images[0].ReadPixelsAsync<ushort>(XisfPixelStorage.Normal));
    }

    [Fact]
    public void Changing_the_pixel_storage_of_an_image_opened_from_a_file_reorders_it_when_saved()
    {
        var samples = Samples(3000, i => (float)i);
        var created = new XisfFile();
        created.Images.Add(XisfImage.Create<float>(samples, 100, 10, 3));
        using var opened = XisfFile.Open(new MemoryStream(Raw.Save(created)));
        opened.Images[0].PixelStorage = XisfPixelStorage.Normal;

        using var saved = Raw.RoundTrip(opened);
        Assert.Equal(XisfPixelStorage.Normal, saved.Images[0].PixelStorage);
        Assert.Equal(samples, saved.Images[0].ReadPixels<float>());
    }

    [Fact]
    public void Images_of_one_and_of_many_dimensions_are_supported()
    {
        var line = XisfImage.Create<byte>(new byte[] { 1, 2, 3, 4, 5 }, [5], 1);
        Assert.Equal(5, line.Width);
        Assert.Equal(1, line.Height);
        var volume = XisfImage.Create<ushort>(Samples(2 * 3 * 4 * 2, i => (ushort)i), [2, 3, 4], 2);
        Assert.Equal(24, volume.PixelCount);
        Assert.Equal(48, volume.SampleCount);

        var file = new XisfFile();
        file.Images.Add(line);
        file.Images.Add(volume);
        using var read = Raw.RoundTrip(file);
        Assert.Equal([5], read.Images[0].Dimensions);
        Assert.Equal([2, 3, 4], read.Images[1].Dimensions);
        Assert.Equal(2, read.Images[1].ChannelCount);
        Assert.Equal(Samples(48, i => (ushort)i), read.Images[1].ReadPixels<ushort>());
    }

    [Fact]
    public void The_attributes_of_an_image_are_written_and_read_back()
    {
        var image = XisfImage.Create<float>(new float[12], 2, 2, 3);
        image.ColorSpace = XisfColorSpace.CieLab;
        image.Bounds = new XisfBounds(-1, 65535.5);
        image.ImageType = "MasterFlat";
        image.Offset = 0.125;
        image.Orientation = XisfImageOrientation.RotateMinus90Flip;
        image.Id = "flat_R";
        image.Uuid = "1b4e28ba-2fa1-11d2-883f-0016d3cca427";
        image.FitsKeywords.Add(new XisfFitsKeyword("OBJECT", "'M42 ''Orion'''", "name of the target"));
        image.FitsKeywords.Add(new XisfFitsKeyword("EXPTIME", "300.000", "[s]"));
        image.FitsKeywords.Add(new XisfFitsKeyword("COMMENT", "", "free text <with> & \"quotes\""));
        image.FitsKeywords.Add(new XisfFitsKeyword("HISTORY"));
        var file = new XisfFile();
        file.Images.Add(image);

        using var read = Raw.RoundTrip(file);
        var back = read.Images[0];
        Assert.Equal(XisfColorSpace.CieLab, back.ColorSpace);
        Assert.Equal(new XisfBounds(-1, 65535.5), back.Bounds);
        Assert.Equal("MasterFlat", back.ImageType);
        Assert.Equal(0.125, back.Offset);
        Assert.Equal(XisfImageOrientation.RotateMinus90Flip, back.Orientation);
        Assert.Equal("flat_R", back.Id);
        Assert.Equal("1b4e28ba-2fa1-11d2-883f-0016d3cca427", back.Uuid);
        Assert.Equal(image.FitsKeywords, back.FitsKeywords);
        Assert.Equal("M42 'Orion'", back.FitsKeywords[0].UnquotedValue);
        Assert.Equal("300.000", back.FitsKeywords[1].UnquotedValue);
    }

    [Theory]
    [InlineData("0", XisfImageOrientation.None)]
    [InlineData("flip", XisfImageOrientation.Flip)]
    [InlineData("90", XisfImageOrientation.Rotate90)]
    [InlineData("90;flip", XisfImageOrientation.Rotate90Flip)]
    [InlineData("-90", XisfImageOrientation.RotateMinus90)]
    [InlineData("-90;flip", XisfImageOrientation.RotateMinus90Flip)]
    [InlineData("180", XisfImageOrientation.Rotate180)]
    [InlineData("180;flip", XisfImageOrientation.Rotate180Flip)]
    public void Every_orientation_is_read(string text, XisfImageOrientation orientation)
    {
        using var file = Raw.Read(Raw.File($"<Image geometry=\"1:1\" sampleFormat=\"UInt8\" orientation=\"{text}\" location=\"inline:hex\">00</Image>"));
        Assert.Equal(orientation, file.Images[0].Orientation);
    }

    [Fact]
    public void Defaults_follow_the_specification()
    {
        using var file = Raw.Read(Raw.File("<Image geometry=\"1:1:1\" sampleFormat=\"Float32\" location=\"inline:hex\">00000000</Image>"));
        var image = file.Images[0];
        Assert.Equal(XisfColorSpace.Gray, image.ColorSpace);
        Assert.Equal(XisfPixelStorage.Planar, image.PixelStorage);
        Assert.Equal(XisfImageOrientation.None, image.Orientation);
        Assert.Null(image.Bounds);
        Assert.Equal(0, image.Offset);

        // A floating point image is written with bounds, required by XISF; 0 to 1 when it has none.
        Assert.Contains("bounds=\"0:1\"", Raw.HeaderOf(Raw.Save(file)));
        Assert.Equal(new XisfBounds(0, 1), XisfImage.Create<double>(new double[1], 1, 1).Bounds);
        Assert.Null(XisfImage.Create<byte>(new byte[1], 1, 1).Bounds);
    }

    [Theory]
    [InlineData("geometry=\"2:0:1\"", "positive integer")]
    [InlineData("geometry=\"2:x:1\"", "positive integer")]
    [InlineData("geometry=\"2:2:-1\"", "positive integer")]
    [InlineData("geometry=\"2\"", "dimension")]
    [InlineData("geometry=\"99999999999:1\"", "positive integer")]
    [InlineData("geometry=\"2:2:1\" sampleFormat=\"Int16\"", "not a format")]
    [InlineData("geometry=\"2:2:1\" colorSpace=\"RGB\"", "at least 3 channels")]
    [InlineData("geometry=\"2:2:1\" colorSpace=\"HSV\"", "color space")]
    [InlineData("geometry=\"2:2:1\" pixelStorage=\"Tiled\"", "pixel storage")]
    [InlineData("geometry=\"2:2:1\" bounds=\"0\"", "bounds")]
    [InlineData("geometry=\"2:2:1\" offset=\"x\"", "offset")]
    [InlineData("geometry=\"2:2:1\" orientation=\"45\"", "orientation")]
    [InlineData("sampleFormat=\"UInt8\"", "geometry attribute")]
    public void Bad_image_attributes_are_refused(string attributes, string message)
    {
        if (!attributes.Contains("sampleFormat", StringComparison.Ordinal)) attributes += " sampleFormat=\"UInt8\"";
        var e = Assert.Throws<XisfException>(() => Raw.Read(Raw.File($"<Image {attributes} location=\"inline:hex\">00000000</Image>")));
        Assert.Contains(message, e.Message);
    }

    [Fact]
    public void A_geometry_larger_than_the_pixel_limit_is_refused_before_anything_is_allocated()
    {
        var e = Assert.Throws<XisfLimitExceededException>(() => Raw.Read(Raw.File(
            "<Image geometry=\"100000:100000:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:8\"/>", (2048, new byte[8]))));
        Assert.Equal("MaxPixelCount", e.LimitName);
        Assert.Throws<XisfLimitExceededException>(() => Raw.Read(Raw.File(
            "<Image geometry=\"10:10:1\" sampleFormat=\"UInt8\" location=\"attachment:2048:100\"/>", (2048, new byte[100])), new XisfReadOptions { MaxPixelCount = 99 }));
    }

    [Fact]
    public void Mistakes_of_the_caller_are_refused()
    {
        var image = XisfImage.Create<ushort>(new ushort[4], 2, 2);
        Assert.Throws<InvalidOperationException>(() => image.ReadPixels<float>());
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadChannel<ushort>(1));
        Assert.Throws<ArgumentException>(() => image.CopyPixels<ushort>(new ushort[3]));
        Assert.Throws<ArgumentException>(() => image.ColorSpace = XisfColorSpace.Rgb);
        Assert.Throws<ArgumentOutOfRangeException>(() => image.PixelStorage = (XisfPixelStorage)5);
        Assert.Throws<ArgumentException>(() => XisfImage.Create<ushort>(new ushort[3], 2, 2));
        Assert.Throws<ArgumentException>(() => XisfImage.Create<short>(new short[4], 2, 2));
        Assert.Throws<ArgumentException>(() => XisfImage.Create<byte>(new byte[4], [], 1));
        Assert.Throws<ArgumentException>(() => XisfImage.Create<byte>(new byte[4], [4, 0], 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => XisfImage.Create<byte>(new byte[4], [4], 0));
        Assert.Throws<ArgumentException>(() => image.SetPixels<byte>(new byte[3]));
    }

    [Fact]
    public void SetPixels_replaces_the_samples_and_their_format()
    {
        var image = XisfImage.Create<ushort>(new ushort[4], 2, 2);
        image.SetPixels<float>(new float[] { 1, 2, 3, 4 });
        Assert.Equal(XisfSampleFormat.Float32, image.SampleFormat);
        Assert.Equal(new float[] { 1, 2, 3, 4 }, image.ReadPixels<float>());
    }

    [Fact]
    public void Rgb_images_with_an_alpha_channel_are_accepted()
    {
        var image = XisfImage.Create<byte>(new byte[16], 2, 2, 4);
        image.ColorSpace = XisfColorSpace.Rgb;
        var file = new XisfFile();
        file.Images.Add(image);
        using var read = Raw.RoundTrip(file);
        Assert.Equal(XisfColorSpace.Rgb, read.Images[0].ColorSpace);
        Assert.Equal(4, read.Images[0].ChannelCount);
    }

    [Fact]
    public async Task Reading_can_be_cancelled()
    {
        var created = new XisfFile();
        created.Images.Add(XisfImage.Create<byte>(new byte[3 << 20], 1024, 1024, 3));
        using var opened = XisfFile.Open(new MemoryStream(Raw.Save(created)));
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => opened.Images[0].ReadPixels<byte>(cancellationToken: cancel.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opened.Images[0].ReadPixelsAsync<byte>(cancellationToken: cancel.Token));
    }

    [Fact]
    public void Opening_can_be_cancelled_like_reading()
    {
        // Open reads the values of the properties with the header: it takes a token, as OpenAsync, Read and ReadAsync do.
        byte[] bytes = Raw.File("<Property id=\"A\" type=\"Int32\" value=\"1\"/>");
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => XisfFile.Open(new MemoryStream(bytes), cancellationToken: cancel.Token));
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("a.xisf"), bytes);
        Assert.Throws<OperationCanceledException>(() => XisfFile.Open(folder.File("a.xisf"), cancellationToken: cancel.Token));
        using var opened = XisfFile.Open(folder.File("a.xisf"), cancellationToken: CancellationToken.None);
        Assert.Equal(1, opened.Properties.GetValue<int>("A"));
    }
}
