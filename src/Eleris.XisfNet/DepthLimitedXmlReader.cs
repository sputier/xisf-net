using System.Xml;

namespace Eleris.XisfNet;

/// <summary>
/// An XML reader that refuses elements nested deeper than a limit, as it reads. The header is then parsed in one pass: a first pass that
/// only checked the depth cost as much as building the tree. The tree built up to the refusal is dropped with the exception; a header is
/// at most <see cref="XisfReadOptions.MaxHeaderSize"/> bytes, so the work done before it is bounded.
/// </summary>
internal sealed class DepthLimitedXmlReader(XmlReader inner, int maxDepth) : XmlReader
{
    public override bool Read()
    {
        if (!inner.Read()) return false;
        if (inner.Depth > maxDepth)
            throw new XisfLimitExceededException($"The elements of the XML header are nested deeper than MaxXmlDepth ({maxDepth}) levels.",
                nameof(XisfReadOptions.MaxXmlDepth));
        return true;
    }

    // Everything else is the inner reader's.
    public override int AttributeCount => inner.AttributeCount;
    public override string BaseURI => inner.BaseURI;
    public override int Depth => inner.Depth;
    public override bool EOF => inner.EOF;
    public override bool IsEmptyElement => inner.IsEmptyElement;
    public override string LocalName => inner.LocalName;
    public override string NamespaceURI => inner.NamespaceURI;
    public override XmlNameTable NameTable => inner.NameTable;
    public override XmlNodeType NodeType => inner.NodeType;
    public override string Prefix => inner.Prefix;
    public override ReadState ReadState => inner.ReadState;
    public override string Value => inner.Value;
    public override string GetAttribute(int i) => inner.GetAttribute(i);
    public override string? GetAttribute(string name) => inner.GetAttribute(name);
    public override string? GetAttribute(string name, string? namespaceURI) => inner.GetAttribute(name, namespaceURI);
    public override string? LookupNamespace(string prefix) => inner.LookupNamespace(prefix);
    public override bool MoveToAttribute(string name) => inner.MoveToAttribute(name);
    public override bool MoveToAttribute(string name, string? ns) => inner.MoveToAttribute(name, ns);
    public override bool MoveToElement() => inner.MoveToElement();
    public override bool MoveToFirstAttribute() => inner.MoveToFirstAttribute();
    public override bool MoveToNextAttribute() => inner.MoveToNextAttribute();
    public override bool ReadAttributeValue() => inner.ReadAttributeValue();
    public override void ResolveEntity() => inner.ResolveEntity();
    public override XmlReaderSettings? Settings => inner.Settings;
    public override void Close() => inner.Close();

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}
