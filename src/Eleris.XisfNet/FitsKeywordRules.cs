using System.Text.RegularExpressions;

namespace Eleris.XisfNet;

/// <summary>
/// The rules of section 11.6 for the <c>FITSKeyword</c> elements a save writes: the name, value and comment "must comply" with the
/// requirements of version 4.0 of the FITS standard for header keywords (its section 4.1.2), names are not padded, and encoders "should
/// not pad keyword values". A keyword read from a file is kept as written; a save writes it as these rules want, or refuses it.
/// </summary>
internal static partial class FitsKeywordRules
{
    /// <summary>The longest name of a FITS keyword (FITS 4.0, section 4.1.2.1).</summary>
    private const int MaxNameLength = 8;

    /// <summary>
    /// The roots of the indexed keywords of the FITS 4.0 standard, whose index counter "shall not have leading zeroes" (<c>NAXIS1</c>, not
    /// <c>NAXIS001</c>). The rule applies to these only: a keyword of another program may end with digits of its own.
    /// </summary>
    private static readonly HashSet<string> IndexedRoots = new(StringComparer.Ordinal)
    {
        "NAXIS", "PTYPE", "PSCAL", "PZERO", "TBCOL", "TFORM", "TTYPE", "TUNIT", "TSCAL", "TZERO", "TNULL", "TDISP", "TDIM", "TDMIN", "TDMAX",
        "TLMIN", "TLMAX", "CTYPE", "CRPIX", "CRVAL", "CDELT", "CROTA", "CUNIT", "CRDER", "CSYER", "PC", "CD", "PV", "PS",
    };

    /// <summary>
    /// The attributes of a keyword as section 11.6 wants them: the name without padding and in upper case, the value without padding, and
    /// the value of commentary keywords (<c>COMMENT</c>, <c>HISTORY</c> and the blank name) empty, their text in the comment.
    /// </summary>
    /// <exception cref="InvalidOperationException">The name or the value breaks a rule of FITS 4.0 that the library cannot correct.</exception>
    public static (string Name, string Value, string Comment) Attributes(XisfFitsKeyword keyword)
    {
        // Only ASCII letters are put in upper case: a letter beyond ASCII that the invariant culture maps to one (U+0131, dotless i) must
        // not turn an invalid name into a valid one.
        string name = string.Create(keyword.Name.Trim().Length, keyword.Name.Trim(), static (span, text) =>
        {
            for (int i = 0; i < span.Length; i++) span[i] = char.IsAsciiLetterLower(text[i]) ? (char)(text[i] - 32) : text[i];
        });
        string value = keyword.Value.Trim();
        CheckName(name);
        if (name is "COMMENT" or "HISTORY" or "")
        {
            // Section 11.6: the value "must be an empty string for these keywords".
            if (value.Length == 0) return (name, "", keyword.Comment);
            return (name, "", keyword.Comment.Length == 0 ? value : value + " " + keyword.Comment);
        }
        if (value.Length > 0 && !IsValue(value))
            throw new InvalidOperationException(XisfException.Bounded(
                $"The FITS keyword {name} has the value '{XisfText.Shorten(value)}', which is not a FITS value: a string in single quotes, T or F, an integer, a real or a complex number (section 11.6, FITS 4.0 section 4.2)."));
        return (name, value, keyword.Comment);
    }

    private static void CheckName(string name)
    {
        if (name.Length > MaxNameLength || !NamePattern().IsMatch(name))
            throw new InvalidOperationException(XisfException.Bounded(
                $"The FITS keyword name '{XisfText.Shorten(name)}' is not valid: at most 8 characters among A-Z, 0-9, '-' and '_' (section 11.6, FITS 4.0 section 4.1.2.1)."));
        var indexed = IndexedPattern().Match(name);
        if (indexed.Success && IndexedRoots.Contains(indexed.Groups["root"].Value)
            && (HasLeadingZero(indexed.Groups["first"].Value) || HasLeadingZero(indexed.Groups["second"].Value)))
            throw new InvalidOperationException(XisfException.Bounded(
                $"The index of the FITS keyword {name} has a leading zero, which FITS 4.0 does not allow: NAXIS1, not NAXIS001 (section 11.6, FITS 4.0 section 4.1.2.1)."));
    }

    private static bool HasLeadingZero(string digits) => digits.Length > 1 && digits[0] == '0';

    /// <summary>
    /// Whether a value, without padding, is one of the fixed or free format values of FITS 4.0 (section 4.2): a character string in single
    /// quotes (a quote inside doubled), the logical <c>T</c> or <c>F</c>, an integer, a real number (exponent <c>E</c> or <c>D</c>), or a
    /// complex number <c>(re, im)</c>. Two leniencies, for files saved by other programs: the exponent letter may be in lowercase, and a
    /// string may hold characters beyond ASCII (FITS restricts strings to ASCII 32 to 126); control characters are refused.
    /// </summary>
    internal static bool IsValue(string value)
    {
        if (value[0] == '\'')
        {
            if (value.Length < 2 || value[^1] != '\'') return false;
            for (int i = 1; i < value.Length - 1; i++)
            {
                char c = value[i];
                if (char.IsControl(c)) return false;
                if (c != '\'') continue;
                // A quote inside the string is doubled.
                if (i + 1 >= value.Length - 1 || value[i + 1] != '\'') return false;
                i++;
            }
            return true;
        }
        if (value is "T" or "F") return true;
        if (value[0] == '(' && value[^1] == ')')
        {
            int comma = value.IndexOf(',');
            return comma > 0 && IsNumber(value.AsSpan(1, comma - 1).Trim()) && IsNumber(value.AsSpan(comma + 1, value.Length - comma - 2).Trim());
        }
        return IsNumber(value);
    }

    /// <summary>
    /// Whether a text is an integer or a real number of FITS: <c>[+-]?(digits[.digits]|.digits)([EeDd][+-]?digits)?</c>. Read in one pass:
    /// a value comes from a file, and a regular expression with two runs of digits would take quadratic time on a long one.
    /// </summary>
    private static bool IsNumber(ReadOnlySpan<char> t)
    {
        int i = 0;
        if (i < t.Length && t[i] is '+' or '-') i++;
        int integer = Digits(t, ref i), fraction = 0;
        if (i < t.Length && t[i] == '.')
        {
            i++;
            fraction = Digits(t, ref i);
        }
        if (integer == 0 && fraction == 0) return false;
        if (i < t.Length && t[i] is 'E' or 'e' or 'D' or 'd')
        {
            i++;
            if (i < t.Length && t[i] is '+' or '-') i++;
            if (Digits(t, ref i) == 0) return false;
        }
        return i == t.Length;
    }

    private static int Digits(ReadOnlySpan<char> t, ref int i)
    {
        int start = i;
        while (i < t.Length && char.IsAsciiDigit(t[i])) i++;
        return i - start;
    }

    [GeneratedRegex(@"^[A-Z0-9_\-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^(?<root>[A-Z]+)(?<first>[0-9]+)(_(?<second>[0-9]+))?[A-Z]?\z", RegexOptions.CultureInvariant)]
    private static partial Regex IndexedPattern();
}
