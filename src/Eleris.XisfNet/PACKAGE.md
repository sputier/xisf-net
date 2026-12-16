# Eleris.XisfNet

A pure managed .NET library (net10.0, no dependency) to read and write **XISF** (Extensible Image Serialization Format) files, the image
format of PixInsight, monolithic and distributed, with all standard codecs.

Reading is safe by default: the decompression ratio and the header are bounded, the sizes of blocks stay large enough for PixInsight
masters, and `XisfReadOptions.Untrusted` also bounds them for files you do not control. Monolithic files and distributed units are read and written: images of any geometry and sample format, properties of every type, FITS keywords,
metadata, checksums and compression (zlib, LZ4, LZ4HC and Zstandard, with byte shuffling), with the pixels of large files read on demand.

```csharp
using Eleris.XisfNet;

// Read: the header now, the pixels when asked.
using (var file = XisfFile.Open("masterLight.xisf"))
{
    XisfImage image = file.Images[0];
    Console.WriteLine($"{image.Width} x {image.Height} x {image.ChannelCount}, {image.SampleFormat}");
    Console.WriteLine(image.Properties.GetValue<string>("Observation:Object:Name"));
    float[] red = image.ReadChannel<float>(0);
}

// Write
var rgb = XisfImage.Create<ushort>(pixels, width: 640, height: 480, channelCount: 3);
rgb.ColorSpace = XisfColorSpace.Rgb;
rgb.FitsKeywords.Add(new XisfFitsKeyword("OBJECT", "'M42'"));
var output = new XisfFile();
output.Images.Add(rgb);
output.Save("m42.xisf", new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
```

* [Documentation](https://github.com/sputier/xisf-net/blob/main/docs/index.md): the guide, with an example for each task
* [API reference](https://github.com/sputier/xisf-net/blob/main/docs/api/index.md)
* [Source code and issues](https://github.com/sputier/xisf-net)

Released under the MIT license.
