using System.Buffers.Binary;
using Eleris.XisfNet.Compression;

namespace Eleris.XisfNet.Tests.Compression;

/// <summary>
/// The fast paths of the codecs (vectorised shuffling, wild copies of the LZ decoders, the fast Huffman loop) give exactly what the
/// plain implementations give, at the boundaries where they switch from one to the other.
/// </summary>
public class FastPathTests
{
    public static TheoryData<int> ItemSizes() => [1, 2, 3, 4, 5, 7, 8, 9, 12, 15, 16, 17, 32];

    [Theory]
    [MemberData(nameof(ItemSizes))]
    public void Shuffle_gives_the_bytes_of_the_scalar_reference_for_every_length(int itemSize)
    {
        foreach (int length in Lengths(itemSize))
        {
            var source = TestData.Random(length, length * 31 + itemSize);
            var expected = new byte[length];
            var actual = new byte[length];
            ByteShuffling.ShuffleScalar(source, expected, itemSize);
            ByteShuffling.Shuffle(source, actual, itemSize);
            Assert.True(expected.AsSpan().SequenceEqual(actual), $"shuffle, item size {itemSize}, length {length}");

            ByteShuffling.UnshuffleScalar(source, expected, itemSize);
            ByteShuffling.Unshuffle(source, actual, itemSize);
            Assert.True(expected.AsSpan().SequenceEqual(actual), $"unshuffle, item size {itemSize}, length {length}");
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    public void Shuffle_leaves_the_bytes_around_its_destination_untouched(int itemSize)
    {
        foreach (int length in Lengths(itemSize))
        {
            var source = TestData.Random(length, length + 7);
            var buffer = new byte[length + 64];
            buffer.AsSpan().Fill(0xCD);
            ByteShuffling.Shuffle(source, buffer.AsSpan(32, length), itemSize);
            Assert.True(buffer.AsSpan(0, 32).IndexOfAnyExcept((byte)0xCD) < 0 && buffer.AsSpan(32 + length).IndexOfAnyExcept((byte)0xCD) < 0,
                $"shuffle wrote outside its destination, item size {itemSize}, length {length}");
            buffer.AsSpan().Fill(0xCD);
            ByteShuffling.Unshuffle(source, buffer.AsSpan(32, length), itemSize);
            Assert.True(buffer.AsSpan(0, 32).IndexOfAnyExcept((byte)0xCD) < 0 && buffer.AsSpan(32 + length).IndexOfAnyExcept((byte)0xCD) < 0,
                $"unshuffle wrote outside its destination, item size {itemSize}, length {length}");
        }
    }

    [Fact]
    public void Shuffle_of_a_large_block_with_a_tail_matches_the_scalar_reference()
    {
        var source = TestData.Image32(300_001, 5);
        foreach (int itemSize in new[] { 2, 4, 8, 16, 3 })
        {
            var slice = source.AsSpan(0, source.Length - 3);
            var expected = new byte[slice.Length];
            var actual = new byte[slice.Length];
            ByteShuffling.ShuffleScalar(slice, expected, itemSize);
            ByteShuffling.Shuffle(slice, actual, itemSize);
            Assert.True(expected.AsSpan().SequenceEqual(actual), $"item size {itemSize}");
            ByteShuffling.Unshuffle(actual, expected, itemSize);
            Assert.True(slice.SequenceEqual(expected), $"round trip, item size {itemSize}");
        }
    }

    [Fact]
    public void Match_copies_byte_after_byte_for_every_short_offset_and_length_up_to_the_end_of_the_buffer()
    {
        for (int offset = 1; offset <= 40; offset++)
        {
            for (int length = 0; length <= 80; length++)
            {
                // Room after the match: none (the match ends the buffer), a little, and plenty.
                foreach (int room in new[] { 0, 1, 7, 8, 15, 16, 40 })
                {
                    int position = offset + 3;
                    var history = TestData.Random(position, offset * 131 + length);
                    var expected = new byte[position + length + room];
                    history.CopyTo(expected, 0);
                    expected.AsSpan(position + length).Fill(0xEE);
                    for (int i = 0; i < length; i++) expected[position + i] = expected[position + i - offset];

                    var actual = new byte[expected.Length];
                    history.CopyTo(actual, 0);
                    actual.AsSpan(position).Fill(0xEE);
                    LzCopy.Match(actual, position, offset, length);
                    Assert.True(expected.AsSpan(0, position + length).SequenceEqual(actual.AsSpan(0, position + length)),
                        $"offset {offset}, length {length}, room {room}");
                    // The bytes past the match may be overwritten, but only inside the buffer: the span bounds the copy.
                }
            }
        }
    }

    [Fact]
    public void Match_never_writes_past_its_buffer()
    {
        var backing = new byte[400];
        for (int offset = 1; offset <= 32; offset++)
        {
            for (int length = 1; length <= 64; length++)
            {
                backing.AsSpan().Fill(0x5A);
                TestData.Random(offset, offset).CopyTo(backing, 100);
                // The buffer ends right after the match; the guard bytes after it must stay.
                var buffer = backing.AsSpan(100, offset + length);
                LzCopy.Match(buffer, offset, offset, length);
                Assert.True(backing.AsSpan(100 + offset + length).IndexOfAnyExcept((byte)0x5A) < 0, $"offset {offset}, length {length}");
            }
        }
    }

    [Fact]
    public void Literals_are_copied_exactly_with_or_without_room_for_a_chunk()
    {
        for (int length = 0; length <= 40; length++)
        {
            foreach (int room in new[] { 0, 1, 15, 16, 17, 32 })
            {
                var source = TestData.Random(length + room, length * 7 + room);
                var destination = new byte[length + room];
                LzCopy.Literals(source, 0, destination, 0, length);
                Assert.True(source.AsSpan(0, length).SequenceEqual(destination.AsSpan(0, length)), $"length {length}, room {room}");
            }
        }
    }

    [Theory]
    [InlineData(0, 1, 1)]   // offset 0
    [InlineData(4, 5, 1)]   // offset before the start of the buffer
    [InlineData(4, 2, 7)]   // match past the end of the buffer
    [InlineData(11, 2, 0)]  // position past the end of the buffer
    [InlineData(4, -1, 1)]  // negative offset
    [InlineData(4, 2, -1)]  // negative length
    public void Match_refuses_a_copy_outside_its_buffer(int position, int offset, int length)
    {
        Assert.Throws<InvalidOperationException>(() => LzCopy.Match(new byte[10], position, offset, length));
    }

    [Theory]
    [InlineData(0, 0, 11)]  // more than the source holds
    [InlineData(5, 0, 6)]   // past the end of the source
    [InlineData(0, 5, 6)]   // past the end of the destination
    [InlineData(-1, 0, 1)]  // negative source position
    [InlineData(0, 0, -1)]  // negative length
    public void Literals_refuse_a_copy_outside_their_buffers(int sourcePosition, int destinationPosition, int length)
    {
        Assert.Throws<InvalidOperationException>(() => LzCopy.Literals(new byte[10], sourcePosition, new byte[10], destinationPosition, length));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Random_LZ4_sequences_decode_like_a_byte_by_byte_decoder(int seed)
    {
        var rng = new Random(seed);
        for (int round = 0; round < 300; round++)
        {
            // Sequences with literal runs of 0 to 40 bytes and matches of offsets 1 to 40 and lengths 4 to 70, ending with literals.
            var expected = new List<byte>();
            var block = new byte[100_000];
            int written = 0;
            int sequences = rng.Next(1, 30);
            for (int s = 0; s < sequences; s++)
            {
                var literals = TestData.Random(rng.Next(expected.Count == 0 ? 1 : 0, 41), rng.Next());
                expected.AddRange(literals);
                int offset = rng.Next(1, Math.Min(40, expected.Count) + 1);
                int length = rng.Next(4, 71);
                for (int i = 0; i < length; i++) expected.Add(expected[^offset]);
                written = Lz4Sequences.WriteSequence(block, written, literals, offset, length);
            }
            // The last literals: none to 20, so that matches also end the block 0 to 20 bytes before its end.
            var last = TestData.Random(rng.Next(0, 21), rng.Next());
            expected.AddRange(last);
            written = Lz4Sequences.WriteLastLiterals(block, written, last);

            var output = new byte[expected.Count];
            Assert.Equal(expected.Count, Lz4Codec.Decompress(block.AsSpan(0, written), output));
            Assert.True(expected.ToArray().AsSpan().SequenceEqual(output), $"seed {seed}, round {round}");
        }
    }

    [Fact]
    public void An_LZ4_block_that_ends_with_a_match_decodes_up_to_the_last_byte_of_its_output()
    {
        // Lenient blocks end right after a match: the match fills the output to its last byte, with no room for a chunk.
        for (int offset = 1; offset <= 32; offset++)
        {
            for (int length = 4; length <= 40; length++)
            {
                var literals = TestData.Random(offset, offset + length);
                var block = new byte[200];
                int written = Lz4Sequences.WriteSequence(block, 0, literals, offset, length);
                var expected = new byte[offset + length];
                literals.CopyTo(expected, 0);
                for (int i = offset; i < expected.Length; i++) expected[i] = expected[i - offset];
                var output = new byte[expected.Length];
                Lz4Codec.Decompress(block.AsSpan(0, written), output);
                Assert.Equal(expected, output);
            }
        }
    }

    [Fact]
    public void The_fast_LZ4_encoder_finds_the_matches_of_shuffled_image_data()
    {
        // The step of the search grows slowly in data without matches (reference behaviour): noisy low-order bytes do not make it
        // skip the compressible high-order bytes that follow them.
        var data = TestData.Image16(500_000, 8);
        var shuffled = new byte[data.Length];
        ByteShuffling.Shuffle(data, shuffled, 2);
        var buffer = new byte[Lz4Codec.MaxCompressedLength(shuffled.Length)];
        int size = Lz4Codec.Compress(shuffled, buffer);
        Assert.True(size < shuffled.Length * 0.8, $"{size} bytes for {shuffled.Length}");
        var output = new byte[shuffled.Length];
        Lz4Codec.Decompress(buffer.AsSpan(0, size), output);
        Assert.Equal(shuffled, output);
    }

    [Fact]
    public void Zstandard_literals_of_every_length_around_the_fast_Huffman_loop_round_trip()
    {
        // Text-like literals: Huffman coded from 32 literals, one stream up to 1023 literals and four above; the fast loop of the decoder
        // runs while a stream has 64 bits left and stops 0 to 4 literals before the end.
        var rng = new Random(12);
        foreach (int length in Enumerable.Range(30, 120).Concat([1000, 1023, 1024, 1025, 4096, 70_001, 131_072]))
        {
            var data = new byte[length];
            for (int i = 0; i < length; i++) data[i] = (byte)"etaoinshrdlu   .,"[(int)Math.Min(16, -Math.Log(1 - rng.NextDouble()) * 4)];
            byte[] frame = ZstdEncoder.Compress(data, 1);
            var output = new byte[length];
            Assert.Equal(length, ZstdDecoder.Decompress(frame, output));
            Assert.True(data.AsSpan().SequenceEqual(output), $"length {length}");
        }
    }

    [Fact]
    public void Zstandard_matches_of_every_short_offset_round_trip_up_to_the_end_of_the_output()
    {
        for (int period = 1; period <= 33; period++)
        {
            foreach (int length in new[] { 40, 41, 100, 1000, 5000 })
            {
                var data = new byte[length];
                var pattern = TestData.Random(period, period);
                for (int i = 0; i < length; i++) data[i] = pattern[i % period];
                byte[] frame = ZstdEncoder.Compress(data, 3);
                var output = new byte[length + 40];
                output.AsSpan(length).Fill(0x77);
                Assert.Equal(length, ZstdDecoder.Decompress(frame, output));
                Assert.True(data.AsSpan().SequenceEqual(output.AsSpan(0, length)), $"period {period}, length {length}");
                // The frame declares its size: nothing is written after it.
                Assert.True(output.AsSpan(length).IndexOfAnyExcept((byte)0x77) < 0, $"period {period}, length {length}");
            }
        }
    }

    [Fact]
    public void Match_copies_exactly_at_the_room_limits_of_the_chunked_paths()
    {
        foreach (int offset in new[] { 7, 8, 15, 16, 17 })
        {
            foreach (int extra in new[] { 6, 7, 8, 14, 15, 16 })
            {
                for (int length = 1; length <= 50; length++)
                {
                    var history = TestData.Random(offset, offset * 97 + length);
                    var expected = new byte[offset + length];
                    history.CopyTo(expected, 0);
                    for (int i = offset; i < expected.Length; i++) expected[i] = expected[i - offset];
                    var backing = new byte[offset + length + extra + 8];
                    backing.AsSpan().Fill(0xA5);
                    history.CopyTo(backing, 0);
                    var buffer = backing.AsSpan(0, offset + length + extra);
                    LzCopy.Match(buffer, offset, offset, length);
                    Assert.True(expected.AsSpan().SequenceEqual(backing.AsSpan(0, offset + length)), $"offset {offset}, room {extra}, length {length}");
                    Assert.True(backing.AsSpan(offset + length + extra).IndexOfAnyExcept((byte)0xA5) < 0, $"offset {offset}, room {extra}, length {length}");
                }
            }
        }
    }

    [Fact]
    public void The_Huffman_code_lengths_are_those_of_a_priority_queue_construction()
    {
        var rng = new Random(3);
        var cases = new List<int[]>
        {
            Counts(s => s == 7 ? 10 : 0),
            Counts(s => s is 1 or 2 ? 5 : 0),
            Counts(_ => 1),
            Counts(s => s < 40 ? 100 : 0),
            Counts(s => 1 << Math.Min(s / 8, 20)),
        };
        for (int i = 0; i < 200; i++) cases.Add(Counts(_ => rng.Next(4) == 0 ? 0 : (int)Math.Pow(rng.Next(1, 1000), rng.Next(1, 3))));
        foreach (var counts in cases)
        {
            var actual = new byte[256];
            var expected = new byte[256];
            int maxBits = HuffmanEncoder.BuildCodeLengths(counts, actual);
            Assert.Equal(ReferenceCodeLengths(counts, expected), maxBits);
            Assert.Equal(expected, actual);
        }

        static int[] Counts(Func<int, int> count) => Enumerable.Range(0, 256).Select(count).ToArray();
    }

    /// <summary>The construction the encoder used before, with a priority queue ordered by (weight, node), lengths limited the same way.</summary>
    private static int ReferenceCodeLengths(int[] counts, Span<byte> lengths)
    {
        var weights = counts.Select(c => (long)c).ToArray();
        lengths.Clear();
        if (weights.Count(w => w > 0) < 2) return 0;
        while (true)
        {
            var parent = new int[512];
            var queue = new PriorityQueue<int, (long, int)>();
            for (int s = 0; s < 256; s++) if (weights[s] > 0) queue.Enqueue(s, (weights[s], s));
            int next = 256;
            while (queue.Count > 1)
            {
                queue.TryDequeue(out int a, out var pa);
                queue.TryDequeue(out int b, out var pb);
                parent[a] = parent[b] = next;
                queue.Enqueue(next, (pa.Item1 + pb.Item1, next));
                next++;
            }
            var depth = new int[512];
            for (int node = next - 2; node >= 256; node--) depth[node] = depth[parent[node]] + 1;
            int maxBits = 0;
            for (int s = 0; s < 256; s++)
            {
                lengths[s] = weights[s] == 0 ? (byte)0 : (byte)(depth[parent[s]] + 1);
                maxBits = Math.Max(maxBits, lengths[s]);
            }
            if (maxBits <= ZstdTables.MaxHuffmanBits) return maxBits;
            for (int s = 0; s < 256; s++) if (weights[s] > 0) weights[s] = (weights[s] + 1) / 2;
        }
    }

    [Fact]
    public void Every_Zstandard_level_round_trips_short_multi_block_and_run_heavy_inputs()
    {
        var runs = new byte[300_000];
        var rng = new Random(4);
        for (int i = 0; i < runs.Length;) { byte v = (byte)rng.Next(4); int n = rng.Next(1, 200); for (int k = 0; k < n && i < runs.Length; k++) runs[i++] = v; }
        var inputs = new[] { TestData.Random(5, 1), TestData.Random(7, 2), TestData.Repetitive(9), TestData.Random(300_000, 3), runs, TestData.Image16(200_000, 5) };
        for (int level = ZstdEncoder.MinLevel; level <= ZstdEncoder.MaxLevel; level++)
        {
            foreach (var data in inputs)
            {
                var output = new byte[data.Length];
                Assert.Equal(data.Length, ZstdDecoder.Decompress(ZstdEncoder.Compress(data, level), output));
                Assert.True(data.AsSpan().SequenceEqual(output), $"level {level}, {data.Length} bytes");
            }
        }
    }

    [Fact]
    public void XXH64_gives_the_values_of_the_specification_on_both_sides_of_the_32_byte_stripes()
    {
        // The bytes 0, 1, 2, ... of each length, against a plain transcription of the specification.
        var data = new byte[100];
        for (int i = 0; i < data.Length; i++) data[i] = (byte)i;
        foreach (int length in new[] { 0, 1, 31, 32, 33, 63, 64, 65, 100 })
            Assert.Equal(ReferenceXxh64(data.AsSpan(0, length)), XxHash64.Hash(data.AsSpan(0, length)));
    }

    /// <summary>A plain transcription of the XXH64 specification, without the fast reads.</summary>
    private static ulong ReferenceXxh64(ReadOnlySpan<byte> data)
    {
        const ulong p1 = 11400714785074694791UL, p2 = 14029467366897019727UL, p3 = 1609587929392839161UL, p4 = 9650029242287828579UL, p5 = 2870177450012600261UL;
        static ulong Round(ulong acc, ulong input) => System.Numerics.BitOperations.RotateLeft(acc + input * p2, 31) * p1;
        int i = 0;
        ulong h;
        if (data.Length >= 32)
        {
            ulong v1 = unchecked(p1 + p2), v2 = p2, v3 = 0, v4 = unchecked(0 - p1);
            for (; i + 32 <= data.Length; i += 32)
            {
                v1 = Round(v1, BinaryPrimitives.ReadUInt64LittleEndian(data[i..]));
                v2 = Round(v2, BinaryPrimitives.ReadUInt64LittleEndian(data[(i + 8)..]));
                v3 = Round(v3, BinaryPrimitives.ReadUInt64LittleEndian(data[(i + 16)..]));
                v4 = Round(v4, BinaryPrimitives.ReadUInt64LittleEndian(data[(i + 24)..]));
            }
            h = System.Numerics.BitOperations.RotateLeft(v1, 1) + System.Numerics.BitOperations.RotateLeft(v2, 7)
                + System.Numerics.BitOperations.RotateLeft(v3, 12) + System.Numerics.BitOperations.RotateLeft(v4, 18);
            foreach (ulong v in new[] { v1, v2, v3, v4 }) h = (h ^ Round(0, v)) * p1 + p4;
        }
        else
        {
            h = p5;
        }
        h += (ulong)data.Length;
        for (; i + 8 <= data.Length; i += 8) h = System.Numerics.BitOperations.RotateLeft(h ^ Round(0, BinaryPrimitives.ReadUInt64LittleEndian(data[i..])), 27) * p1 + p4;
        if (i + 4 <= data.Length)
        {
            h = System.Numerics.BitOperations.RotateLeft(h ^ (BinaryPrimitives.ReadUInt32LittleEndian(data[i..]) * p1), 23) * p2 + p3;
            i += 4;
        }
        for (; i < data.Length; i++) h = System.Numerics.BitOperations.RotateLeft(h ^ (data[i] * p5), 11) * p1;
        h ^= h >> 33;
        h *= p2;
        h ^= h >> 29;
        h *= p3;
        h ^= h >> 32;
        return h;
    }

    /// <summary>Every length up to a few vectors, then lengths around larger vector multiples.</summary>
    private static IEnumerable<int> Lengths(int itemSize)
    {
        for (int length = 0; length <= 6 * 16 + 2 * itemSize; length++) yield return length;
        foreach (int length in new[] { 1000, 1023, 4096, 4097, 65_536 + 13 }) yield return length;
    }
}
