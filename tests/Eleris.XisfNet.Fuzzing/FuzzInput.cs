using System.Buffers.Binary;
using System.Text;

namespace Eleris.XisfNet.Fuzzing;

/// <summary>
/// One input of the fuzzer: a monolithic file, or the files of a distributed unit (a header <c>.xish</c> and its data blocks files),
/// by name. The main file is the one that is opened.
/// </summary>
public sealed class FuzzInput
{
    public FuzzInput(string mainName, IReadOnlyDictionary<string, byte[]> files)
    {
        if (!files.ContainsKey(mainName)) throw new ArgumentException($"The main file '{mainName}' is not among the files.", nameof(files));
        MainName = mainName;
        Files = new SortedDictionary<string, byte[]>(files.ToDictionary(), StringComparer.Ordinal);
    }

    public FuzzInput(string mainName, byte[] main) : this(mainName, new Dictionary<string, byte[]> { [mainName] = main }) { }

    public string MainName { get; }

    public IReadOnlyDictionary<string, byte[]> Files { get; }

    public byte[] Main => Files[MainName];

    /// <summary>Whether the input is a distributed unit, whose blocks may be in other files: it is read from a directory.</summary>
    public bool IsDistributed => Files.Count > 1 || MainName.EndsWith(".xish", StringComparison.OrdinalIgnoreCase);

    public long TotalSize => Files.Values.Sum(f => (long)f.Length);

    public FuzzInput With(string name, byte[] bytes)
    {
        var files = Files.ToDictionary();
        files[name] = bytes;
        return new FuzzInput(MainName, files);
    }

    public FuzzInput WithMain(byte[] bytes) => With(MainName, bytes);

    /// <summary>Writes the files of the input into a directory.</summary>
    public void Save(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var (name, bytes) in Files) File.WriteAllBytes(Path.Combine(directory, name), bytes);
    }

    /// <summary>
    /// Loads an input: a single file, or a directory that holds one <c>.xisf</c> or <c>.xish</c> file (the main file) and the files of its
    /// unit.
    /// </summary>
    public static FuzzInput Load(string path)
    {
        if (File.Exists(path)) return new FuzzInput(Path.GetFileName(path), File.ReadAllBytes(path));
        var files = Directory.GetFiles(path).Where(f => !f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(f => Path.GetFileName(f), File.ReadAllBytes, StringComparer.Ordinal);
        string main = files.Keys.Where(n => n.EndsWith(".xish", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".xisf", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal).FirstOrDefault() ?? throw new FileNotFoundException($"'{path}' holds no .xisf or .xish file.");
        return new FuzzInput(main, files);
    }

    public override string ToString() => $"{MainName} ({Files.Count} file(s), {TotalSize} bytes)";
}

/// <summary>The parts of a file of the monolithic layout (signature, header length, reserved field, XML header, the rest).</summary>
public static class XisfLayout
{
    public const int PreambleSize = 16;

    /// <summary>The XML of a file, its header length, or null when the preamble cannot be read.</summary>
    public static (string Xml, int HeaderLength)? Header(byte[] file)
    {
        if (file.Length < PreambleSize) return null;
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(8));
        if (length > file.Length - PreambleSize) return null;
        int end = PreambleSize + (int)length;
        while (end > PreambleSize && file[end - 1] == 0) end--;
        return (Encoding.UTF8.GetString(file, PreambleSize, end - PreambleSize), (int)length);
    }

    /// <summary>
    /// Replaces the XML header of a file. A shorter header is padded with zeros to the former length, so that the attached blocks stay
    /// where they are; a longer one moves them, and their positions are shifted in the XML.
    /// </summary>
    public static byte[] ReplaceHeader(byte[] file, int oldLength, string xml)
    {
        byte[] text = Encoding.UTF8.GetBytes(xml);
        if (text.Length <= oldLength) return Assemble(file, oldLength, text, oldLength);
        // The data moves by a multiple of 4096 (blocks stay aligned); the positions in the XML grow by a few digits at most.
        long shift = ((text.Length - oldLength + 512) + 4095) / 4096 * 4096;
        string shifted = Attachments.Shift(xml, shift);
        text = Encoding.UTF8.GetBytes(shifted);
        int newLength = (int)(oldLength + shift);
        if (text.Length > newLength) newLength = text.Length;
        return Assemble(file, oldLength, text, newLength);
    }

    /// <summary>
    /// Removes the padding of the XML header and moves the attached blocks back by as much, their positions changed in the XML; null when a
    /// block starts inside the header.
    /// </summary>
    public static byte[]? Compact(byte[] file)
    {
        if (Header(file) is not { } header) return null;
        int target = Encoding.UTF8.GetByteCount(header.Xml);
        long shift = header.HeaderLength - target;
        if (shift <= 0 || Attachments.Find(header.Xml).Any(b => b.Position < PreambleSize + header.HeaderLength)) return null;
        // Smaller positions are never longer: the header fits in its new length, padded with zeros.
        byte[] text = Encoding.UTF8.GetBytes(Attachments.Shift(header.Xml, -shift));
        var result = Assemble(file, header.HeaderLength, text, target);
        return result;
    }

    private static byte[] Assemble(byte[] file, int oldLength, byte[] text, int newLength)
    {
        int tail = Math.Max(0, file.Length - PreambleSize - oldLength);
        var result = new byte[PreambleSize + newLength + tail];
        file.AsSpan(0, Math.Min(PreambleSize, file.Length)).CopyTo(result);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(8), (uint)newLength);
        text.CopyTo(result, PreambleSize);
        if (tail > 0) file.AsSpan(PreambleSize + oldLength, tail).CopyTo(result.AsSpan(PreambleSize + newLength));
        return result;
    }
}
