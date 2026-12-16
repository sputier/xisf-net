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
        string name = keyword.Name.Trim().ToUpperInvariant();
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
                $"The FITS keyword {name} has the value '{XisfText.Shorten(value)}', which is not a FITS value: a string in single quotes, T or F, an integer, a real or a complex number (FITS 4.0, section 4.2, required by section 11.6)."));
        return (name, value, keyword.Comment);
    }

    private static void CheckName(string name)
    {
        if (name.Length > MaxNameLength || !NamePattern().IsMatch(name))
            throw new InvalidOperationException(XisfException.Bounded(
                $"The FITS keyword name '{XisfText.Shorten(name)}' is not valid: at most 8 characters among A-Z, 0-9, '-' and '_' (FITS 4.0, section 4.1.2.1, required by section 11.6)."));
        var indexed = IndexedPattern().Match(name);
        if (indexed.Success && IndexedRoots.Contains(indexed.Groups["root"].Value)
            && (HasLeadingZero(indexed.Groups["first"].Value) || HasLeadingZero(indexed.Groups["second"].Value)))
            throw new InvalidOperationException(XisfException.Bounded(
                $"The index of the FITS keyword {name} has a leading zero, which FITS 4.0 does not allow (NAXIS1, not NAXIS001: section 4.1.2.1, required by section 11.6)."));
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
        return value is "T" or "F" || NumberPattern().IsMatch(value) || ComplexPattern().IsMatch(value);
    }

    [GeneratedRegex(@"^[A-Z0-9_\-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^(?<root>[A-Z]+)(?<first>[0-9]+)(_(?<second>[0-9]+))?[A-Z]?\z", RegexOptions.CultureInvariant)]
    private static partial Regex IndexedPattern();

    private const string Number = @"[+\-]?([0-9]+\.?[0-9]*|\.[0-9]+)([EeDd][+\-]?[0-9]+)?";

    [GeneratedRegex(@"^" + Number + @"\z", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"^\(\s*" + Number + @"\s*,\s*" + Number + @"\s*\)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ComplexPattern();
}
