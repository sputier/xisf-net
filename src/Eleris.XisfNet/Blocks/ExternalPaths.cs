namespace Eleris.XisfNet.Blocks;

/// <summary>
/// Turns the reference of a <c>path(...)</c> location into a full path, and refuses the ones that lead outside the allowed directories.
/// The header is untrusted: a path is accepted only when, written out in full and with its links followed, it is inside the directory
/// of the header or one of <see cref="XisfReadOptions.AllowedBlockDirectories"/>.
/// </summary>
internal static class ExternalPaths
{
    /// <summary>The symbol of XISF that stands for the directory of the header file.</summary>
    public const string HeaderDirectory = "@header_dir";

    private const int MaxLinks = 40;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "CLOCK$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    private delegate XisfExternalBlockException Refuse(string why, Exception? inner = null);

    /// <summary>The comparison of paths of the system: without case on Windows and macOS.</summary>
    public static StringComparison Comparison =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The longest block path accepted: longer ones are refused before any path operation.</summary>
    public const int MaxReferenceLength = 4096;

    /// <summary>
    /// A reference as shown in a message: at most 200 characters, control characters escaped, so that a hostile header cannot flood or
    /// forge a log. The whole reference stays in <see cref="XisfExternalBlockException.Reference"/>.
    /// </summary>
    public static string Shown(string reference)
    {
        const int max = 200;
        var text = new System.Text.StringBuilder(Math.Min(reference.Length, max) + 16);
        foreach (char c in reference.Length > max ? reference[..max] : reference)
            text.Append(char.IsControl(c) ? $"\\u{(int)c:x4}" : c.ToString());
        if (reference.Length > max) text.Append($"... ({reference.Length} characters)");
        return text.ToString();
    }

    /// <summary>
    /// The full path of a reference, or an <see cref="XisfExternalBlockException"/> when it is refused. A relative path, with or without
    /// <c>@header_dir</c>, is relative to the directory of the header.
    /// </summary>
    /// <param name="reference">The text between the parentheses of <c>path(...)</c>.</param>
    /// <param name="headerDirectory">The full path of the directory of the header file, or null when the header was read from a stream.</param>
    /// <param name="allowed">The other directories allowed, fully qualified.</param>
    /// <param name="context">Names the element of the block in the messages.</param>
    /// <param name="followLinks">Whether the links are followed and checked, and the path returned is the final target (to open it);
    /// otherwise the path is only checked as written.</param>
    public static string Resolve(string reference, string? headerDirectory, IReadOnlyList<string>? allowed, string context, bool followLinks = true)
    {
        XisfExternalBlockException Refused(string why, Exception? inner = null) => inner is null
            ? new($"{context}: the block path '{Shown(reference)}' is refused: {why}.", reference)
            : new($"{context}: the block path '{Shown(reference)}' is refused: {why}.", reference, inner);

        if (reference.Length > MaxReferenceLength) throw Refused($"it is longer than {MaxReferenceLength} characters");
        try
        {
            return ResolveChecked(reference, headerDirectory, allowed, followLinks, Refused);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
                                       or System.Security.SecurityException)
        {
            // A path the system cannot handle (too long, invalid characters, a link that cannot be read): never read.
            throw Refused("the system cannot use it: " + e.Message, e);
        }
    }

    private static string ResolveChecked(string reference, string? headerDirectory, IReadOnlyList<string>? allowed, bool followLinks, Refuse Refused)
    {
        if (reference.Length == 0) throw Refused("it is empty");
        if (reference.Any(char.IsControl)) throw Refused("it holds a control character");
        // Paths written on Windows use backslashes; elsewhere a backslash in a block path is taken as a separator too.
        string text = OperatingSystem.IsWindows() ? reference : reference.Replace('\\', '/');
        if (IsDevicePath(text)) throw Refused("device paths are never read");

        string candidate;
        if (text.StartsWith(HeaderDirectory, StringComparison.Ordinal))
        {
            string rest = text[HeaderDirectory.Length..];
            if (rest.Length > 0 && rest[0] is not ('/' or '\\')) throw Refused("@header_dir must be followed by a separator");
            candidate = Relative(rest.TrimStart('/', '\\'));
        }
        else if (Path.IsPathRooted(text))
        {
            // "C:file" and "\file" on Windows depend on the current drive and directory: never meant by a header.
            if (!Path.IsPathFullyQualified(text)) throw Refused("it is rooted but not fully qualified");
            CheckSegments(text[Path.GetPathRoot(text)!.Length..], Refused);
            candidate = Path.GetFullPath(text);
        }
        else
        {
            candidate = Relative(text);
        }

        var roots = Roots(headerDirectory, allowed);
        if (roots.Count == 0) throw Refused("the directory of the header is not known (it was read from a stream) and no other directory is allowed");
        if (!roots.Any(root => IsInside(candidate, root)))
            throw Refused(allowed is { Count: > 0 }
                ? "it leads outside the directory of the header and the allowed directories"
                : "it leads outside the directory of the header (see XisfReadOptions.AllowedBlockDirectories)");

        if (!followLinks) return candidate;

        // The same check once the links (symbolic links, junctions) are followed: a link inside the directory must not lead out of it.
        // The final target is the path opened, so that only a change made between this check and the opening can escape.
        string real = RealPath(candidate, Refused);
        if (!roots.Any(root => IsInside(real, RealPath(root, Refused))))
            throw Refused("a link leads outside the allowed directories");
        return real;

        string Relative(string path)
        {
            if (headerDirectory is null) throw Refused("the directory of the header is not known (it was read from a stream)");
            if (path.Length == 0) throw Refused("it names a directory, not a file");
            if (Path.IsPathRooted(path)) throw Refused("a relative path cannot hold a root");
            CheckSegments(path, Refused);
            return Path.GetFullPath(Path.Combine(headerDirectory, path));
        }
    }

    private static List<string> Roots(string? headerDirectory, IReadOnlyList<string>? allowed)
    {
        var roots = new List<string>();
        if (headerDirectory is not null) roots.Add(Path.GetFullPath(headerDirectory));
        if (allowed is not null) roots.AddRange(allowed.Select(Path.GetFullPath));
        return roots;
    }

    /// <summary>Whether a path starts with a device prefix of Windows (<c>\\.\</c>, <c>\\?\</c>, <c>\??\</c>), with either separator.</summary>
    private static bool IsDevicePath(string path)
    {
        if (path.Length < 4) return false;
        bool separator0 = path[0] is '\\' or '/', separator1 = path[1] is '\\' or '/', separator3 = path[3] is '\\' or '/';
        if (separator0 && separator1 && path[2] is ('.' or '?') && separator3) return true;
        return path[0] == '\\' && path[1] == '?' && path[2] == '?' && path[3] == '\\';
    }

    /// <summary>On Windows, refuses the reserved device names (<c>CON</c>, <c>NUL</c>, <c>COM1</c>...) and colons (alternate data streams).</summary>
    private static void CheckSegments(string path, Refuse refused)
    {
        if (!OperatingSystem.IsWindows()) return;
        foreach (string segment in path.Split('/', '\\'))
        {
            if (segment.Contains(':')) throw refused("a colon in a path names an alternate data stream or a drive");
            string name = segment.Split('.')[0].TrimEnd(' ');
            if (ReservedNames.Contains(name)) throw refused($"'{segment}' is a reserved device name of Windows");
        }
    }

    /// <summary>Whether <paramref name="path"/> is inside <paramref name="root"/> (or is it), both full paths.</summary>
    public static bool IsInside(string path, string root)
    {
        string prefix = Path.TrimEndingDirectorySeparator(root);
        if (!Path.EndsInDirectorySeparator(prefix)) prefix += Path.DirectorySeparatorChar;
        string normalized = Path.TrimEndingDirectorySeparator(path);
        return normalized.StartsWith(prefix, Comparison)
            || string.Equals(normalized + Path.DirectorySeparatorChar, prefix, Comparison);
    }

    /// <summary>A full path with every link among its existing components followed to its final target.</summary>
    private static string RealPath(string full, Refuse refused)
    {
        int links = 0;
        return RealPath(full, ref links, refused);
    }

    private static string RealPath(string full, ref int links, Refuse refused)
    {
        string root = Path.GetPathRoot(full) ?? "";
        string current = root;
        string[] segments = full[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < segments.Length; i++)
        {
            string next = Path.Combine(current, segments[i]);
            FileSystemInfo info = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
            if (!info.Exists)
            {
                // The rest does not exist: nothing more to follow; opening it will fail.
                return Path.Combine([next, .. segments[(i + 1)..]]);
            }
            if (info.LinkTarget is not null)
            {
                if (++links > MaxLinks) throw refused("it goes through too many links");
                FileSystemInfo? target;
                try
                {
                    target = info.ResolveLinkTarget(returnFinalTarget: true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    throw refused("a link cannot be followed", e);
                }
                if (target is not null) next = RealPath(Path.GetFullPath(target.FullName), ref links, refused);
            }
            current = next;
        }
        return current;
    }
}
