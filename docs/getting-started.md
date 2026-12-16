# Getting started

Eleris.XisfNet targets .NET 10 and has no dependency.

```shell
dotnet add package Eleris.XisfNet
```

## Read an image

[`XisfFile.Open`](files.md#open-or-read) reads the XML header of a file and keeps the file open: the pixels are read only when you ask for them, so opening a file of several hundred megabytes is immediate.

<!-- example: start-read -->
```csharp
using Eleris.XisfNet;

using var file = XisfFile.Open("masterLight.xisf");

foreach (XisfImage image in file.Images)
    Console.WriteLine($"{image.Id}: {image.Width} x {image.Height}, {image.ChannelCount} channel(s), {image.SampleFormat}, {image.ColorSpace}");

XisfImage light = file.Images[0];
Console.WriteLine($"Target: {light.Properties.GetValue<string>("Observation:Object:Name")}");
Console.WriteLine($"Exposure: {light.FitsKeywords.First(k => k.Name == "EXPTIME").Value} s");

// One channel, or every channel in planar or normal (interleaved) order.
float[] red = light.ReadChannel<float>(0);
float[] rgb = light.ReadPixels<float>(XisfPixelStorage.Normal);
Console.WriteLine($"First pixel: R {rgb[0]}, G {rgb[1]}, B {rgb[2]}");
```
<!-- /example -->

On the master light of an integration made by PixInsight 1.9.3 (three Float32 RGB images of 4144 x 2822 pixels), this prints:

```text
integration: 4144 x 2822, 3 channel(s), Float32, Rgb
rejection_low: 4144 x 2822, 3 channel(s), Float32, Rgb
rejection_high: 4144 x 2822, 3 channel(s), Float32, Rgb
Target: IC1396
Exposure: 300.000 s
First pixel: R 0.0020205018, G 0.0047316183, B 0.00238647
```

## Write an image

<!-- example: start-write -->
```csharp
using Eleris.XisfNet;

// 640 x 480 pixels, three channels in planar order: all the red samples, then the green ones, then the blue ones.
var pixels = new ushort[640 * 480 * 3];
for (int i = 0; i < pixels.Length; i++)
    pixels[i] = (ushort)(i % 65536);

var image = XisfImage.Create<ushort>(pixels, width: 640, height: 480, channelCount: 3);
image.ColorSpace = XisfColorSpace.Rgb;
image.ImageType = "Light";
image.FitsKeywords.Add(new XisfFitsKeyword("OBJECT", "'M42'", "name of the target"));
image.Properties.Set("Observation:Object:Name", "M42")
                .Set("Instrument:ExposureTime", 300.0);

var file = new XisfFile();
file.Images.Add(image);
file.Save("m42.xisf", new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256 });
```
<!-- /example -->

The file is written to a temporary file first, then moved over the target: a failure never leaves half a file. See [Files](files.md) for the options, [Images](images.md) for the pixels, and [Properties](properties.md) for the metadata. `SaveDistributed("m42.xish")` writes a distributed unit instead, a header file and a data blocks file: see [Distributed units](distributed.md).

## Build from source

You need the .NET 10 SDK.

```shell
dotnet build -c Release
dotnet test -c Release
```
