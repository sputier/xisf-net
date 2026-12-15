namespace Eleris.XisfNet;

/// <summary>
/// A FITS header keyword kept with an image (a <c>FITSKeyword</c> element). The value and the comment are kept as text, exactly as
/// written: a string value keeps its single quotes (<c>'M42'</c>), a number keeps its digits.
/// </summary>
public sealed record XisfFitsKeyword
{
    /// <summary>Creates a keyword.</summary>
    /// <param name="name">The name of the keyword, such as <c>EXPTIME</c>.</param>
    /// <param name="value">The value as FITS writes it: <c>'text'</c> with quotes for a string, digits for a number, empty for none.</param>
    /// <param name="comment">The comment, or empty.</param>
    public XisfFitsKeyword(string name, string value = "", string comment = "")
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(comment);
        Name = name;
        Value = value;
        Comment = comment;
    }

    /// <summary>The name of the keyword, such as <c>EXPTIME</c>.</summary>
    public string Name { get; }

    /// <summary>The value as written: <c>'text'</c> with quotes for a string, digits for a number, empty for none.</summary>
    public string Value { get; }

    /// <summary>The comment, or empty.</summary>
    public string Comment { get; }

    /// <summary>The value without the quotes of a FITS string (<c>'M42'</c> gives <c>M42</c>, a doubled quote gives one, trailing spaces are
    /// removed); other values are returned as written.</summary>
    public string UnquotedValue
    {
        get
        {
            string v = Value.Trim();
            if (v.Length >= 2 && v[0] == '\'' && v[^1] == '\'')
                return v[1..^1].Replace("''", "'", StringComparison.Ordinal).TrimEnd();
            return Value;
        }
    }
}
