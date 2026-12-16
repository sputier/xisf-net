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

    /// <summary>The elements that XISF 1.0 defines: the root, the core elements and the <c>Data</c> child of an embedded block.</summary>
    private static readonly HashSet<string> Defined = new(StringComparer.Ordinal)
    {
        "xisf", "Metadata", "Image", "Property", "Table", "Structure", "Field", "Row", "Cell", "FITSKeyword", "ICCProfile", "RGBWorkingSpace",
        "DisplayFunction", "ColorFilterArray", "Resolution", "Thumbnail", "Reference", "Data",
    };

    /// <summary>Whether an element is one that XISF 1.0 defines.</summary>
    public static bool IsDefined(XElement element) => IsXisf(element.Name) && Defined.Contains(element.Name.LocalName);

    /// <summary>
    /// Refuses an element that XISF 1.0 does not define inside a core element (<paramref name="element"/> and its descendants when
    /// <paramref name="includeSelf"/>, its descendants otherwise): since revision 1, section 9.5 says "core elements shall not contain XML
    /// elements not defined by this specification"; extensions are children of the root. A file read can have them (kept as unknown
    /// elements); a save writes only what the rule allows.
    /// </summary>
    public static void CheckCoreContent(XElement element, bool includeSelf, string context)
    {
        foreach (var e in includeSelf ? element.DescendantsAndSelf() : element.Descendants())
        {
            if (IsDefined(e)) continue;
            throw new InvalidOperationException(XisfException.Bounded(
                $"{context} holds the element '{XisfText.Shorten(IsXisf(e.Name) ? e.Name.LocalName : e.Name.ToString())}', which XISF 1.0 does not define; core elements cannot hold such elements (section 9.5): remove it from UnknownElements before saving."));
        }
    }

    /// <summary>Whether an element is the XISF element of a local name.</summary>
    public static bool Is(XElement element, string localName) => element.Name.LocalName == localName && IsXisf(element.Name);
}
