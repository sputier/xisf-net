using System.Diagnostics;
using System.Xml.Linq;

namespace Eleris.XisfNet.Fuzzing;

/// <summary>
/// Shrinks an input while it still shows the same finding: drops the other files of a unit, the elements and attributes of the XML
/// header, the end of the file, then chunks of bytes, and blanks what is left of the blocks.
/// </summary>
public sealed class Minimizer(Func<FuzzInput, bool> stillFails, TimeSpan budget)
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private bool TimeLeft => _clock.Elapsed < budget;

    private FuzzInput _input = null!;

    public FuzzInput Minimize(FuzzInput start)
    {
        _input = start;
        if (!stillFails(_input)) throw new InvalidOperationException("The input does not show the finding: nothing to minimise.");
        bool progress = true;
        while (progress && TimeLeft)
        {
            progress = false;
            foreach (string other in _input.Files.Keys.Where(k => k != _input.MainName).ToList())
            {
                var files = _input.Files.Where(f => f.Key != other).ToDictionary();
                if (Try(new FuzzInput(_input.MainName, files))) progress = true;
            }
            foreach (string name in _input.Files.Keys.ToList())
            {
                if (!TimeLeft) break;
                progress |= Xml(name);
                progress |= Truncate(name);
                progress |= Chunks(name);
            }
        }
        foreach (string name in _input.Files.Keys.ToList())
        {
            if (XisfLayout.Compact(_input.Files[name]) is { } compact && stillFails(_input.With(name, compact))) _input = _input.With(name, compact);
            Blank(name);
        }
        return _input;
    }

    private bool Try(FuzzInput candidate)
    {
        if (candidate.TotalSize > _input.TotalSize || !stillFails(candidate)) return false;
        _input = candidate;
        return true;
    }

    /// <summary>Removes elements, attributes and texts of the XML header, one at a time.</summary>
    private bool Xml(string name)
    {
        byte[] file = _input.Files[name];
        // A monolithic file, or a header file: the XML alone.
        bool alone = !file.AsSpan().StartsWith("XISF0100"u8) && Mutator.LooksLikeXml(file);
        if ((alone ? (System.Text.Encoding.UTF8.GetString(file), file.Length) : XisfLayout.Header(file)) is not { } header) return false;
        XDocument document;
        try
        {
            document = XDocument.Parse(header.Xml, LoadOptions.PreserveWhitespace);
        }
        catch (System.Xml.XmlException)
        {
            return false;
        }
        string declaration = header.Xml.StartsWith("<?xml", StringComparison.Ordinal) ? header.Xml[..(header.Xml.IndexOf("?>", StringComparison.Ordinal) + 2)] : "";
        bool progress = false;

        // Each node of the document, from the last: removing it, its attributes, its text.
        for (int i = document.Root!.DescendantNodes().Count() - 1; i >= 0 && TimeLeft; i--)
        {
            var nodes = document.Root.DescendantNodes().ToList();
            if (i >= nodes.Count) continue;
            var copy = new XDocument(document);
            var node = copy.Root!.DescendantNodes().ElementAt(i);
            node.Remove();
            if (Accept(copy)) continue;
            if (nodes[i] is XElement element)
            {
                foreach (var attribute in element.Attributes().ToList())
                {
                    var c = new XDocument(document);
                    var e = (XElement)c.Root!.DescendantNodes().ElementAt(i);
                    e.Attribute(attribute.Name)!.Remove();
                    Accept(c);
                }
            }
        }
        foreach (var attribute in document.Root.Attributes().Where(a => !a.IsNamespaceDeclaration).ToList())
        {
            var c = new XDocument(document);
            c.Root!.Attribute(attribute.Name)!.Remove();
            Accept(c);
        }
        return progress;

        bool Accept(XDocument candidate)
        {
            string xml;
            try
            {
                xml = declaration + candidate.Root!.ToString(SaveOptions.DisableFormatting);
            }
            catch (Exception e) when (e is ArgumentException or System.Xml.XmlException)
            {
                return false;
            }
            var mutated = _input.With(name, alone ? System.Text.Encoding.UTF8.GetBytes(xml) : XisfLayout.ReplaceHeader(_input.Files[name], header.HeaderLength, xml));
            if (!stillFails(mutated)) return false;
            _input = mutated;
            document = candidate;
            progress = true;
            return true;
        }
    }

    /// <summary>Cuts the end of the file, by halves.</summary>
    private bool Truncate(string name)
    {
        bool progress = false;
        byte[] file = _input.Files[name];
        int low = 0, high = file.Length;
        while (low < high && TimeLeft)
        {
            int middle = (low + high) / 2;
            if (Try(_input.With(name, file[..middle])))
            {
                high = middle;
                progress = true;
            }
            else
            {
                low = middle + 1;
            }
        }
        return progress;
    }

    /// <summary>Removes chunks of bytes, from large to single bytes.</summary>
    private bool Chunks(string name)
    {
        bool progress = false;
        for (int size = Math.Max(1, _input.Files[name].Length / 2); size >= 1 && TimeLeft; size /= 2)
        {
            for (int start = 0; start < _input.Files[name].Length && TimeLeft;)
            {
                byte[] file = _input.Files[name];
                int end = Math.Min(file.Length, start + size);
                if (Try(_input.With(name, [.. file[..start], .. file[end..]]))) progress = true;
                else start += size;
            }
            if (size == 1) break;
        }
        return progress;
    }

    /// <summary>Zeroes the bytes after the header that the finding does not need, so that what is left stands out.</summary>
    private void Blank(string name)
    {
        byte[] file = _input.Files[name];
        int from = XisfLayout.Header(file) is { } h ? 16 + h.HeaderLength : 0;
        for (int size = Math.Max(1, (file.Length - from) / 2); size >= 16 && TimeLeft; size /= 2)
        {
            for (int start = from; start < _input.Files[name].Length && TimeLeft; start += size)
            {
                byte[] current = _input.Files[name];
                int end = Math.Min(current.Length, start + size);
                if (current.AsSpan(start, end - start).IndexOfAnyExcept((byte)0) < 0) continue;
                byte[] blanked = (byte[])current.Clone();
                blanked.AsSpan(start, end - start).Clear();
                var candidate = _input.With(name, blanked);
                if (stillFails(candidate)) _input = candidate;
            }
        }
    }
}
