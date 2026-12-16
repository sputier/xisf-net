using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests.Interop;

/// <summary>The files that the Python package writes for the tests (made once, with their expected content in <c>manifest.json</c>).</summary>
public sealed class PythonFiles : IDisposable
{
    private readonly Lazy<(Workspace Workspace, JsonArray Entries)> _made = new(Make);

    internal string Folder => _made.Value.Workspace.Path;

    internal IEnumerable<JsonObject> Entries => _made.Value.Entries.Select(e => e!.AsObject());

    private static (Workspace, JsonArray) Make()
    {
        var workspace = new Workspace();
        try
        {
            Python.RunChecked("produce", workspace.Path);
            var manifest = JsonNode.Parse(File.ReadAllText(workspace.File("manifest.json")))!.AsObject();
            return (workspace, manifest["files"]!.AsArray());
        }
        catch
        {
            workspace.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (_made.IsValueCreated) _made.Value.Workspace.Dispose();
    }
}

/// <summary>
/// Issue #18: files written by the Python implementation of XISF (the <c>xisf</c> package, with numpy, python-lz4 and zstandard) are read by
/// Eleris.XisfNet and compared, value for value, with what Python was given. Needs Python with the packages of Interop/requirements.txt
/// (XISFNET_SKIP_INTEROP=1 skips).
/// </summary>
public class PythonToElerisTests(PythonFiles files) : IClassFixture<PythonFiles>
{
    private static readonly Dictionary<string, Func<string, bool>> Groups = new()
    {
        ["formats"] = n => n.StartsWith("gray_") || n.StartsWith("rgb_") || n is "line.xisf" or "volume.xisf" or "hypercube.xisf" or "four_channels.xisf"
            or "one_pixel.xisf" or "tiny_inline.xisf",
        ["codecs"] = n => n.StartsWith("codec_") || n == "incompressible.xisf",
        ["checksums"] = n => n.StartsWith("checksum_"),
        ["properties"] = n => n.StartsWith("properties") || n == "image_ids.xisf",
    };

    [InteropTheory]
    [InlineData("formats")]
    [InlineData("codecs")]
    [InlineData("checksums")]
    [InlineData("properties")]
    public void Files_written_by_Python_are_read_value_for_value(string group)
    {
        var selected = files.Entries.Where(e => Groups[group](e["name"]!.GetValue<string>())).ToList();
        Assert.NotEmpty(selected);
        var problems = new List<string>();
        foreach (var entry in selected) Verify(files.Folder, entry, problems);
        Assert.True(problems.Count == 0, $"{problems.Count} differences in {selected.Count} files:\n" + string.Join("\n", problems.Take(60)));
    }

    [InteropFact]
    public void The_groups_cover_every_file_that_Python_wrote()
    {
        var uncovered = files.Entries.Select(e => e["name"]!.GetValue<string>()).Where(n => !Groups.Values.Any(g => g(n))).ToList();
        Assert.Empty(uncovered);
    }

    [InteropFact]
    public void A_damaged_block_of_a_file_written_by_Python_is_refused_by_its_checksum()
    {
        foreach (string name in new[] { "checksum_sha3-512.xisf", "checksum_plain_sha-256.xisf", "checksum_plain_sha-1.xisf", "checksum_plain_sha-512.xisf",
                     "checksum_plain_sha3-256.xisf" })
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(files.Folder, name));
            using (var read = Raw.Read(bytes))
            {
                var block = read.Images[0].DataBlock!;
                bytes[block.Position + block.Size / 2] ^= 0x10;
            }
            // Open does not read the pixels yet: the damage shows when they are read.
            var e = Assert.IsType<XisfChecksumException>(Assert.ThrowsAny<XisfException>(() =>
            {
                using var damaged = XisfFile.Read(new MemoryStream(bytes));
                damaged.Images[0].ReadPixels<ushort>();
            }));
        }
    }

    private static void Verify(string folder, JsonObject entry, List<string> problems)
    {
        string name = entry["name"]!.GetValue<string>();
        string path = Path.Combine(folder, name);
        try
        {
            using (var file = XisfFile.Open(path))
                VerifyFile(folder, name, file, entry, problems);
            using (var file = XisfFile.Read(path))
                VerifyFile(folder, name + " (read in memory)", file, entry, problems);
        }
        catch (Exception e) when (e is not Xunit.Sdk.XunitException)
        {
            problems.Add($"{name}: {e.GetType().Name}: {e.Message}");
        }
    }

    private static void VerifyFile(string folder, string name, XisfFile file, JsonObject entry, List<string> problems)
    {
        var images = entry["images"]!.AsArray();
        if (file.Images.Count != images.Count)
        {
            problems.Add($"{name}: {file.Images.Count} images, expected {images.Count}");
            return;
        }
        foreach (var (key, expected) in entry["metadata"]!.AsObject())
            CheckProperty(file.Metadata, key, expected!.AsObject(), $"{name} metadata", problems);
        for (int i = 0; i < images.Count; i++)
        {
            var expected = images[i]!.AsObject();
            var image = file.Images[i];
            string where = $"{name} image {i}";
            if (image.Id != expected["id"]?.GetValue<string>()) problems.Add($"{where}: id {image.Id}, expected {expected["id"]}");
            int[] dimensions = [.. expected["dimensions"]!.AsArray().Select(d => d!.GetValue<int>())];
            int channels = expected["channels"]!.GetValue<int>();
            if (!image.Dimensions.SequenceEqual(dimensions) || image.ChannelCount != channels)
                problems.Add($"{where}: geometry {string.Join(":", image.Dimensions)}:{image.ChannelCount}, expected {string.Join(":", dimensions)}:{channels}");
            if (image.PixelStorage != XisfPixelStorage.Planar) problems.Add($"{where}: storage {image.PixelStorage}");
            if (expected["colorSpace"] is { } space && image.ColorSpace != (space.GetValue<string>() == "RGB" ? XisfColorSpace.Rgb : XisfColorSpace.Gray))
                problems.Add($"{where}: color space {image.ColorSpace}, expected {space}");

            string? codec = image.DataBlock!.CompressionAttribute?.Split(':')[0];
            if (codec != expected["codec"]?.GetValue<string>()) problems.Add($"{where}: codec {codec ?? "none"}, expected {expected["codec"]?.ToString() ?? "none"}");
            string? checksum = expected["checksum"]?.GetValue<string>();
            var algorithm = checksum switch
            {
                null => XisfChecksumAlgorithm.None,
                "sha-1" => XisfChecksumAlgorithm.Sha1,
                "sha-256" => XisfChecksumAlgorithm.Sha256,
                "sha-512" => XisfChecksumAlgorithm.Sha512,
                "sha3-256" => XisfChecksumAlgorithm.Sha3_256,
                _ => XisfChecksumAlgorithm.Sha3_512,
            };
            if (image.DataBlock.ChecksumAlgorithm != algorithm) problems.Add($"{where}: checksum {image.DataBlock.ChecksumAlgorithm}, expected {algorithm}");

            var keywords = expected["fits"]!.AsArray().Select(k => (k!["name"]!.GetValue<string>(), k["value"]!.GetValue<string>(), k["comment"]!.GetValue<string>())).ToList();
            var found = image.FitsKeywords.Select(k => (k.Name, k.Value, k.Comment)).ToList();
            if (!found.SequenceEqual(keywords))
                problems.Add($"{where}: FITS keywords [{string.Join(", ", found)}], expected [{string.Join(", ", keywords)}]");

            foreach (var (key, property) in expected["properties"]!.AsObject())
                CheckProperty(image.Properties, key, property!.AsObject(), where, problems);

            byte[] wanted = File.ReadAllBytes(Path.Combine(folder, expected["data"]!.GetValue<string>()));
            string dtype = expected["dtype"]!.GetValue<string>();
            var format = dtype switch
            {
                "uint8" => XisfSampleFormat.UInt8,
                "uint16" => XisfSampleFormat.UInt16,
                "uint32" => XisfSampleFormat.UInt32,
                "float32" => XisfSampleFormat.Float32,
                _ => XisfSampleFormat.Float64,
            };
            if (image.SampleFormat != format)
            {
                problems.Add($"{where}: format {image.SampleFormat}, expected {format}");
                continue;
            }
            if (!Pixels(image, dtype, null).AsSpan().SequenceEqual(wanted)) problems.Add($"{where}: the pixels differ");
            int perChannel = wanted.Length / channels;
            for (int c = 0; c < channels && channels > 1; c++)
                if (!Pixels(image, dtype, c).AsSpan().SequenceEqual(wanted.AsSpan(c * perChannel, perChannel)))
                    problems.Add($"{where}: channel {c} differs");
        }
    }

    /// <summary>The samples of an image (or of one channel) as bytes, in planar order.</summary>
    private static byte[] Pixels(XisfImage image, string dtype, int? channel) => dtype switch
    {
        "uint8" => Bytes(channel is { } c ? image.ReadChannel<byte>(c) : image.ReadPixels<byte>()),
        "uint16" => Bytes(channel is { } c ? image.ReadChannel<ushort>(c) : image.ReadPixels<ushort>()),
        "uint32" => Bytes(channel is { } c ? image.ReadChannel<uint>(c) : image.ReadPixels<uint>()),
        "float32" => Bytes(channel is { } c ? image.ReadChannel<float>(c) : image.ReadPixels<float>()),
        _ => Bytes(channel is { } c ? image.ReadChannel<double>(c) : image.ReadPixels<double>()),
    };

    private static byte[] Bytes<T>(T[] samples) where T : unmanaged => MemoryMarshal.AsBytes<T>(samples).ToArray();

    private static void CheckProperty(XisfPropertyCollection properties, string id, JsonObject expected, string where, List<string> problems)
    {
        string name = $"{where} property {id}";
        if (properties.Find(id) is not { } property)
        {
            problems.Add($"{name}: missing");
            return;
        }
        var type = Enum.Parse<XisfPropertyType>(expected["type"]!.GetValue<string>());
        if (property.Type != type)
        {
            problems.Add($"{name}: type {property.Type} ({property.TypeName}), expected {type}");
            return;
        }
        if (expected["text"] is { } text)
        {
            if ((string)property.Value != text.GetValue<string>()) problems.Add($"{name}: text '{property.Value}', expected '{text}'");
        }
        else if (expected["value"] is { } flag)
        {
            if ((bool)property.Value != flag.GetValue<bool>()) problems.Add($"{name}: {property.Value}, expected {flag}");
        }
        else if (expected["microseconds"] is { } micro)
        {
            long found = InteropData.Microseconds((DateTimeOffset)property.Value);
            if (found != micro.GetValue<long>()) problems.Add($"{name}: {found} us, expected {micro}");
        }
        else
        {
            string hex = Convert.ToHexStringLower(InteropData.PropertyBytes(property.Value));
            if (hex != expected["bytes"]!.GetValue<string>()) problems.Add($"{name}: the values differ ({property.Value})");
            if (property.Value is Array array)
            {
                if (expected["length"] is { } length && array.Length != length.GetValue<int>()) problems.Add($"{name}: length {array.Length}, expected {length}");
                if (expected["rows"] is { } rows && (array.GetLength(0) != rows.GetValue<int>() || array.GetLength(1) != expected["columns"]!.GetValue<int>()))
                    problems.Add($"{name}: {array.GetLength(0)} x {array.GetLength(1)}, expected {rows} x {expected["columns"]}");
            }
        }
    }
}
