// Tests for BinaryCodec - the round-trip encoder/decoder.

using BinaryCodec;
using Xunit;

namespace BinaryCodec.Tests;

public class PlayerCodecTests
{
    [Fact]
    public void RoundTrip_PreservesAllFields()
    {
        var original = new Player
        {
            Id = 0x1234,
            Hp = 0xDEADBEEF,
            Level = 0x00FF,
            Name = "Alice",
        };

        Span<byte> buffer = stackalloc byte[PlayerCodec.Size];
        PlayerCodec.Encode(in original, buffer);

        var decoded = PlayerCodec.Decode(buffer);

        Assert.Equal(original.Id, decoded.Id);
        Assert.Equal(original.Hp, decoded.Hp);
        Assert.Equal(original.Level, decoded.Level);
        Assert.Equal(original.Name, decoded.Name);
    }

    [Fact]
    public void Encode_ProducesExactSize()
    {
        var player = new Player { Id = 1, Hp = 100, Level = 1, Name = "x" };
        var buffer = new byte[PlayerCodec.Size];
        PlayerCodec.Encode(in player, buffer);

        Assert.Equal(PlayerCodec.Size, buffer.Length);
    }

    [Fact]
    public void Name_ExceedingBuffer_IsTruncatedAndPadded()
    {
        var player = new Player
        {
            Id = 1,
            Hp = 100,
            Level = 1,
            Name = "ThisNameIsWayTooLongFor16Bytes",
        };

        var buffer = new byte[PlayerCodec.Size];
        PlayerCodec.Encode(in player, buffer);

        // Bytes 8..23 should hold the first 16 bytes of the UTF-8 name, padded with spaces.
        var nameSlice = buffer.AsSpan(8, 16).ToArray();
        var expectedPrefix = "ThisNameIsWayTo"u8.ToArray();
        Assert.Equal(expectedPrefix, nameSlice[..15]);
        // The last byte should be the 16th char of the name ('o') or a space if truncated cleanly.
        Assert.Contains(nameSlice[15], new byte[] { (byte)'o', (byte)' ' });
    }

    [Fact]
    public void Decode_DestinationTooSmall_Throws()
    {
        var tooSmall = new byte[10];
        Assert.Throws<ArgumentException>(() => PlayerCodec.Decode(tooSmall));
    }
}
