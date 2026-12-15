using System.Xml.Linq;

namespace Eleris.XisfNet;

/// <summary>
/// Resolves the <c>Reference</c> elements of a header: each <c>&lt;Reference ref="x"/&gt;</c> is replaced by a copy of the element whose
/// <c>uid</c> attribute is <c>x</c>, so that the rest of the reader sees the element as if it were written at the place of the reference.
/// </summary>
internal static class ReferenceResolver
{
    /// <summary>The attribute that gives an element the identifier a Reference points to.</summary>
    private const string Uid = "uid";

    /// <summary>The fixed weight of a copied element, in characters, so that copying an empty element is not free.</summary>
    private const int ElementWeight = 64;

    /// <summary>Whether the header holds a Reference element anywhere.</summary>
    public static bool HasReferences(XElement root) => root.Descendants().Any(e => XisfNames.Is(e, "Reference"));

    /// <summary>
    /// Returns a copy of the root element in which every Reference is replaced by a copy of its target, the references inside the target
    /// resolved too. The <c>uid</c> attributes of the copies are dropped: an identifier names one element. The document is not changed.
    /// </summary>
    /// <param name="root">The root element of the header.</param>
    /// <param name="maxExpansion">The most characters (names, values and text, plus a fixed weight per element) that the copies may hold in all.</param>
    /// <param name="maxDepth">The deepest nesting of elements the result may have.</param>
    /// <exception cref="XisfException">A reference without <c>ref</c>, to an element that does not exist or that is ambiguous, or a cycle.</exception>
    /// <exception cref="XisfLimitExceededException">The copies exceed <paramref name="maxExpansion"/> or <paramref name="maxDepth"/>.</exception>
    public static XElement Resolve(XElement root, long maxExpansion, int maxDepth)
    {
        var state = new State(Index(root), maxExpansion, maxDepth);
        var copy = new XElement(root.Name, root.Attributes());
        state.Fill(copy, root, [], 1, inCopy: false);
        return copy;
    }

    private static Dictionary<string, List<XElement>> Index(XElement root)
    {
        var index = new Dictionary<string, List<XElement>>(StringComparer.Ordinal);
        foreach (var e in root.DescendantsAndSelf())
        {
            if ((string?)e.Attribute(Uid) is not { } uid) continue;
            if (!index.TryGetValue(uid.Trim(), out var list)) index[uid.Trim()] = list = [];
            list.Add(e);
        }
        return index;
    }

    private static bool IsUid(XAttribute a) => a.Name.NamespaceName == "" && a.Name.LocalName == Uid;

    private sealed class State(Dictionary<string, List<XElement>> index, long maxExpansion, int maxDepth)
    {
        private long _used;

        /// <summary>Copies the children of <paramref name="original"/> into <paramref name="copy"/>, a Reference replaced by its target.</summary>
        public void Fill(XElement copy, XElement original, List<string> chain, int depth, bool inCopy)
        {
            foreach (var node in original.Nodes())
            {
                switch (node)
                {
                    case XElement child when XisfNames.Is(child, "Reference"):
                        copy.Add(Target(child, chain, depth + 1));
                        break;
                    case XElement child:
                        copy.Add(CopyElement(child, chain, depth + 1, inCopy));
                        break;
                    case XText text:
                        if (inCopy) Charge(text.Value.Length);
                        copy.Add(text is XCData ? new XCData(text.Value) : new XText(text.Value));
                        break;
                    default:
                        if (inCopy) Charge(16);
                        copy.Add(node is XComment comment ? new XComment(comment.Value) : node is XProcessingInstruction pi ? new XProcessingInstruction(pi) : null);
                        break;
                }
            }
        }

        /// <summary>The weight of the attributes of an element: a fixed part each (an attribute object is not free), and their text.</summary>
        private static long AttributeWeight(XElement element)
        {
            long weight = 0;
            foreach (var a in element.Attributes()) weight += 32 + a.Name.LocalName.Length + a.Value.Length;
            return weight;
        }

        private XElement CopyElement(XElement original, List<string> chain, int depth, bool inCopy)
        {
            if (depth > maxDepth)
                throw new XisfLimitExceededException($"Resolving the References nests elements deeper than MaxXmlDepth ({maxDepth}) levels.", nameof(XisfReadOptions.MaxXmlDepth));
            if (inCopy) Charge(ElementWeight + AttributeWeight(original));
            var copy = new XElement(original.Name, original.Attributes().Where(a => !inCopy || !IsUid(a)).Select(a => new XAttribute(a)));
            Fill(copy, original, chain, depth, inCopy);
            return copy;
        }

        private XElement Target(XElement reference, List<string> chain, int depth)
        {
            string id = ((string?)reference.Attribute("ref"))?.Trim() ?? "";
            if (id.Length == 0) throw new XisfException("A Reference element has no ref attribute: the element it points to is not named.");
            if (!index.TryGetValue(id, out var targets))
                throw new XisfException($"A Reference points to '{id}', but no element of the header has the uid '{id}'.");
            if (targets.Count > 1)
                throw new XisfException($"A Reference points to '{id}', but {targets.Count} elements of the header have the uid '{id}': the target is ambiguous.");
            if (chain.Contains(id, StringComparer.Ordinal))
                throw new XisfException($"The References form a cycle: {string.Join(" -> ", chain.SkipWhile(c => c != id).Append(id).Select(c => $"'{c}'"))}.");
            if (chain.Count >= maxDepth)
                throw new XisfLimitExceededException($"Resolving the References goes through more than MaxXmlDepth ({maxDepth}) levels.", nameof(XisfReadOptions.MaxXmlDepth));

            var target = targets[0];
            chain.Add(id);
            try
            {
                return XisfNames.Is(target, "Reference") ? Target(target, chain, depth) : CopyElement(target, chain, depth, inCopy: true);
            }
            finally
            {
                chain.RemoveAt(chain.Count - 1);
            }
        }

        private void Charge(long weight)
        {
            _used += weight;
            if (_used > maxExpansion)
                throw new XisfLimitExceededException($"Resolving the References of the header adds more than MaxReferenceExpansion ({maxExpansion}) characters.",
                    nameof(XisfReadOptions.MaxReferenceExpansion));
        }
    }
}
