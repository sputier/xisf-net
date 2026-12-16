using System.Numerics;
using System.Text.Json.Nodes;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests.Interop;

/// <summary>
/// Issue #18: files written by Eleris.XisfNet are read by the Python implementation of XISF (the <c>xisf</c> package), which compares
/// them, sample for sample, with what was written. Needs Python with the packages of Interop/requirements.txt (XISFNET_SKIP_INTEROP=1 skips).
/// </summary>
public class ElerisToPythonTests
{
    /// <summary>The files of a test, and their entries in the manifest that Python reads.</summary>
    private sealed class Cases(Workspace workspace)
    {
        private int _data;

        /// <summary>Adds an image of the given geometry to a file and describes it for Python: the samples are the planar ones, whatever the storage.</summary>
        public JsonObject Image<T>(XisfFile file, string fileName, int[] dimensions, int channels, XisfPixelStorage storage = XisfPixelStorage.Planar,
            T[]? planar = null, string? id = null, Action<XisfImage>? configure = null) where T : unmanaged
        {
            int count = channels;
            foreach (int d in dimensions) count *= d;
            planar ??= InteropData.Samples<T>(count, ++_data);
            var image = XisfImage.Create<T>(storage == XisfPixelStorage.Planar ? planar : Seeds.Interleave(planar, channels), dimensions, channels, storage);
            image.Id = id;
            if (channels == 3) image.ColorSpace = XisfColorSpace.Rgb;
            configure?.Invoke(image);
            file.Images.Add(image);
            string data = $"{fileName}.{file.Images.Count - 1}.bin";
            File.WriteAllBytes(workspace.File(data), System.Runtime.InteropServices.MemoryMarshal.AsBytes<T>(planar).ToArray());
            var format = image.SampleFormat;
            return new JsonObject
            {
                ["id"] = id,
                ["dtype"] = InteropData.DtypeName(format),
                ["dimensions"] = new JsonArray([.. dimensions.Select(d => (JsonNode?)d)]),
                ["channels"] = channels,
                ["storage"] = storage.ToString(),
                ["data"] = data,
                ["colorSpace"] = channels == 3 ? "RGB" : null,
            };
        }

        /// <summary>Saves the file, completes what Python has to find (codec, sub-blocks, checksum) and adds it to the manifest.</summary>
        public byte[] Save(string name, XisfFile file, XisfWriteOptions options, IReadOnlyList<JsonObject> images, JsonObject? metadata = null,
            string? expectedCodec = null, bool damage = false)
        {
            byte[] bytes = Seeds.Save(file, options);
            using (var read = Raw.Read(bytes))
            {
                for (int i = 0; i < images.Count; i++)
                {
                    var block = read.Images[i].DataBlock!;
                    string? codec = block.CompressionAttribute?.Split(':')[0];
                    if (expectedCodec is not null) Assert.True((expectedCodec == "" ? null : expectedCodec) == codec, $"{name}: the codec is {codec ?? "none"}, expected {(expectedCodec == "" ? "none" : expectedCodec)}.");
                    images[i]["codec"] = codec;
                    images[i]["subblocks"] = block.SubblocksAttribute is not null;
                    images[i]["checksum"] = ChecksumName(options.ChecksumAlgorithm);
                }
                if (damage)
                {
                    var block = read.Images[0].DataBlock!;
                    bytes[block.Position + block.Size / 2] ^= 0x40;
                }
            }
            File.WriteAllBytes(workspace.File(name), bytes);
            var entry = new JsonObject
            {
                ["name"] = name,
                ["images"] = new JsonArray([.. images]),
                ["metadata"] = metadata ?? new JsonObject(),
                ["must_fail"] = damage,
            };
            workspace.Files.Add(entry);
            return bytes;
        }

        public void Run()
        {
            workspace.WriteManifest("files", workspace.Files);
            Python.RunChecked("check-written", workspace.Path);
        }
    }

    private static string? ChecksumName(XisfChecksumAlgorithm algorithm) => algorithm switch
    {
        XisfChecksumAlgorithm.Sha1 => "sha-1",
        XisfChecksumAlgorithm.Sha256 => "sha-256",
        XisfChecksumAlgorithm.Sha512 => "sha-512",
        XisfChecksumAlgorithm.Sha3_256 => "sha3-256",
        XisfChecksumAlgorithm.Sha3_512 => "sha3-512",
        _ => null,
    };

    /// <summary>An image of each sample format that Python reads: UInt8, UInt16, UInt32, Float32 and Float64.</summary>
    private static JsonObject AddFormat(Cases cases, XisfFile file, string name, XisfSampleFormat format, int[] dimensions, int channels, XisfPixelStorage storage)
    {
        return format switch
        {
            XisfSampleFormat.UInt8 => cases.Image<byte>(file, name, dimensions, channels, storage),
            XisfSampleFormat.UInt16 => cases.Image<ushort>(file, name, dimensions, channels, storage),
            XisfSampleFormat.UInt32 => cases.Image<uint>(file, name, dimensions, channels, storage),
            XisfSampleFormat.Float32 => cases.Image<float>(file, name, dimensions, channels, storage),
            XisfSampleFormat.Float64 => cases.Image<double>(file, name, dimensions, channels, storage),
            _ => throw new NotSupportedException(format.ToString()),
        };
    }

    private static readonly XisfSampleFormat[] Formats =
        [XisfSampleFormat.UInt8, XisfSampleFormat.UInt16, XisfSampleFormat.UInt32, XisfSampleFormat.Float32, XisfSampleFormat.Float64];

    [InteropFact]
    public void Every_sample_format_in_planar_and_normal_storage_is_read_sample_for_sample()
    {
        using var workspace = new Workspace();
        var cases = new Cases(workspace);
        // Inline blocks (small images), attached blocks (limit 0), every geometry, both storages.
        foreach (var format in Formats)
            foreach (var storage in new[] { XisfPixelStorage.Planar, XisfPixelStorage.Normal })
                foreach (var (label, dimensions, channels) in new (string, int[], int)[]
                         {
                             ("gray", [23, 37], 1), ("rgb", [17, 29], 3), ("four", [11, 13], 4), ("line", [301], 1), ("volume", [5, 6, 7], 1),
                             ("hyper", [3, 4, 5, 6], 2), ("pixel", [1, 1], 1), ("tiny", [2, 3], 1), ("lineRgb", [50], 3),
                         })
                    foreach (int inline in new[] { 3072, 0, 65535 })
                    {
                        var file = new XisfFile();
                        string name = $"{label}_{format}_{storage}_inline{inline}.xisf";
                        var image = AddFormat(cases, file, name, format, dimensions, channels, storage);
                        cases.Save(name, file, new XisfWriteOptions { MaxInlineBlockSize = inline }, [image], expectedCodec: "");
                    }
        cases.Run();
    }

    [InteropFact]
    public void Several_images_of_different_formats_are_read_in_order()
    {
        using var workspace = new Workspace();
        var cases = new Cases(workspace);
        var file = new XisfFile();
        var images = new List<JsonObject>
        {
            cases.Image<ushort>(file, "multi.xisf", [40, 30], 3, id: "red", configure: i => i.Compression = XisfCompression.Zstd),
            cases.Image<float>(file, "multi.xisf", [20, 10], 1, XisfPixelStorage.Normal, id: "mask"),
            cases.Image<byte>(file, "multi.xisf", [9, 8, 7], 1, id: "cube", configure: i => i.Compression = XisfCompression.Zlib),
            cases.Image<double>(file, "multi.xisf", [16, 16], 4, XisfPixelStorage.Normal, id: "four", configure: i => i.Compression = XisfCompression.Lz4Hc),
            cases.Image<uint>(file, "multi.xisf", [64, 64], 1, id: "wide", configure: i => i.Compression = XisfCompression.None),
        };
        cases.Save("multi.xisf", file, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256, MaxInlineBlockSize = 0 }, images);
        cases.Run();
    }

    public static TheoryData<XisfCompressionCodec, bool, int?> Codecs()
    {
        var data = new TheoryData<XisfCompressionCodec, bool, int?>();
        foreach (var (codec, levels) in new (XisfCompressionCodec, int?[])[]
                 {
                     (XisfCompressionCodec.Zlib, [null, 1, 50, 100]), (XisfCompressionCodec.Lz4, [null, 1, 100]),
                     (XisfCompressionCodec.Lz4Hc, [null, 1, 50, 100]), (XisfCompressionCodec.Zstd, [null, 1, 50, 100]),
                 })
            foreach (bool shuffle in new[] { false, true })
                foreach (int? level in levels)
                    data.Add(codec, shuffle, level);
        return data;
    }

    private static string CodecName(XisfCompressionCodec codec, bool shuffle, XisfSampleFormat format) =>
        codec switch
        {
            XisfCompressionCodec.Zlib => "zlib",
            XisfCompressionCodec.Lz4 => "lz4",
            XisfCompressionCodec.Lz4Hc => "lz4hc",
            _ => "zstd",
        } + (shuffle && SampleFormats.Size(format) > 1 ? "+sh" : "");

    [InteropTheory]
    [MemberData(nameof(Codecs))]
    public void Compressed_images_of_every_format_are_read_sample_for_sample(XisfCompressionCodec codec, bool shuffle, int? level)
    {
        using var workspace = new Workspace();
        var cases = new Cases(workspace);
        foreach (var format in Formats)
            foreach (var storage in new[] { XisfPixelStorage.Planar, XisfPixelStorage.Normal })
            {
                var file = new XisfFile();
                string name = $"{codec}_{shuffle}_{level}_{format}_{storage}.xisf";
                var image = AddFormat(cases, file, name, format, [61, 47], 3, storage);
                var options = new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha1, MaxInlineBlockSize = 0, Compression = new XisfCompression(codec, level, shuffle) };
                cases.Save(name, file, options, [image], expectedCodec: CodecName(codec, shuffle, format));
            }
        cases.Run();
    }

    [InteropTheory]
    [MemberData(nameof(Codecs))]
    public void Images_in_sub_blocks_are_read_sample_for_sample(XisfCompressionCodec codec, bool shuffle, int? level)
    {
        using var workspace = new Workspace();
        var cases = new Cases(workspace);
        foreach (var format in Formats)
        {
            var file = new XisfFile();
            string name = $"blocks_{codec}_{shuffle}_{level}_{format}.xisf";
            var image = AddFormat(cases, file, name, format, [61, 47], 3, XisfPixelStorage.Planar);
            var options = new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha512, MaxInlineBlockSize = 0, Compression = new XisfCompression(codec, level, shuffle), MaxSubblockSize = 1001 };
            cases.Save(name, file, options, [image], expectedCodec: CodecName(codec, shuffle, format));
        }
        cases.Run();
    }

    [InteropFact]
    public void Blocks_that_do_not_shrink_are_stored_as_they_are_and_sub_blocks_of_noise_are_stored_uncompressed()
    {
        using var workspace = new Workspace();
        var cases = new Cases(workspace);
        foreach (var codec in new[] { XisfCompression.Zlib, XisfCompression.Lz4, XisfCompression.Lz4Hc, XisfCompression.Zstd })
        {
            var file = new XisfFile();
            string name = $"noise_{codec.Codec}.xisf";
            var image = cases.Image(file, name, [64, 64], 1, planar: Seeds.Noise(4096, 5));
            cases.Save(name, file, new XisfWriteOptions { MaxInlineBlockSize = 0, Compression = codec }, [image], expectedCodec: "");

            // Sub-blocks: a block of noise followed by blocks that shrink.
            var mixed = new byte[8192];
            Seeds.Noise(2048, 6).CopyTo(mixed, 0);
            for (int i = 2048; i < mixed.Length; i++) mixed[i] = (byte)(i / 64);
            file = new XisfFile();
            name = $"mixed_{codec.Codec}.xisf";
            image = cases.Image(file, name, [64, 128], 1, planar: mixed);
            cases.Save(name, file, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256, MaxInlineBlockSize = 0, Compression = codec, MaxSubblockSize = 1024 },
                [image]);
        }
        cases.Run();
    }

    [InteropFact]
    public void Every_checksum_algorithm_is_verified_by_Python_and_a_damaged_block_is_refused()
    {
        using var workspace = new Workspace();
        var cases = new Cases(workspace);
        foreach (var algorithm in new[]
                 {
                     XisfChecksumAlgorithm.None, XisfChecksumAlgorithm.Sha1, XisfChecksumAlgorithm.Sha256, XisfChecksumAlgorithm.Sha512,
                     XisfChecksumAlgorithm.Sha3_256, XisfChecksumAlgorithm.Sha3_512,
                 })
            foreach (var compression in new[] { XisfCompression.None, XisfCompression.Zstd, XisfCompression.Zlib })
                foreach (bool damage in algorithm == XisfChecksumAlgorithm.None ? new[] { false } : new[] { false, true })
                {
                    var file = new XisfFile();
                    string name = $"checksum_{algorithm}_{compression.Codec}_{(damage ? "damaged" : "intact")}.xisf";
                    var image = cases.Image<ushort>(file, name, [50, 40], 1);
                    var options = new XisfWriteOptions { ChecksumAlgorithm = algorithm, MaxInlineBlockSize = 0, Compression = compression };
                    cases.Save(name, file, options, [image], damage: damage);
                }
        // The blocks of the properties have their checksum too.
        var withProperties = new XisfFile();
        var propertyImage = cases.Image<byte>(withProperties, "checksum_properties.xisf", [8, 8], 1);
        withProperties.Metadata.Set("T:Big", Enumerable.Range(0, 3000).Select(i => (double)i).ToArray());
        cases.Save("checksum_properties.xisf", withProperties, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha3_512 }, [propertyImage],
            new JsonObject { ["T:Big"] = InteropData.PropertyExpectation(XisfPropertyType.F64Vector, Enumerable.Range(0, 3000).Select(i => (double)i).ToArray()) });
        cases.Run();
    }

    private static void AddProperties(XisfPropertyCollection target, JsonObject expected, IEnumerable<(string Id, XisfPropertyType Type, object Value)> properties)
    {
        foreach (var (id, type, value) in properties)
        {
            target.Set(new XisfProperty(id, type, value, "a comment", type == XisfPropertyType.TimePoint ? null : "precision:3"));
            expected[id] = InteropData.PropertyExpectation(type, value);
        }
    }

    [InteropTheory]
    [InlineData(3072, XisfCompressionCodec.None)]
    [InlineData(0, XisfCompressionCodec.None)]
    [InlineData(65535, XisfCompressionCodec.None)]
    [InlineData(0, XisfCompressionCodec.Zstd)]
    [InlineData(0, XisfCompressionCodec.Zlib)]
    [InlineData(0, XisfCompressionCodec.Lz4Hc)]
    [InlineData(64, XisfCompressionCodec.Lz4)]
    public void Properties_of_every_type_are_read_on_the_image_and_in_the_metadata(int maxInline, XisfCompressionCodec codec)
    {
        using var workspace = new Workspace();
        var cases = new Cases(workspace);
        var file = new XisfFile();
        var image = cases.Image<ushort>(file, "properties.xisf", [30, 30], 1);
        var imageExpected = new JsonObject();
        var metadataExpected = new JsonObject();
        var properties = InteropData.Properties(includeBig: true);
        // The scalar complex numbers are not in the specification of the Python package, which keeps the pair of numbers.
        properties.Add(("T:Complex32", XisfPropertyType.Complex32, new XisfComplex32(1.5f, -0.1f)));
        properties.Add(("T:Complex64", XisfPropertyType.Complex64, new Complex(1e300, -Math.E)));
        AddProperties(file.Images[0].Properties, imageExpected, properties);
        AddProperties(file.Metadata, metadataExpected, properties);
        // Properties of the file itself are not read by the package (it reads the Metadata element only): they must not disturb it.
        AddProperties(file.Properties, new JsonObject(), properties.Take(5));
        metadataExpected["XISF:CreatorApplication"] = new JsonObject { ["type"] = "String", ["text"] = "interop test" };
        image["properties"] = imageExpected;
        var options = new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256, MaxInlineBlockSize = maxInline, CreatorApplication = "interop test", Compression = codec == XisfCompressionCodec.None ? null : new XisfCompression(codec, null, true) };
        cases.Save("properties.xisf", file, options, [image], metadataExpected);
        cases.Run();
    }

    [InteropFact]
    public void FITS_keywords_and_ids_are_read_and_the_image_attributes_do_not_disturb_Python()
    {
        using var workspace = new Workspace();
        var cases = new Cases(workspace);
        var file = new XisfFile();
        var keywords = new XisfFitsKeyword[]
        {
            new("TELESCOP", "'Vespera Pro'", "the instrument & its \"name\""),
            new("EXPTIME", "30.5", "seconds"),
            new("OBJECT", "'M 42'", "Orion nebula <M42>"),
            new("XPIXSZ", "2.9", "um"),
            new("XPIXSZ", "3.1", "repeated"),
            new("HISTORY", "", "first step"),
            new("HISTORY", "", "second step"),
            new("COMMENT", "", "a comment with special & characters"),
            new("DATE-OBS", "'2025-08-22T11:08:07'", ""),
            new("X_1-2", "T", "a boolean"),
        };
        var image = cases.Image<float>(file, "keywords.xisf", [20, 15], 3, id: "Light_001", configure: i =>
        {
            foreach (var k in keywords) i.FitsKeywords.Add(k);
            i.Bounds = new XisfBounds(0, 1);
            i.ImageType = "Light";
            i.Offset = 0.25;
            i.Orientation = XisfImageOrientation.None;
        });
        image["fits"] = new JsonArray([.. keywords.Select(k => (JsonNode?)new JsonObject { ["name"] = k.Name, ["value"] = k.Value, ["comment"] = k.Comment })]);
        var second = cases.Image<byte>(file, "keywords.xisf", [4, 4], 1, id: "_second");
        cases.Save("keywords.xisf", file, new XisfWriteOptions(), [image, second]);
        cases.Run();
    }
}
