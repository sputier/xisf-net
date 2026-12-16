using System.Text.Json.Nodes;
using Eleris.XisfNet.Compression;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests.Interop;

/// <summary>
/// Issue #18: raw LZ4 blocks, the format inside the <c>lz4</c> and <c>lz4hc</c> codecs of XISF, cross-checked with python-lz4
/// (<c>lz4.block</c>) in both directions, for the fast compressor and for the levels 1 to 12 of the high compression one.
/// </summary>
public class Lz4InteropTests
{
    private static Dictionary<string, byte[]> Samples()
    {
        var random = new Random(11);
        var noisy = new byte[8000];
        for (int i = 0; i < noisy.Length / 2; i++) BitConverter.TryWriteBytes(noisy.AsSpan(i * 2), (ushort)(1000 + 20 * Math.Sin(i / 90.0) + random.Next(0, 9)));
        var longMatches = new byte[256 * 40 + 700];
        for (int i = 0; i < 256 * 40; i++) longMatches[i] = (byte)i;
        random.NextBytes(longMatches.AsSpan(256 * 40));
        return new Dictionary<string, byte[]>
        {
            ["zeros"] = new byte[5000],
            ["text"] = System.Text.Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("the quick brown fox jumps over the lazy dog ", 300))),
            ["short"] = "abc"u8.ToArray(),
            ["thirteen"] = "0123456789abc"u8.ToArray(),
            ["twelve"] = "0123456789ab"u8.ToArray(),
            ["random"] = Seeds.Noise(4000, 12),
            ["noisy"] = noisy,
            ["long_matches"] = longMatches,
            ["window"] = Enumerable.Range(0, 300000).SelectMany(i => BitConverter.GetBytes((ushort)(i % 30011))).ToArray(),
        };
    }

    private static readonly int[] HighLevels = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];

    [InteropFact]
    public void Blocks_compressed_by_Eleris_are_decompressed_by_python_lz4()
    {
        using var workspace = new Workspace();
        var entries = new JsonArray();
        foreach (var (name, data) in Samples())
        {
            File.WriteAllBytes(workspace.File($"{name}.raw"), data);
            var blocks = new JsonObject();
            var fast = new byte[Lz4Codec.MaxCompressedLength(data.Length)];
            File.WriteAllBytes(workspace.File($"{name}.cs.fast"), fast.AsSpan(0, Lz4Codec.Compress(data, fast)).ToArray());
            blocks["fast"] = $"{name}.cs.fast";
            foreach (int level in HighLevels)
            {
                var block = new byte[Lz4Codec.MaxCompressedLength(data.Length)];
                File.WriteAllBytes(workspace.File($"{name}.cs.hc{level}"), block.AsSpan(0, Lz4Codec.CompressHighCompression(data, block, level)).ToArray());
                blocks[$"hc{level}"] = $"{name}.cs.hc{level}";
            }
            entries.Add(new JsonObject { ["name"] = name, ["raw"] = $"{name}.raw", ["blocks"] = blocks });
        }
        workspace.WriteManifest("lz4", entries);
        Python.RunChecked("lz4-check", workspace.Path);
    }

    [InteropFact]
    public void Blocks_compressed_by_python_lz4_are_decompressed_by_Eleris()
    {
        using var workspace = new Workspace();
        Python.RunChecked("lz4-produce", workspace.Path);
        var manifest = JsonNode.Parse(File.ReadAllText(workspace.File("manifest.json")))!["lz4"]!.AsArray();
        Assert.NotEmpty(manifest);
        var problems = new List<string>();
        int checkedBlocks = 0;
        foreach (var entry in manifest)
        {
            byte[] data = File.ReadAllBytes(workspace.File(entry!["raw"]!.GetValue<string>()));
            foreach (var (kind, file) in entry["blocks"]!.AsObject())
            {
                byte[] block = File.ReadAllBytes(workspace.File(file!.GetValue<string>()));
                var output = new byte[data.Length];
                int written = Lz4Codec.Decompress(block, output);
                if (written != data.Length || !output.AsSpan().SequenceEqual(data)) problems.Add($"{file}: decompressed to other bytes ({written} of {data.Length})");
                checkedBlocks++;
            }
        }
        Assert.Empty(problems);
        Assert.True(checkedBlocks >= 13 * 10, $"{checkedBlocks} blocks were checked");
    }
}
