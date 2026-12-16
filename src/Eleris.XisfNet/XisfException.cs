namespace Eleris.XisfNet;

/// <summary>
/// Thrown when data does not conform to the XISF 1.0 specification: a bad signature, a truncated file, an invalid XML header, a data
/// block outside the file, inconsistent attributes. It is the base of the other exceptions of the library that describe a file.
/// </summary>
public class XisfException : Exception
{
    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">The message that describes the error. A message longer than 1024 characters is shortened in the middle,
    /// and its control, separator and format characters are escaped.</param>
    public XisfException(string message) : base(Bounded(message)) { }

    /// <summary>Creates the exception with a message and the exception that caused it.</summary>
    /// <param name="message">The message that describes the error, shortened and escaped as by <see cref="XisfException(string)"/>.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public XisfException(string message, Exception innerException) : base(Bounded(message), innerException) { }

    /// <summary>The longest message, in characters.</summary>
    internal const int MaxMessageLength = 1024;

    /// <summary>
    /// The messages quote the file (an attribute value, an element name, a digest): a hostile file must not flood a log through them, nor
    /// forge lines in it. A long message keeps its start and its end, where what went wrong is said; control, separator and format
    /// characters and lone surrogates are written as <c>\uXXXX</c>.
    /// </summary>
    internal static string Bounded(string message)
    {
        if (message is null) return null!;
        bool clean = message.Length <= MaxMessageLength;
        for (int i = 0; i < message.Length && clean; i++) clean = !IsUnsafe(message, i);
        if (clean) return message;
        var text = new System.Text.StringBuilder(message.Length);
        for (int i = 0; i < message.Length; i++)
        {
            if (IsUnsafe(message, i)) text.Append($"\\u{(int)message[i]:x4}");
            else text.Append(message[i]);
        }
        if (text.Length <= MaxMessageLength) return text.ToString();
        // The cuts never split a surrogate pair: what is left stays valid UTF-16.
        int head = 640, tail = 320;
        if (char.IsHighSurrogate(text[head - 1])) head--;
        if (char.IsLowSurrogate(text[text.Length - tail])) tail--;
        return $"{text.ToString(0, head)} [... {text.Length - head - tail} characters ...] {text.ToString(text.Length - tail, tail)}";
    }

    /// <summary>
    /// Whether a character of a message must be escaped: a control character, a line or paragraph separator, a format character (the
    /// bidirectional overrides that reorder a line), or half of a surrogate pair that has lost the other half.
    /// </summary>
    private static bool IsUnsafe(string text, int i)
    {
        char c = text[i];
        if (char.IsControl(c)) return true;
        if (char.IsHighSurrogate(c)) return i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1]);
        if (char.IsLowSurrogate(c)) return i == 0 || !char.IsHighSurrogate(text[i - 1]);
        return char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.LineSeparator
            or System.Globalization.UnicodeCategory.ParagraphSeparator or System.Globalization.UnicodeCategory.Format;
    }
}

/// <summary>Thrown when the checksum of a data block does not match its content: the file is damaged.</summary>
public sealed class XisfChecksumException : XisfException
{
    /// <summary>Creates the exception for a block whose digest does not match.</summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="algorithm">The algorithm named by the <c>checksum</c> attribute.</param>
    /// <param name="expected">The digest written in the file, in lowercase hexadecimal.</param>
    /// <param name="actual">The digest of the data, in lowercase hexadecimal.</param>
    public XisfChecksumException(string message, XisfChecksumAlgorithm algorithm, string expected, string actual) : base(message)
    {
        Algorithm = algorithm;
        Expected = expected;
        Actual = actual;
    }

    /// <summary>The algorithm named by the <c>checksum</c> attribute.</summary>
    public XisfChecksumAlgorithm Algorithm { get; }

    /// <summary>The digest written in the file, in lowercase hexadecimal.</summary>
    public string Expected { get; }

    /// <summary>The digest of the data, in lowercase hexadecimal.</summary>
    public string Actual { get; }
}

/// <summary>
/// Thrown when the data of a compressed block cannot be decompressed: the data is malformed (the file is damaged), or the
/// <c>compression</c> attribute names a codec that XISF 1.0 does not define or that this version does not implement. Such a block
/// makes its own data unavailable, not the file: the rest is read, and a save copies the block as it was stored. It is an
/// <see cref="XisfException"/>, so code that catches the errors of a file catches it too.
/// </summary>
public sealed class XisfCompressionException : XisfException
{
    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">The message that describes the error.</param>
    public XisfCompressionException(string message) : base(message) { }

    /// <summary>Creates the exception with a message and the exception that caused it.</summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public XisfCompressionException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// Thrown when a file asks for more than a limit of <see cref="XisfReadOptions"/> allows: a header, a data block or an image larger than
/// the limit. The file may be valid: the message names the limit and says how to raise it, and <see cref="LimitName"/> gives its name.
/// </summary>
public sealed class XisfLimitExceededException : XisfException
{
    /// <summary>
    /// Creates the exception for a limit. The message is followed by how to raise the limit, with a <c>with</c> expression on
    /// <see cref="XisfReadOptions.Default"/>.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="limitName">The name of the option of <see cref="XisfReadOptions"/> that was exceeded.</param>
    public XisfLimitExceededException(string message, string limitName) : this(message, limitName, raisable: true) { }

    /// <summary>Creates the exception; <paramref name="raisable"/> is false when no option can let the file through (the size of an array).</summary>
    internal XisfLimitExceededException(string message, string limitName, bool raisable)
        : base(raisable && limitName is not null ? message + Advice(limitName) : message)
    {
        LimitName = limitName!;
    }

    /// <summary>How to raise a limit, after the message.</summary>
    private static string Advice(string limitName) => limitName == nameof(XisfReadOptions.MaxDecompressionRatio)
        ? $" If the file is expected (an image of nearly one value compresses that much), raise the limit or turn it off: XisfReadOptions.Default with {{ {limitName} = 0 }}."
        : $" If the file is expected, raise the limit: XisfReadOptions.Default with {{ {limitName} = ... }}.";

    /// <summary>The name of the option of <see cref="XisfReadOptions"/> that was exceeded, such as <c>MaxHeaderSize</c>.</summary>
    public string LimitName { get; }
}

/// <summary>
/// Thrown when the data block of a distributed unit, in another file (<c>location="path(...)"</c>) or another resource
/// (<c>location="url(...)"</c>), cannot be reached: a path that leads outside the directories allowed by
/// <see cref="XisfReadOptions.AllowedBlockDirectories"/>, a URL without <see cref="XisfReadOptions.UrlResolver"/>, a file that does not
/// exist or cannot be opened. The header of the unit was read; only the blocks that need the resource are unavailable.
/// </summary>
public sealed class XisfExternalBlockException : XisfException
{
    /// <summary>Creates the exception for a reference.</summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="reference">The path or URL of the <c>location</c> attribute, as written.</param>
    public XisfExternalBlockException(string message, string reference) : base(message)
    {
        Reference = reference;
    }

    /// <summary>Creates the exception for a reference, with the exception that caused it.</summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="reference">The path or URL of the <c>location</c> attribute, as written.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public XisfExternalBlockException(string message, string reference, Exception innerException) : base(message, innerException)
    {
        Reference = reference;
    }

    /// <summary>The path or URL of the <c>location</c> attribute, as written in the header.</summary>
    public string Reference { get; }
}

/// <summary>
/// Thrown by a save in <see cref="XisfSaveMode.CreateNew"/> mode when something already exists at the target path. Nothing was replaced
/// and no temporary file is left behind. It is an <see cref="IOException"/>; catch it by its type.
/// </summary>
public sealed class XisfFileExistsException : IOException
{
    /// <summary>Creates the exception for a path.</summary>
    /// <param name="fileName">The full path of the file that exists.</param>
    public XisfFileExistsException(string fileName) : this(fileName, null) { }

    /// <summary>Creates the exception for a path, with the exception that reported the problem.</summary>
    /// <param name="fileName">The full path of the file that exists.</param>
    /// <param name="innerException">The exception that reported the problem, or null.</param>
    public XisfFileExistsException(string fileName, Exception? innerException)
        : base($"The file '{fileName ?? throw new ArgumentNullException(nameof(fileName))}' already exists and the save mode does not replace it.", innerException)
    {
        FileName = fileName;
    }

    /// <summary>The full path of the file that exists.</summary>
    public string FileName { get; }
}

/// <summary>Thrown by a read with <see cref="XisfReadOptions.RequireValidSignature"/> when the signature of the file is not valid.</summary>
public sealed class XisfSignatureException : XisfException
{
    /// <summary>Creates the exception for a result.</summary>
    /// <param name="result">The result of the verification.</param>
    public XisfSignatureException(XisfSignatureVerificationResult result)
        : base($"The signature of the XML header is not valid: {(result ?? throw new ArgumentNullException(nameof(result))).Message}")
    {
        Result = result;
    }

    /// <summary>The result of the verification.</summary>
    public XisfSignatureVerificationResult Result { get; }
}
