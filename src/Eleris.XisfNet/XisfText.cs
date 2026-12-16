using System.Globalization;

namespace Eleris.XisfNet;

/// <summary>The text forms shared by the reader, the writer and the messages: numbers in attributes, values quoted in a message.</summary>
internal static class XisfText
{
    /// <summary>The longest value quoted whole in a message.</summary>
    private const int MaxQuotedLength = 64;

    /// <summary>
    /// A value for a message: a hostile header can hold attribute values of megabytes. A longer value keeps its first 64 characters, without
    /// splitting a surrogate pair, and ends with <c>...</c>. The message as a whole is still bounded and escaped by <see cref="XisfException"/>.
    /// </summary>
    public static string Shorten(string text)
    {
        if (text.Length <= MaxQuotedLength) return text;
        int length = char.IsHighSurrogate(text[MaxQuotedLength - 1]) ? MaxQuotedLength - 1 : MaxQuotedLength;
        return text[..length] + "...";
    }

    /// <summary>An integer in an attribute.</summary>
    public static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>A real number in an attribute, in the shortest form that reads back as the same value.</summary>
    public static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>A real number of an attribute, in the invariant culture; false when the text is not a number.</summary>
    public static bool TryParse(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
