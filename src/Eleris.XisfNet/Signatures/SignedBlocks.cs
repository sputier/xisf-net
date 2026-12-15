using Eleris.XisfNet.Blocks;

namespace Eleris.XisfNet.Signatures;

/// <summary>
/// The rule of XISF 1.0 (sections 9.5 and 10.5) for signed files: every data block outside the header (attached, <c>url(...)</c>,
/// <c>path(...)</c>) has a checksum, through which the signature of the header protects its bytes. Shared by the verifier and the writer.
/// </summary>
internal static class SignedBlocks
{
    /// <summary>A block the signature does not protect: why, and whether only because its checksum is SHA-1.</summary>
    public sealed record Unprotected(string Message, bool Weak);

    /// <summary>The first block of the tree outside the header without a checksum the library verifies, or null.</summary>
    /// <param name="root">The root element of the header.</param>
    /// <param name="allowSha1">Whether a SHA-1 checksum counts.</param>
    public static Unprotected? FindUnprotected(SigElement root, bool allowSha1)
    {
        foreach (var e in root.DescendantsAndSelf())
        {
            string? location = e.Attribute("location")?.Trim();
            if (location is null || location == "embedded" || location.StartsWith("inline:", StringComparison.Ordinal)) continue;
            string? checksum = e.Attribute("checksum");
            int colon = checksum?.IndexOf(':') ?? -1;
            if (checksum is null || colon < 0 || !Checksums.TryParse(checksum[..colon].Trim(), out var algorithm))
                return new Unprotected($"The data block of a {e.LocalName} element ({location}) has no checksum the library verifies: the signature does not protect its bytes.", false);
            if (algorithm == XisfChecksumAlgorithm.Sha1 && !allowSha1)
                return new Unprotected($"The data block of a {e.LocalName} element ({location}) has a SHA-1 checksum.", true);
        }
        return null;
    }
}
