using System.Security.Cryptography;

namespace Eleris.XisfNet.Blocks;

/// <summary>The checksum algorithms of XISF: their names in the <c>checksum</c> attribute, and an incremental hash for each.</summary>
internal static class Checksums
{
    /// <summary>The name written in the <c>checksum</c> attribute.</summary>
    public static string Name(XisfChecksumAlgorithm algorithm) => algorithm switch
    {
        XisfChecksumAlgorithm.Sha1 => "sha-1",
        XisfChecksumAlgorithm.Sha256 => "sha-256",
        XisfChecksumAlgorithm.Sha512 => "sha-512",
        XisfChecksumAlgorithm.Sha3_256 => "sha3-256",
        XisfChecksumAlgorithm.Sha3_512 => "sha3-512",
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm)),
    };

    /// <summary>The algorithm of a name of the <c>checksum</c> attribute (case-insensitive, with or without the hyphen of SHA-1 and SHA-2).</summary>
    public static bool TryParse(string name, out XisfChecksumAlgorithm algorithm)
    {
        algorithm = name.ToLowerInvariant() switch
        {
            "sha-1" or "sha1" => XisfChecksumAlgorithm.Sha1,
            "sha-256" or "sha256" => XisfChecksumAlgorithm.Sha256,
            "sha-512" or "sha512" => XisfChecksumAlgorithm.Sha512,
            "sha3-256" => XisfChecksumAlgorithm.Sha3_256,
            "sha3-512" => XisfChecksumAlgorithm.Sha3_512,
            _ => XisfChecksumAlgorithm.None,
        };
        return algorithm != XisfChecksumAlgorithm.None;
    }

    /// <summary>The length of the digest, in bytes.</summary>
    public static int DigestLength(XisfChecksumAlgorithm algorithm) => algorithm switch
    {
        XisfChecksumAlgorithm.Sha1 => 20,
        XisfChecksumAlgorithm.Sha256 or XisfChecksumAlgorithm.Sha3_256 => 32,
        XisfChecksumAlgorithm.Sha512 or XisfChecksumAlgorithm.Sha3_512 => 64,
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm)),
    };

    /// <summary>The digest of some bytes, in lowercase hexadecimal.</summary>
    public static string Compute(XisfChecksumAlgorithm algorithm, ReadOnlySpan<byte> data)
    {
        using var hasher = new ChecksumHasher(algorithm);
        hasher.Append(data);
        return hasher.GetHexDigest();
    }

    /// <summary>Whether the system computes SHA-3; the managed implementation is used otherwise. Internal so that tests can compare both.</summary>
    internal static bool SystemHasSha3 => SHA3_256.IsSupported && SHA3_512.IsSupported;
}

/// <summary>An incremental hash of one of the XISF algorithms.</summary>
internal sealed class ChecksumHasher : IDisposable
{
    private readonly IncrementalHash? _system;
    private readonly Sha3? _managed;

    public ChecksumHasher(XisfChecksumAlgorithm algorithm, bool forceManagedSha3 = false)
    {
        Algorithm = algorithm;
        switch (algorithm)
        {
            case XisfChecksumAlgorithm.Sha1: _system = IncrementalHash.CreateHash(HashAlgorithmName.SHA1); break;
            case XisfChecksumAlgorithm.Sha256: _system = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); break;
            case XisfChecksumAlgorithm.Sha512: _system = IncrementalHash.CreateHash(HashAlgorithmName.SHA512); break;
            case XisfChecksumAlgorithm.Sha3_256 when !forceManagedSha3 && Checksums.SystemHasSha3:
                _system = IncrementalHash.CreateHash(HashAlgorithmName.SHA3_256);
                break;
            case XisfChecksumAlgorithm.Sha3_512 when !forceManagedSha3 && Checksums.SystemHasSha3:
                _system = IncrementalHash.CreateHash(HashAlgorithmName.SHA3_512);
                break;
            case XisfChecksumAlgorithm.Sha3_256: _managed = new Sha3(256); break;
            case XisfChecksumAlgorithm.Sha3_512: _managed = new Sha3(512); break;
            default: throw new ArgumentOutOfRangeException(nameof(algorithm));
        }
    }

    public XisfChecksumAlgorithm Algorithm { get; }

    public void Append(ReadOnlySpan<byte> data)
    {
        if (_system is not null) _system.AppendData(data);
        else _managed!.Append(data);
    }

    public string GetHexDigest()
    {
        byte[] digest = _system is not null ? _system.GetHashAndReset() : _managed!.GetHashAndReset();
        return Convert.ToHexStringLower(digest);
    }

    public void Dispose() => _system?.Dispose();
}
