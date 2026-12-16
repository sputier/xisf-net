namespace Eleris.XisfNet;

/// <summary>
/// The syntax of a property format specifier (section 8.4.3): tokens <c>name:value</c> separated by semicolons, white space ignored. The
/// library keeps a specifier as text and does not apply it (section 11.1: decoders "claiming support for property format specifiers
/// should apply them"); it checks that what it writes is one.
/// </summary>
internal static class PropertyFormat
{
    /// <summary>
    /// The problem of a format specifier, or null when it follows section 8.4.3: every token is one of <c>width</c>, <c>fill</c>,
    /// <c>align</c>, <c>sign</c>, <c>precision</c>, <c>float</c>, <c>bool</c>, <c>base</c> and <c>unit</c>, with a value of its kind.
    /// </summary>
    public static string? Problem(string format)
    {
        // "White space is irrelevant in a property format specifier and must be ignored."
        string text = string.Concat(format.Where(c => !char.IsWhiteSpace(c)));
        if (text.Length == 0) return "it holds no token";
        foreach (string token in text.Split(';'))
        {
            int colon = token.IndexOf(':');
            if (colon <= 0) return $"the token '{XisfText.Shorten(token)}' is not name:value";
            string name = token[..colon], value = token[(colon + 1)..];
            bool valid = name switch
            {
                "width" or "precision" => PropertyCodec.TryParseInteger(value, 0, int.MaxValue, out _),
                "fill" => value.Length == 1 && char.IsAscii(value[0]),
                "align" => value is "left" or "right" or "center",
                "sign" => value is "auto" or "force",
                "float" => value is "auto" or "scientific" or "fixed",
                "bool" => value is "alpha" or "numeric",
                "base" => value is "bin" or "oct" or "dec" or "hex",
                "unit" => value.Length > 0,
                _ => false,
            };
            if (!valid) return $"the token '{XisfText.Shorten(token)}' is not one of section 8.4.3";
        }
        return null;
    }

    /// <summary>Throws the <see cref="ArgumentException"/> of a format that is not valid for a property of a type.</summary>
    public static void CheckArgument(string? format, XisfPropertyType type, string parameterName)
    {
        if (format is null) return;
        if (type == XisfPropertyType.TimePoint)
            throw new ArgumentException("Format specifiers are not applicable to TimePoint properties (section 8.4.3.1).", parameterName);
        if (Problem(format) is { } problem)
            throw new ArgumentException($"The format '{XisfText.Shorten(format)}' is not a format specifier: {problem}.", parameterName);
    }

    /// <summary>Throws the <see cref="InvalidOperationException"/> of a save that meets a format read from a file that is not valid.</summary>
    public static void CheckSave(string? format, XisfPropertyType type, string owner)
    {
        if (format is null) return;
        if (type == XisfPropertyType.TimePoint)
            throw new InvalidOperationException(XisfException.Bounded($"{owner} is a TimePoint with a format, which is not allowed (section 8.4.3.1)."));
        if (Problem(format) is { } problem)
            throw new InvalidOperationException(XisfException.Bounded(
                $"{owner} has the format '{XisfText.Shorten(format)}', which is not a format specifier (section 8.4.3): {problem}."));
    }
}
