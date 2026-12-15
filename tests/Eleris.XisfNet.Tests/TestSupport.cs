using System.Buffers.Binary;
using System.Text;

namespace Eleris.XisfNet.Tests;

/// <summary>Builds XISF files byte by byte, valid or not, for the tests of the reader.</summary>
internal static class Raw
{
    public const string Ns = "http://www.pixinsight.com/xisf";

    /// <summary>A file of a header (the inside of the xisf element) and blocks at given positions.</summary>
    public static byte[] File(string body, params (long Position, byte[] Data)[] blocks) =>
        Header($"<?xml version=\"1.0\" encoding=\"UTF-8\"?><xisf version=\"1.0\" xmlns=\"{Ns}\">{body}</xisf>", blocks);

    /// <summary>An XISF header file (.xish): the XML header, alone (section 9.3).</summary>
    public static byte[] HeaderFile(string body) =>
        Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"UTF-8\"?><xisf version=\"1.0\" xmlns=\"{Ns}\">{body}</xisf>");

    /// <summary>A file of a complete XML header and blocks at given positions.</summary>
    public static byte[] Header(string xml, params (long Position, byte[] Data)[] blocks)
    {
        byte[] header = Encoding.UTF8.GetBytes(xml);
        long length = 16 + header.Length;
        foreach (var (position, data) in blocks) length = Math.Max(length, position + data.Length);
        var file = new byte[length];
        "XISF0100"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), (uint)header.Length);
        header.CopyTo(file, 16);
        foreach (var (position, data) in blocks) data.CopyTo(file, position);
        return file;
    }

    public static XisfFile Read(byte[] bytes, XisfReadOptions? options = null) => XisfFile.Read(new MemoryStream(bytes), options);

    public static byte[] Save(XisfFile file, XisfWriteOptions? options = null)
    {
        using var stream = new MemoryStream();
        file.Save(stream, options);
        return stream.ToArray();
    }

    public static XisfFile RoundTrip(XisfFile file, XisfWriteOptions? options = null) => Read(Save(file, options));

    /// <summary>The XML header of a monolithic file, or the whole of an XISF header file (.xish), which holds only its XML header.</summary>
    public static string HeaderOf(byte[] file)
    {
        if (!file.AsSpan().StartsWith("XISF0100"u8)) return Encoding.UTF8.GetString(file);
        int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(8));
        return Encoding.UTF8.GetString(file, 16, length);
    }
}

/// <summary>A stream that can only be read or written forward, as a network stream.</summary>
internal sealed class ForwardOnlyStream(Stream inner) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => inner.CanWrite;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => inner.Flush();
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, Math.Min(count, 1000));
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
}

/// <summary>A folder of its own for a test, deleted after it.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xisfnet-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
