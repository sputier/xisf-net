namespace Eleris.XisfNet.Compression;

/// <summary>Thrown when compressed data is malformed and cannot be decoded.</summary>
internal sealed class XisfCompressionException : Exception
{
    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">The message that describes the error.</param>
    public XisfCompressionException(string message) : base(message) { }
}
