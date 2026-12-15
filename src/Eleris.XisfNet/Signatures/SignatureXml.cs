using System.Xml;

namespace Eleris.XisfNet.Signatures;

/// <summary>
/// A node of the exact tree of the header that signatures are computed on. <see cref="System.Xml.Linq"/> forgets the prefix of each name
/// and how a namespace was declared, which canonical XML needs; this tree keeps them, as the reader reported them.
/// </summary>
internal abstract class SigNode
{
    public SigElement? Parent { get; internal set; }
}

internal sealed class SigText(string value) : SigNode
{
    public string Value { get; } = value;
}

internal sealed class SigComment(string value) : SigNode
{
    public string Value { get; } = value;
}

internal sealed class SigProcessingInstruction(string target, string data) : SigNode
{
    public string Target { get; } = target;
    public string Data { get; } = data;
}

/// <summary>An attribute that is not a namespace declaration.</summary>
internal sealed record SigAttribute(string Prefix, string LocalName, string NamespaceUri, string Value);

/// <summary>A namespace declaration: <c>xmlns="uri"</c> has the prefix "".</summary>
internal readonly record struct SigNamespace(string Prefix, string Uri);

internal sealed class SigElement(string prefix, string localName, string namespaceUri) : SigNode
{
    public string Prefix { get; } = prefix;
    public string LocalName { get; } = localName;
    public string NamespaceUri { get; } = namespaceUri;
    // Allocated on first use: most elements of a header have few attributes, no namespace declaration, and often no child.
    private List<SigAttribute>? _attributes;
    private List<SigNamespace>? _namespaces;
    private List<SigNode>? _children;

    public IReadOnlyList<SigAttribute> Attributes => (IReadOnlyList<SigAttribute>?)_attributes ?? [];
    public IReadOnlyList<SigNamespace> Namespaces => (IReadOnlyList<SigNamespace>?)_namespaces ?? [];
    public IReadOnlyList<SigNode> Children => (IReadOnlyList<SigNode>?)_children ?? [];

    internal void AddAttribute(SigAttribute attribute) => (_attributes ??= []).Add(attribute);
    internal void AddNamespace(SigNamespace ns) => (_namespaces ??= []).Add(ns);
    internal void AddChild(SigNode child) => (_children ??= []).Add(child);

    public bool Is(string ns, string localName) => LocalName == localName && NamespaceUri == ns;

    public IEnumerable<SigElement> Elements() => Children.OfType<SigElement>();

    /// <summary>The value of an attribute without a namespace, or null.</summary>
    public string? Attribute(string localName)
    {
        foreach (var a in Attributes)
            if (a.NamespaceUri.Length == 0 && a.LocalName == localName) return a.Value;
        return null;
    }

    /// <summary>The concatenated text of the children (not of the descendants).</summary>
    public string Text()
    {
        if (Children.Count == 1 && Children[0] is SigText single) return single.Value;
        return string.Concat(Children.OfType<SigText>().Select(t => t.Value));
    }

    /// <summary>The element and its descendants, in document order, without recursion.</summary>
    public IEnumerable<SigElement> DescendantsAndSelf()
    {
        var stack = new Stack<SigElement>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var e = stack.Pop();
            yield return e;
            for (int i = e.Children.Count - 1; i >= 0; i--)
                if (e.Children[i] is SigElement child) stack.Push(child);
        }
    }
}

/// <summary>
/// The header as signatures see it: the nodes before the root element, the root, and what follows it. XISF puts a detached signature
/// after the root element, so a signed header has two top-level elements: it is an XML fragment, not a document.
/// </summary>
internal sealed class SigDocument(List<SigNode> before, SigElement root, List<SigNode> after)
{
    public List<SigNode> Before { get; } = before;
    public SigElement Root { get; } = root;

    /// <summary>The top-level nodes after the root: comments, processing instructions, and the detached signature.</summary>
    public List<SigNode> After { get; } = after;

    public IEnumerable<SigElement> AllElements() =>
        Before.Append(Root).Concat(After).OfType<SigElement>().SelectMany(e => e.DescendantsAndSelf());

    /// <summary>
    /// Parses a header with the limits of the reader: no DTD, no external resource, a nesting depth and a size bound. Only whitespace,
    /// comments and processing instructions may surround the elements at the top level.
    /// </summary>
    public static SigDocument Parse(ReadOnlyMemory<byte> header, int maxDepth)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            ConformanceLevel = ConformanceLevel.Fragment,
            MaxCharactersInDocument = Math.Max(1, header.Length),
            CloseInput = true,
            IgnoreWhitespace = false,
            IgnoreComments = false,
            IgnoreProcessingInstructions = false,
        };
        var before = new List<SigNode>();
        var after = new List<SigNode>();
        var top = new List<SigElement>();
        SigElement? current = null;
        try
        {
            using var reader = XmlReader.Create(new ReadOnlyMemoryStream(header), settings);
            while (reader.Read())
            {
                if (reader.Depth > maxDepth)
                    throw new XisfLimitExceededException($"The elements of the XML header are nested deeper than MaxXmlDepth ({maxDepth}) levels.",
                        nameof(XisfReadOptions.MaxXmlDepth));
                SigNode? node = null;
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        var element = new SigElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
                        bool empty = reader.IsEmptyElement;
                        while (reader.MoveToNextAttribute())
                        {
                            if (reader.NamespaceURI == "http://www.w3.org/2000/xmlns/")
                                element.AddNamespace(new SigNamespace(reader.Prefix.Length == 0 ? "" : reader.LocalName, reader.Value));
                            else
                                element.AddAttribute(new SigAttribute(reader.Prefix, reader.LocalName, reader.NamespaceURI, reader.Value));
                        }
                        reader.MoveToElement();
                        Add(element);
                        if (!empty) current = element;
                        continue;
                    case XmlNodeType.EndElement:
                        current = current!.Parent;
                        continue;
                    case XmlNodeType.Text:
                    case XmlNodeType.CDATA:
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.SignificantWhitespace:
                        if (current is null)
                        {
                            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
                                throw new XisfException("The XML header holds text outside its elements.");
                            continue;
                        }
                        node = new SigText(reader.Value);
                        break;
                    case XmlNodeType.Comment:
                        node = new SigComment(reader.Value);
                        break;
                    case XmlNodeType.ProcessingInstruction:
                        node = new SigProcessingInstruction(reader.Name, reader.Value);
                        break;
                    case XmlNodeType.XmlDeclaration:
                        continue;
                    default:
                        throw new XisfException($"The XML header holds a node of type {reader.NodeType}, which XISF does not use.");
                }
                Add(node);
            }
        }
        catch (XmlException e)
        {
            throw new XisfException($"The XML header is not valid XML: {e.Message}", e);
        }
        if (top.Count == 0) throw new XisfException("The XML header has no root element.");
        return new SigDocument(before, top[0], after);

        void Add(SigNode node)
        {
            if (current is not null)
            {
                node.Parent = current;
                current.AddChild(node);
            }
            else if (node is SigElement e)
            {
                top.Add(e);
                if (top.Count > 1) after.Add(e);
            }
            else
            {
                (top.Count == 0 ? before : after).Add(node);
            }
        }
    }
}

/// <summary>A read-only stream over memory, so that the header is parsed without being copied.</summary>
internal sealed class ReadOnlyMemoryStream(ReadOnlyMemory<byte> memory) : Stream
{
    private int _position;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => memory.Length;
    public override long Position { get => _position; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        int n = Math.Min(buffer.Length, memory.Length - _position);
        memory.Span.Slice(_position, n).CopyTo(buffer);
        _position += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
