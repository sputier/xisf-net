using System.Xml.Linq;

namespace Eleris.XisfNet;

/// <summary>The names of the XISF 1.0 format: signature, namespaces, elements.</summary>
internal static class XisfNames
{
    /// <summary>The 8 bytes at the start of a monolithic file.</summary>
    public static ReadOnlySpan<byte> Signature => "XISF0100"u8;

    /// <summary>The size of the fixed part before the XML header: signature, header length, reserved field.</summary>
    public const int PreambleSize = 16;

    public const string Namespace = "http://www.pixinsight.com/xisf";
    public const string SchemaInstanceNamespace = "http://www.w3.org/2001/XMLSchema-instance";
    public const string SchemaLocation = "http://www.pixinsight.com/xisf http://pixinsight.com/xisf/xisf-1.0.xsd";
    public const string Version = "1.0";

    public static readonly XNamespace Ns = Namespace;

    /// <summary>Whether a name is in the XISF namespace. Elements without a namespace are accepted too, as written by some programs.</summary>
    public static bool IsXisf(XName name) => name.NamespaceName is Namespace or "";

    /// <summary>Whether an element is the XISF element of a local name.</summary>
    public static bool Is(XElement element, string localName) => element.Name.LocalName == localName && IsXisf(element.Name);
}
