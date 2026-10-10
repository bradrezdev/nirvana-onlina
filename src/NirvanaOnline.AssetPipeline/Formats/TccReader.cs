// TccReader - reads Tantra's .tcc map format (the per-zone heightmap + geometry pack).
//
// The .tcc file format is OBSERVED, not yet fully understood. The header is
// documented and parsed below. The data area is a sparse array of (index, value)
// pairs; the actual heightmap dimensions, the grid stride, and the meaning of
// the per-entry indices all require Ghidra RE of Tantra.exe + HT3DHeaven.dll
// (Phase 3 work).
//
// This PR ships the header parser + a "raw preview" PNG that visualises the first
// N bytes of the data area as a greyscale image. It is intentionally NOT a real
// heightmap render — it just shows the byte distribution so a human can confirm
// "this file is non-empty and starts at this byte" without opening a hex editor.

using System.Text;

namespace NirvanaOnline.AssetPipeline.Formats;

public sealed class TccReader : IDisposable
{
    public string FilePath { get; }
    public TccHeader Header { get; }
    public long DataAreaOffset => HeaderSize;
    public long DataAreaLength => new FileInfo(FilePath).Length - HeaderSize;
    private const int HeaderSize = 64;

    private TccReader(string filePath, TccHeader header)
    {
        FilePath = filePath;
        Header = header;
    }

    public static TccReader Open(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("tcc not found", path);
        }

        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64, FileOptions.SequentialScan);
        Span<byte> head = stackalloc byte[64];
        fs.ReadExactly(head);

        // Offsets per the hex dump analysis (see reverse/format-specs/tcc.md):
        //   0x00: "1.3\0"                       (5 bytes, version)
        //   0x04: "X2004.04.27 00:44:03\0..."    (variable-length build timestamp, NUL-padded)
        //   0x1D: "TANTRA_MAP\0"                (10 bytes, magic)
        //   0x3A: 0x0002 0x0004 0x0004 ...       (small int16 flags, observed on Jina1st)
        var version = ReadAsciiZ(head.Slice(0, 4));
        var magicSlice = head.Slice(0x1D, 10);
        var magic = ReadAsciiZ(magicSlice);
        if (magic != "TANTRA_MAP")
        {
            throw new InvalidDataException(
                $"not a TANTRA_MAP file: magic at 0x1D was '{magic}' (file: {path})");
        }

        // The build timestamp string starts at offset 5 and is NUL-terminated within
        // the bytes leading up to the magic. We scan for the next NUL.
        var tsBytes = head.Slice(5, 0x1C - 5);
        var ts = ReadAsciiZ(tsBytes);

        return new TccReader(path, new TccHeader(version, magic, ts));
    }

    private static string ReadAsciiZ(ReadOnlySpan<byte> field)
    {
        // Stop at the first NUL byte (or end of field, whichever comes first).
        // This handles both NUL-terminated C strings AND NUL-padded fixed-width fields.
        var end = field.Length;
        for (var i = 0; i < field.Length; i++)
        {
            if (field[i] == 0) { end = i; break; }
        }
        return Encoding.ASCII.GetString(field[..end]);
    }

    public byte[] ReadFirstBytes(int count)
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        count = (int)Math.Min(count, DataAreaLength);
        var buffer = new byte[count];
        using var fs = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
        fs.Seek(DataAreaOffset, SeekOrigin.Begin);
        fs.ReadExactly(buffer);
        return buffer;
    }

    public void Dispose() { /* no managed resources to release */ }
}

public readonly record struct TccHeader(string Version, string Magic, string BuildTimestamp);
