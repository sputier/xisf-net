namespace Eleris.XisfNet.Compression;

/// <summary>
/// Thrown when the compressed data of a block is malformed and cannot be decoded: the file is damaged. It is an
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
