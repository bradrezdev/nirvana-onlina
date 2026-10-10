// BinaryCodec - Phase 0 mini-project #2
//
// A small binary serialization library that demonstrates:
//   - Span<byte> / ReadOnlySpan<byte> and MemoryMarshal
//   - Little-endian byte order (matches Tantra's likely wire format on x86)
//   - Fixed-size layout with explicit padding/alignment
//   - Round-trip encode/decode with no allocations on the hot path
//
// The Tantra protocol will be reverse-engineered into a similar shape during
// Phase 3 (NirvanaOnline.Protocol). This is the warm-up.

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace BinaryCodec;

/// <summary>
/// A player record with a fixed binary layout, suitable for a game protocol.
/// Total size: 24 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 24)]
public readonly record struct Player
{
    public required ushort Id { get; init; }
    public required uint Hp { get; init; }
    public required ushort Level { get; init; }

    /// <summary>Fixed-size UTF-8 name (16 bytes), space-padded.</summary>
    public required string Name { get; init; }
}

public static class PlayerCodec
{
    public const int Size = 24;

    /// <summary>Encodes a Player into a 24-byte buffer in little-endian order.</summary>
    public static void Encode(in Player player, Span<byte> destination)
    {
        if (destination.Length < Size)
        {
            throw new ArgumentException(
                $"Destination must be at least {Size} bytes (got {destination.Length}).",
                nameof(destination));
        }

        // Zero the buffer so the 16-byte Name field is space-padded by default.
        destination.Clear();

        BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(0, 2), player.Id);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(2, 4), player.Hp);
        BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(6, 2), player.Level);
        EncodeFixedName(player.Name, destination.Slice(8, 16));
    }

    /// <summary>Decodes a 24-byte buffer into a Player.</summary>
    public static Player Decode(ReadOnlySpan<byte> source)
    {
        if (source.Length < Size)
        {
            throw new ArgumentException(
                $"Source must be at least {Size} bytes (got {source.Length}).",
                nameof(source));
        }

        ushort id = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(0, 2));
        uint hp = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(2, 4));
        ushort level = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(6, 2));
        string name = DecodeFixedName(source.Slice(8, 16));

        return new Player
        {
            Id = id,
            Hp = hp,
            Level = level,
            Name = name,
        };
    }

    private static void EncodeFixedName(string name, Span<byte> destination)
    {
        // Truncate or pad the name with spaces to fit 16 bytes in UTF-8.
        var maxBytes = destination.Length;
        var sourceBytes = System.Text.Encoding.UTF8.GetBytes(name);
        var copyBytes = Math.Min(sourceBytes.Length, maxBytes);
        sourceBytes.AsSpan(0, copyBytes).CopyTo(destination);
        if (copyBytes < maxBytes)
        {
            destination[copyBytes..].Fill((byte)' ');
        }
    }

    private static string DecodeFixedName(ReadOnlySpan<byte> source)
    {
        // Trim trailing spaces to recover the original short name.
        var end = source.Length;
        while (end > 0 && source[end - 1] == (byte)' ')
        {
            end--;
        }

        return System.Text.Encoding.UTF8.GetString(source[..end]);
    }
}
