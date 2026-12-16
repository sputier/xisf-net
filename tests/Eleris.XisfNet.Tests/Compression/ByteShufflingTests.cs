using Eleris.XisfNet.Compression;
using Eleris.XisfNet.Fuzzing;

namespace Eleris.XisfNet.Tests.Compression;

public class ByteShufflingTests
{
    [Fact]
    public void Shuffle_groups_the_bytes_of_two_byte_items_by_significance()
    {
        byte[] source = [1, 2, 3, 4, 5, 6];
        var shuffled = new byte[6];
        ByteShuffling.Shuffle(source, shuffled, 2);
        Assert.Equal(new byte[] { 1, 3, 5, 2, 4, 6 }, shuffled);
    }

    [Fact]
    public void Shuffle_groups_the_bytes_of_four_byte_items_by_significance()
    {
        byte[] source = [1, 2, 3, 4, 11, 12, 13, 14];
        var shuffled = new byte[8];
        ByteShuffling.Shuffle(source, shuffled, 4);
        Assert.Equal(new byte[] { 1, 11, 2, 12, 3, 13, 4, 14 }, shuffled);
    }

    [Fact]
    public void Shuffle_with_an_item_size_of_one_copies_the_bytes()
    {
        byte[] source = [9, 8, 7];
        var shuffled = new byte[3];
        ByteShuffling.Shuffle(source, shuffled, 1);
        Assert.Equal(source, shuffled);
    }

    [Fact]
    public void Shuffle_copies_the_trailing_bytes_that_do_not_make_an_item_as_they_are()
    {
        byte[] source = [1, 2, 3, 4, 5, 6, 7];
        var shuffled = new byte[7];
        ByteShuffling.Shuffle(source, shuffled, 3);
        Assert.Equal(new byte[] { 1, 4, 2, 5, 3, 6, 7 }, shuffled);
        var restored = new byte[7];
        ByteShuffling.Unshuffle(shuffled, restored, 3);
        Assert.Equal(source, restored);
    }

    [Fact]
    public void A_block_shorter_than_one_item_is_left_unchanged()
    {
        byte[] source = [1, 2, 3];
        var shuffled = new byte[3];
        ByteShuffling.Shuffle(source, shuffled, 8);
        Assert.Equal(source, shuffled);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(3)]
    public void Unshuffle_restores_what_Shuffle_did_for_every_length_modulo_the_item_size(int itemSize)
    {
        for (int length = 0; length <= 3 * itemSize + 2; length++)
        {
            var source = Seeds.Noise(length, length + itemSize);
            var shuffled = new byte[length];
            var restored = new byte[length];
            ByteShuffling.Shuffle(source, shuffled, itemSize);
            ByteShuffling.Unshuffle(shuffled, restored, itemSize);
            Assert.Equal(source, restored);
        }
    }

    [Fact]
    public void Large_blocks_round_trip()
    {
        var source = TestData.Image32(100_003, 1)[..400_011];
        var shuffled = new byte[source.Length];
        var restored = new byte[source.Length];
        ByteShuffling.Shuffle(source, shuffled, 4);
        ByteShuffling.Unshuffle(shuffled, restored, 4);
        Assert.Equal(source, restored);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-4)]
    public void A_non_positive_item_size_is_rejected(int itemSize)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ByteShuffling.Shuffle(new byte[4], new byte[4], itemSize));
        Assert.Throws<ArgumentOutOfRangeException>(() => ByteShuffling.Unshuffle(new byte[4], new byte[4], itemSize));
    }

    [Fact]
    public void A_destination_of_another_length_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => ByteShuffling.Shuffle(new byte[4], new byte[5], 2));
        Assert.Throws<ArgumentException>(() => ByteShuffling.Unshuffle(new byte[4], new byte[3], 2));
    }

    [Fact]
    public void Overlapping_spans_are_rejected()
    {
        var buffer = new byte[8];
        Assert.Throws<ArgumentException>(() => ByteShuffling.Shuffle(buffer.AsSpan(0, 4), buffer.AsSpan(2, 4), 2));
    }

    [Fact]
    public void A_huge_item_size_with_no_whole_item_copies_the_block_at_once()
    {
        byte[] source = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
        var shuffled = new byte[10];
        var restored = new byte[10];
        ByteShuffling.Shuffle(source, shuffled, int.MaxValue);
        Assert.Equal(source, shuffled);
        ByteShuffling.Unshuffle(shuffled, restored, int.MaxValue);
        Assert.Equal(source, restored);
    }
}
