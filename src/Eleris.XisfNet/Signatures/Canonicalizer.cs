using System.Text;

namespace Eleris.XisfNet.Signatures;

/// <summary>The canonical XML methods the library implements.</summary>
internal enum CanonicalMethod
{
    /// <summary>Canonical XML 1.0 (http://www.w3.org/TR/2001/REC-xml-c14n-20010315).</summary>
    Inclusive10,

    /// <summary>Canonical XML 1.1 (http://www.w3.org/2006/12/xml-c14n11).</summary>
    Inclusive11,

    /// <summary>Exclusive XML Canonicalization 1.0 (http://www.w3.org/2001/10/xml-exc-c14n#).</summary>
    Exclusive,
}

/// <summary>Raised when canonical XML cannot be produced faithfully for a subset (an xml:base to join in Canonical XML 1.1).</summary>
internal sealed class CanonicalizationNotSupportedException(string message) : Exception(message);

/// <summary>
/// Canonical XML 1.0 and 1.1, and Exclusive XML Canonicalization 1.0, of the subtree of an element (a document subset whose apex is that
/// element, as an XML signature reference or its <c>SignedInfo</c> selects it), or of a whole document. The work is linear in the size of
/// the tree, plus the sorting of the attributes of each element; nothing is recursive.
/// </summary>
internal sealed class Canonicalizer
{
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    private readonly CanonicalMethod _method;
    private readonly bool _withComments;
    private readonly SigElement? _excluded;
    private readonly HashSet<string> _inclusivePrefixes;
    private readonly Utf8Sink _sink;

    // The namespaces in scope, and those rendered by the output ancestors, by prefix; with logs to undo the changes of each element.
    private readonly Dictionary<string, string> _inScope = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _rendered = new(StringComparer.Ordinal);
    private readonly List<(Dictionary<string, string> Map, string Prefix, string? Previous)> _undo = [];
    private readonly Stack<int> _undoMarks = new();

    // Buffers reused from one element to the next.
    private readonly List<SigNamespace> _output = [];
    private readonly List<SigAttribute> _sorted = [];
    private readonly HashSet<string> _utilized = new(StringComparer.Ordinal);

    private Canonicalizer(CanonicalMethod method, bool withComments, SigElement? excluded, IEnumerable<string>? inclusivePrefixes, Action<ReadOnlySpan<byte>> output)
    {
        _method = method;
        _withComments = withComments;
        _excluded = excluded;
        _inclusivePrefixes = new HashSet<string>(inclusivePrefixes ?? [], StringComparer.Ordinal);
        _sink = new Utf8Sink(output);
    }

    /// <summary>
    /// Writes the canonical form of the subtree of <paramref name="apex"/>, in the context of its ancestors (the namespaces in scope and,
    /// for the inclusive methods, the <c>xml:</c> attributes they pass down).
    /// </summary>
    /// <param name="apex">The element whose subtree is written.</param>
    /// <param name="method">The canonicalization method.</param>
    /// <param name="withComments">Whether comments are written.</param>
    /// <param name="excluded">An element left out with its subtree (the signature, for the enveloped-signature transform), or null.</param>
    /// <param name="inclusivePrefixes">The InclusiveNamespaces PrefixList of Exclusive XML Canonicalization ("" for #default).</param>
    /// <param name="output">Receives the UTF-8 bytes, in chunks.</param>
    public static void Element(SigElement apex, CanonicalMethod method, bool withComments, SigElement? excluded, IEnumerable<string>? inclusivePrefixes,
        Action<ReadOnlySpan<byte>> output)
    {
        var c = new Canonicalizer(method, withComments, excluded, inclusivePrefixes, output);
        c.WriteApex(apex);
        c._sink.Flush();
    }

    /// <summary>Writes the canonical form of a whole document: the nodes around the root element, then the root element.</summary>
    public static void Document(SigDocument document, CanonicalMethod method, bool withComments, SigElement? excluded, IEnumerable<string>? inclusivePrefixes,
        Action<ReadOnlySpan<byte>> output)
    {
        var c = new Canonicalizer(method, withComments, excluded, inclusivePrefixes, output);
        foreach (var node in document.Before)
            if (c.WriteTopLevel(node)) c._sink.Append('\n');
        c.WriteApex(document.Root);
        foreach (var node in document.After)
        {
            if (node is SigElement) throw new CanonicalizationNotSupportedException("The header has more than one top-level element: it is not a document.");
            if (!IsRendered(node, withComments)) continue;
            c._sink.Append('\n');
            c.WriteTopLevel(node);
        }
        c._sink.Flush();
    }

    /// <summary>Canonicalizes into an array, for the small <c>SignedInfo</c> element.</summary>
    public static byte[] ElementToArray(SigElement apex, CanonicalMethod method, bool withComments, IEnumerable<string>? inclusivePrefixes)
    {
        using var buffer = new MemoryStream();
        Element(apex, method, withComments, null, inclusivePrefixes, chunk => buffer.Write(chunk));
        return buffer.ToArray();
    }

    private static bool IsRendered(SigNode node, bool withComments) => node is SigProcessingInstruction || (node is SigComment && withComments);

    private bool WriteTopLevel(SigNode node)
    {
        if (!IsRendered(node, _withComments)) return false;
        WriteLeaf(node);
        return true;
    }

    // ---- The apex: its context ----

    private void WriteApex(SigElement apex)
    {
        // The namespaces in scope at the apex: its own, and those of its ancestors that it does not redeclare.
        var ancestors = new List<SigElement>();
        for (var a = apex.Parent; a is not null; a = a.Parent) ancestors.Add(a);
        for (int i = ancestors.Count - 1; i >= 0; i--)
            foreach (var ns in ancestors[i].Namespaces)
                _inScope[ns.Prefix] = ns.Uri;

        // The xml: attributes that the inclusive methods pass from the ancestors to the apex, the nearest first.
        List<SigAttribute>? inherited = null;
        if (_method == CanonicalMethod.Inclusive11
            && ancestors.Any(e => e.Attributes.Any(a => a.NamespaceUri == XmlNamespace && a.LocalName == "base")))
            throw new CanonicalizationNotSupportedException("An ancestor of the signed element has an xml:base attribute, which Canonical XML 1.1 joins; it is not supported.");
        if (_method != CanonicalMethod.Exclusive)
        {
            var seen = new HashSet<string>(apex.Attributes.Where(a => a.NamespaceUri == XmlNamespace).Select(a => a.LocalName), StringComparer.Ordinal);
            foreach (var ancestor in ancestors)
                foreach (var a in ancestor.Attributes)
                {
                    if (a.NamespaceUri != XmlNamespace || !seen.Add(a.LocalName)) continue;
                    // Canonical XML 1.1 inherits xml:lang and xml:space only (xml:base, which it joins, is refused above).
                    if (_method == CanonicalMethod.Inclusive11 && a.LocalName is not ("lang" or "space")) continue;
                    (inherited ??= []).Add(a);
                }
        }
        WriteTree(apex, inherited);
    }

    // ---- The tree ----

    private void WriteTree(SigElement apex, List<SigAttribute>? inherited)
    {
        // Each entry is an element to open (Closing false) or to close (Closing true), or a leaf.
        var stack = new Stack<(SigNode Node, bool Closing)>();
        stack.Push((apex, false));
        while (stack.Count > 0)
        {
            var (node, closing) = stack.Pop();
            if (node is not SigElement element)
            {
                WriteLeaf(node);
                continue;
            }
            if (closing)
            {
                _sink.Append("</");
                AppendName(element.Prefix, element.LocalName);
                _sink.Append('>');
                PopScope();
                continue;
            }
            if (ReferenceEquals(element, _excluded)) continue;
            bool isApex = ReferenceEquals(element, apex);
            OpenElement(element, isApex, isApex ? inherited : null);
            stack.Push((element, true));
            for (int i = element.Children.Count - 1; i >= 0; i--)
            {
                var child = element.Children[i];
                if (child is SigComment && !_withComments) continue;
                stack.Push((child, false));
            }
        }
    }

    private void WriteLeaf(SigNode node)
    {
        switch (node)
        {
            case SigText text:
                AppendEscaped(text.Value, attribute: false);
                break;
            case SigComment comment:
                _sink.Append("<!--");
                _sink.Append(comment.Value);
                _sink.Append("-->");
                break;
            case SigProcessingInstruction pi:
                _sink.Append("<?");
                _sink.Append(pi.Target);
                if (pi.Data.Length > 0)
                {
                    _sink.Append(' ');
                    _sink.Append(pi.Data);
                }
                _sink.Append("?>");
                break;
        }
    }

    private void OpenElement(SigElement element, bool isApex, List<SigAttribute>? inherited)
    {
        _undoMarks.Push(_undo.Count);
        foreach (var ns in element.Namespaces) Set(_inScope, ns.Prefix, ns.Uri);

        var output = _output;
        output.Clear();
        if (_method == CanonicalMethod.Exclusive)
        {
            var utilized = _utilized;
            utilized.Clear();
            utilized.Add(element.Prefix);
            foreach (var a in element.Attributes)
                if (a.Prefix.Length > 0 && a.Prefix != "xml") utilized.Add(a.Prefix);
            foreach (string p in _inclusivePrefixes)
                if (_inScope.ContainsKey(p) || p.Length == 0) utilized.Add(p);
            foreach (string p in utilized)
            {
                string uri = _inScope.GetValueOrDefault(p, "");
                if (p == "xml") continue;
                string? rendered = _rendered.GetValueOrDefault(p);
                if (p.Length == 0)
                {
                    if ((rendered ?? "") == uri) continue;
                }
                else if (rendered == uri || !_inScope.ContainsKey(p))
                {
                    continue;
                }
                output.Add(new SigNamespace(p, uri));
            }
        }
        else if (isApex)
        {
            // Every namespace in scope is rendered at the apex, except an empty default namespace and the xml prefix.
            foreach (var (p, uri) in _inScope)
            {
                if (p == "xml" || (p.Length == 0 && uri.Length == 0)) continue;
                output.Add(new SigNamespace(p, uri));
            }
        }
        else
        {
            foreach (var ns in element.Namespaces)
            {
                if (ns.Prefix == "xml") continue;
                string? rendered = _rendered.GetValueOrDefault(ns.Prefix);
                if (ns.Prefix.Length == 0 ? (rendered ?? "") == ns.Uri : rendered == ns.Uri) continue;
                output.Add(new SigNamespace(ns.Prefix, ns.Uri));
            }
        }
        foreach (var ns in output) Set(_rendered, ns.Prefix, ns.Uri);
        if (output.Count > 1) output.Sort(static (x, y) => CompareCodePoints(x.Prefix, y.Prefix));

        var sorted = _sorted;
        sorted.Clear();
        sorted.AddRange(element.Attributes);
        if (inherited is not null) sorted.AddRange(inherited);
        if (sorted.Count > 1)
            sorted.Sort(static (x, y) =>
            {
                int c = CompareCodePoints(x.NamespaceUri, y.NamespaceUri);
                return c != 0 ? c : CompareCodePoints(x.LocalName, y.LocalName);
            });

        _sink.Append('<');
        AppendName(element.Prefix, element.LocalName);
        foreach (var ns in output)
        {
            _sink.Append(ns.Prefix.Length == 0 ? " xmlns" : " xmlns:");
            _sink.Append(ns.Prefix);
            _sink.Append("=\"");
            AppendEscaped(ns.Uri, attribute: true);
            _sink.Append('"');
        }
        foreach (var a in sorted)
        {
            _sink.Append(' ');
            AppendName(a.Prefix, a.LocalName);
            _sink.Append("=\"");
            AppendEscaped(a.Value, attribute: true);
            _sink.Append('"');
        }
        _sink.Append('>');
    }

    private void Set(Dictionary<string, string> map, string prefix, string uri)
    {
        _undo.Add((map, prefix, map.TryGetValue(prefix, out string? previous) ? previous : null));
        map[prefix] = uri;
    }

    private void PopScope()
    {
        int mark = _undoMarks.Pop();
        for (int i = _undo.Count - 1; i >= mark; i--)
        {
            var (map, prefix, previous) = _undo[i];
            if (previous is null) map.Remove(prefix);
            else map[prefix] = previous;
        }
        _undo.RemoveRange(mark, _undo.Count - mark);
    }

    private void AppendName(string prefix, string localName)
    {
        if (prefix.Length > 0)
        {
            _sink.Append(prefix);
            _sink.Append(':');
        }
        _sink.Append(localName);
    }

    private void AppendEscaped(string value, bool attribute)
    {
        int start = 0;
        for (int i = 0; i < value.Length; i++)
        {
            string? replacement = value[i] switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' when !attribute => "&gt;",
                '"' when attribute => "&quot;",
                '\t' when attribute => "&#x9;",
                '\n' when attribute => "&#xA;",
                '\r' => "&#xD;",
                _ => null,
            };
            if (replacement is null) continue;
            _sink.Append(value.AsSpan(start, i - start));
            _sink.Append(replacement);
            start = i + 1;
        }
        _sink.Append(value.AsSpan(start));
    }

    /// <summary>Compares two strings by their Unicode code points, as canonical XML sorts (UTF-16 order differs above the surrogates).</summary>
    internal static int CompareCodePoints(string x, string y)
    {
        int n = Math.Min(x.Length, y.Length);
        for (int i = 0; i < n; i++)
        {
            char a = x[i], b = y[i];
            if (a == b) continue;
            return Weight(a) - Weight(b);
        }
        return x.Length - y.Length;

        // Surrogates (code points above U+FFFF) sort after U+E000 to U+FFFF.
        static int Weight(char c) => c >= 0xD800 && c <= 0xDFFF ? c + 0x2000 : c >= 0xE000 ? c - 0x800 : c;
    }

    /// <summary>Encodes characters to UTF-8 in chunks and hands them to the output, so that a large header is never held twice.</summary>
    private sealed class Utf8Sink(Action<ReadOnlySpan<byte>> output)
    {
        private readonly char[] _chars = new char[4096];
        private readonly byte[] _bytes = new byte[Encoding.UTF8.GetMaxByteCount(4096)];
        private readonly Encoder _encoder = new UTF8Encoding(false, throwOnInvalidBytes: true).GetEncoder();
        private int _count;

        public void Append(char c)
        {
            if (_count == _chars.Length) Drain(flush: false);
            _chars[_count++] = c;
        }

        public void Append(ReadOnlySpan<char> text)
        {
            while (text.Length > 0)
            {
                if (_count == _chars.Length) Drain(flush: false);
                int n = Math.Min(text.Length, _chars.Length - _count);
                text[..n].CopyTo(_chars.AsSpan(_count));
                _count += n;
                text = text[n..];
            }
        }

        public void Append(string text) => Append(text.AsSpan());

        public void Flush() => Drain(flush: true);

        private void Drain(bool flush)
        {
            int n = _encoder.GetBytes(_chars, 0, _count, _bytes, 0, flush);
            _count = 0;
            if (n > 0) output(_bytes.AsSpan(0, n));
        }
    }
}
