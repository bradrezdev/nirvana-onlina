// HpkReader - Tantra .hpk (Hpack) reverse-engineered asset archive reader.
//
// Reverse-engineered from real client files. Format summary:
//   12-byte header  : magic (LE u32 = 1) | count (LE u32) | dir_size (LE u32 = 12 + 264*count)
//   Directory       : 264-byte entries (32-byte ASCII name + 224 bytes padding
//                     + 4-byte payload_size + 4-byte cumulative_end_offset)
//   Data area       : contiguous payloads starting at offset = dir_size
//
// Each entry i records:
//   - payload_size[i]   : declared size of this entry's bytes (mostly redundant with delta,
//                        but kept so a reader doesn't depend on the previous entry's validity)
//   - cumulative_end[i] : total bytes emitted by the data area up to AND including this entry
//
// The actual length of entry i's payload is (cumulative_end[i] - cumulative_end[i-1]).
// Entry 0 always has payload_size=0 and cumulative_end=0 — it is a leading stub whose
// name is still meaningful. For entry i >= 1:
//   length    = cumulative_end[i] - cumulative_end[i-1]
//   data_offset = dir_size + cumulative_end[i-1]   (absolute file offset)
//
// Reference: docs/sdd/phase1-asset-re/spec.md (REQ-002) and
//            reverse/format-specs/hpk.md for the full header/entry layout
//            with real byte offsets from MAINUI.hpk.

using System.Buffers.Binary;
using System.Text;

namespace NirvanaOnline.AssetPipeline.Formats;

/// <summary>
/// A single record in a Tantra .hpk archive.
/// </summary>
/// <param name="Name">ASCII filename, e.g. <c>BMP_ADDRESS_ASURA.BMP</c>.</param>
/// <param name="Offset">
///   Absolute offset of this entry's payload within the .hpk file.
///   Computed as <c>dir_size + cumulative_end_offset_of_previous_entry</c>.
/// </param>
/// <param name="Size">Length of this entry's payload in bytes.</param>
public readonly record struct HpkEntry(string Name, long Offset, int Size);

/// <summary>
/// Random-access reader for Tantra .hpk (version 1) archives. Holds the file
/// handle open for the lifetime of the instance; per-entry reads are cheap
/// because they seek rather than copy.
/// </summary>
public sealed class HpkReader : IDisposable
{
    /// <summary>Format version; always 1 for the files we tested.</summary>
    public int Version { get; }

    /// <summary>Parsed entries in file order. Entry 0 is preserved even though
    /// its payload length is 0 — its <see cref="HpkEntry.Name"/> is still
    /// useful for round-trip tests.</summary>
    public IReadOnlyList<HpkEntry> Entries { get; }

    /// <summary>Absolute file offset of the data area (== dir_size from header).</summary>
    public long DataAreaOffset { get; }

    private readonly FileStream _stream;

    private HpkReader(int version, IReadOnlyList<HpkEntry> entries, long dataAreaOffset, FileStream stream)
    {
        Version = version;
        Entries = entries;
        DataAreaOffset = dataAreaOffset;
        _stream = stream;
    }

    /// <summary>Open a .hpk file from a path. Read-only, shared access.</summary>
    public static HpkReader Open(string path)
    {
        var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 4096,
            FileOptions.RandomAccess);
        try
        {
            return Parse(stream);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>Parse from a <see cref="FileStream"/>. Stream ownership transfers
    /// to the new <see cref="HpkReader"/>; the caller must not close it.</summary>
    private static HpkReader Parse(FileStream stream)
    {
        if (stream.Length < 12)
        {
            throw new InvalidDataException(
                $"File is too short to be an .hpk archive (need 12 header bytes, got {stream.Length}).");
        }

        Span<byte> headerBuf = stackalloc byte[12];
        if (stream.Read(headerBuf) != 12)
        {
            throw new InvalidDataException("Failed to read 12-byte .hpk header.");
        }

        var version = BinaryPrimitives.ReadInt32LittleEndian(headerBuf[..4]);
        var count = BinaryPrimitives.ReadInt32LittleEndian(headerBuf.Slice(4, 4));
        var dirSize = BinaryPrimitives.ReadInt32LittleEndian(headerBuf.Slice(8, 4));

        if (version != 1)
        {
            throw new InvalidDataException(
                $"Unsupported .hpk magic 0x{version:X8} (expected 1).");
        }

        // Directory layout we observed on real client files:
        //   12 header bytes + count entries * 264 bytes = dirSize.
        // The 264-byte entry layout is:
        //   +0x000  name[32]            ASCII filename, null-padded
        //   +0x020  reserved[224]       always zero in observed files
        //   +0x100  payload_size (u32)  declared size of this entry's payload
        //   +0x104  cumulative_end (u32) end offset within the data area
        const int HeaderSize = 12;
        const int EntrySize = 264;
        const int NameSize = 32;
        const int PayloadSizeOffset = 32 + 224;        // 0x100
        const int CumulativeEndOffset = 32 + 224 + 4;  // 0x104

        if (count < 0 || dirSize != HeaderSize + count * EntrySize)
        {
            throw new InvalidDataException(
                $"Directory size mismatch: header.dir_size = {dirSize}, " +
                $"computed = {HeaderSize + count * (long)EntrySize} (count = {count}).");
        }

        var entries = new List<HpkEntry>(count);
        Span<byte> entryBuf = stackalloc byte[EntrySize];
        long prevCumulativeEnd = 0;
        var dataAreaOffset = (long)dirSize;

        for (var i = 0; i < count; i++)
        {
            if (stream.Read(entryBuf) != EntrySize)
            {
                throw new InvalidDataException(
                    $"Failed to read directory entry {i} of {count} (file truncated?).");
            }

            var nameRaw = entryBuf[..NameSize];
            var nameStr = ReadNullTerminatedAscii(nameRaw);

            var declaredSize = BinaryPrimitives.ReadUInt32LittleEndian(
                entryBuf.Slice(PayloadSizeOffset, 4));
            var cumulativeEnd = BinaryPrimitives.ReadUInt32LittleEndian(
                entryBuf.Slice(CumulativeEndOffset, 4));

            int thisSize;
            if (i == 0)
            {
                // Leading stub: declared size and cumulative end are both 0.
                thisSize = 0;
            }
            else if (cumulativeEnd < prevCumulativeEnd)
            {
                throw new InvalidDataException(
                    $"Entry {i} cumulative end {cumulativeEnd} is smaller than previous {prevCumulativeEnd}.");
            }
            else
            {
                // Length = cumulative end of THIS entry - cumulative end of PREVIOUS.
                // (declaredSize is informational; some files have a ±2 byte drift
                // between declaredSize and the actual delta, so we trust the
                // cumulative_end field as the source of truth.)
                thisSize = (int)(cumulativeEnd - prevCumulativeEnd);
            }

            var thisOffset = dataAreaOffset + prevCumulativeEnd;
            entries.Add(new HpkEntry(nameStr, thisOffset, thisSize));
            prevCumulativeEnd = cumulativeEnd;
        }

        return new HpkReader(version, entries, dataAreaOffset, stream);
    }

    /// <summary>
    /// Read this entry's payload into a freshly-allocated byte[]. Use
    /// <see cref="Extract(HpkEntry, string)"/> to write directly to disk.
    /// </summary>
    public byte[] ReadEntry(HpkEntry entry)
    {
        var buf = new byte[entry.Size];
        if (entry.Size == 0)
        {
            return buf;
        }

        _stream.Seek(entry.Offset, SeekOrigin.Begin);
        var read = 0;
        while (read < entry.Size)
        {
            var n = _stream.Read(buf, read, entry.Size - read);
            if (n == 0)
            {
                throw new EndOfStreamException(
                    $"Entry {entry.Name} expected {entry.Size} bytes, got {read} before EOF.");
            }
            read += n;
        }

        return buf;
    }

    /// <summary>Write this entry's payload to <paramref name="outputPath"/>.</summary>
    public void Extract(HpkEntry entry, string outputPath)
    {
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _stream.Seek(entry.Offset, SeekOrigin.Begin);
        using var fs = new FileStream(
            outputPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None);
        Span<byte> buf = stackalloc byte[4096];
        var remaining = entry.Size;
        while (remaining > 0)
        {
            var toRead = Math.Min(buf.Length, remaining);
            var read = _stream.Read(buf[..toRead]);
            if (read == 0)
            {
                throw new EndOfStreamException(
                    $"Entry {entry.Name} expected {entry.Size} bytes, ran out before completion.");
            }
            fs.Write(buf[..read]);
            remaining -= read;
        }
    }

    /// <summary>Extract every non-empty entry to <paramref name="outputDirectory"/>.
    /// Skips entries whose name is empty or contains path-traversal characters.</summary>
    public void ExtractAll(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        foreach (var entry in Entries)
        {
            if (entry.Size <= 0)
            {
                continue;
            }
            if (string.IsNullOrEmpty(entry.Name) ||
                entry.Name.Contains("..", StringComparison.Ordinal) ||
                entry.Name.Contains('/', StringComparison.Ordinal) ||
                entry.Name.Contains('\\', StringComparison.Ordinal))
            {
                continue;
            }

            Extract(entry, Path.Combine(outputDirectory, entry.Name));
        }
    }

    /// <summary>Best-effort ASCII decode; trims trailing nulls/spaces.</summary>
    private static string ReadNullTerminatedAscii(ReadOnlySpan<byte> raw)
    {
        var end = raw.Length;
        while (end > 0 && (raw[end - 1] == 0x00 || raw[end - 1] == (byte)' '))
        {
            end--;
        }
        return Encoding.ASCII.GetString(raw[..end]);
    }

    public void Dispose() => _stream.Dispose();
}
