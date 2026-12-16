using System.Globalization;

namespace Eleris.XisfNet;

/// <summary>
/// The attributes that the <c>Image</c> element (section 11.5) and the <c>Thumbnail</c> element (section 11.12) share, parsed with the
/// same rules. The values quoted in the messages are shortened: a hostile header can hold attribute values of megabytes.
/// </summary>
internal static class ImageAttributes
{
    /// <summary>
    /// The sizes of a <c>geometry</c> attribute already split at its colons: dimensions, then the number of channels. Each is a positive
    /// integer, and their product, the number of samples, is at most <paramref name="maxPixelCount"/>; it is checked before each
    /// multiplication, so that no product overflows.
    /// </summary>
    /// <param name="parts">The parts of the attribute, at least one.</param>
    /// <param name="geometry">The whole attribute, for the messages.</param>
    /// <param name="context">Names the element in the messages.</param>
    /// <param name="maxPixelCount">The limit of <see cref="XisfReadOptions.MaxPixelCount"/>.</param>
    /// <param name="samples">The number of samples.</param>
    public static int[] ParseSizes(string[] parts, string geometry, string context, long maxPixelCount, out long samples)
    {
        var sizes = new int[parts.Length];
        samples = 1;
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out sizes[i]) || sizes[i] < 1)
                throw new XisfException($"{context}: the geometry '{XisfText.Shorten(geometry)}' has a size that is not a positive integer: '{XisfText.Shorten(parts[i])}'.");
            if (sizes[i] > maxPixelCount / samples)
                throw new XisfLimitExceededException($"{context}: the geometry '{XisfText.Shorten(geometry)}' has more samples than MaxPixelCount ({maxPixelCount}).",
                    nameof(XisfReadOptions.MaxPixelCount));
            samples *= sizes[i];
        }
        return sizes;
    }

    /// <summary>The <c>pixelStorage</c> attribute, in any case; <see cref="XisfPixelStorage.Planar"/> when it is absent.</summary>
    public static XisfPixelStorage ParsePixelStorage(string? text, string context) => text?.Trim().ToLowerInvariant() switch
    {
        null or "planar" => XisfPixelStorage.Planar,
        "normal" => XisfPixelStorage.Normal,
        _ => throw new XisfException($"{context}: the pixel storage '{XisfText.Shorten(text)}' is neither 'Planar' nor 'Normal'."),
    };

    /// <summary>The <c>colorSpace</c> attribute, which needs at least the channels of its color space; null when it is absent.</summary>
    public static XisfColorSpace? ParseColorSpace(string? text, int channels, string context)
    {
        if (text is null) return null;
        if (!SampleFormats.TryParseColorSpace(text, out var space))
            throw new XisfException($"{context}: the color space '{XisfText.Shorten(text)}' is not Gray, RGB or CIELab.");
        if (channels < SampleFormats.NominalChannels(space))
            throw new XisfException(
                $"{context}: the color space {XisfText.Shorten(text)} needs at least {SampleFormats.NominalChannels(space)} channels, but the geometry has {channels}.");
        return space;
    }

    /// <summary>
    /// The <c>bounds</c> attribute, <c>lower:upper</c>; null when it is absent. The order of the two values is not checked here.
    /// </summary>
    /// <param name="text">The attribute, or null.</param>
    /// <param name="context">Names the element in the messages.</param>
    /// <param name="finite">Whether infinities and NaN are refused (a thumbnail); the bounds of an image are kept as read.</param>
    public static (double Lower, double Upper)? ParseBounds(string? text, string context, bool finite)
    {
        if (text is null) return null;
        string[] parts = text.Split(':');
        if (parts.Length == 2 && XisfText.TryParse(parts[0], out double lower) && XisfText.TryParse(parts[1], out double upper)
            && (!finite || (double.IsFinite(lower) && double.IsFinite(upper))))
            return (lower, upper);
        throw new XisfException($"{context}: the bounds '{XisfText.Shorten(text)}' are not lower:upper.");
    }
}
