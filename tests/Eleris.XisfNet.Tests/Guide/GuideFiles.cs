using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests;

/// <summary>Files for the examples of the guide: what the reader of the guide would have on their disk.</summary>
internal static class GuideFiles
{
    /// <summary>Writes an RGB image of 32-bit floats, planar, and returns it.</summary>
    public static XisfImage Rgb(string path, int width = 8, int height = 6, XisfWriteOptions? options = null)
    {
        var image = XisfImage.Create<float>(Seeds.Samples(width * height * 3, n => n / (float)(width * height * 3)), width, height, channelCount: 3);
        image.ColorSpace = XisfColorSpace.Rgb;
        image.Id = "integration";
        image.Properties.Set("Observation:Object:Name", "M42");
        var file = new XisfFile();
        file.Images.Add(image);
        file.Save(path, options);
        return image;
    }

    /// <summary>A file in memory with one RGB image of 32-bit floats.</summary>
    public static XisfFile InMemory(int width = 8, int height = 6)
    {
        var image = XisfImage.Create<float>(Seeds.Samples(width * height * 3, n => n / (float)(width * height * 3)), width, height, channelCount: 3);
        image.ColorSpace = XisfColorSpace.Rgb;
        var file = new XisfFile();
        file.Images.Add(image);
        return file;
    }
}
