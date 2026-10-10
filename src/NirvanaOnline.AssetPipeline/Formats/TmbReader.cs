// TmbReader - reads Tantra's .tmb mesh bundle format.
//
// The .tmb is a simple PAK with the same header layout as .hpk (version 1, 12-byte
// header, then count entries of 32-byte ASCII name + 4-byte LE offset + 4-byte LE size).
// The data region is opaque 3D mesh + animation data; we expose the entry table and
// per-sub-mesh raw blobs only. Geometry interpretation is out of scope for Phase 1 and
// will be handled in Phase 3 by a Unity ScriptedImporter that converts the raw bytes
// to a Unity Mesh + AnimationClip.

using System.Buffers.Binary;
using System.Text;

namespace NirvanaOnline.AssetPipeline.Formats;

public sealed class TmbReader : IDisposable
{
    private readonly FileStream? _fileStream;
    private readonly byte[]? _backingBuffer;
    private readonly int _dataAreaOffset;

    public int Version { get; }
    public IReadOnlyList<TmbEntry> Entries { get; }

    private TmbReader(int version, IReadOnlyList<TmbEntry> entries, FileStream? fileStream, byte[]? backingBuffer, int dataAreaOffset)
    {
        Version = version;
        Entries = entries;
        _fileStream = fileStream;
        _backingBuffer = backingBuffer;
        _dataAreaOffset = dataAreaOffset;
    }

    public static TmbReader Open(string path)
    {
        // Quick header sniff: 12 bytes to know the count, then we can size the entry table.
        Span<byte> head = stackalloc byte[12];
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 12, FileOptions.SequentialScan))
        {
            fs.ReadExactly(head);
        }

        var version = BinaryPrimitives.ReadInt32LittleEndian(head.Slice(0, 4));
        if (version != 1)
        {
            throw new InvalidDataException($"unsupported TMB version {version} (only version 1 is known)");
        }

        var count = BinaryPrimitives.ReadInt32LittleEndian(head.Slice(4, 4));
        var dataSize = BinaryPrimitives.ReadInt32LittleEndian(head.Slice(8, 4));
        var headerBytes = 12 + count * 40;
        var totalBytes = headerBytes + dataSize;

        // Open once, seek past the 12-byte global header, then read the entry table.
        // (Previous version opened a second FileStream and forgot to seek, which made
        // the parser re-read the global header as the first entry name.)
        var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
        fileStream.Seek(12, SeekOrigin.Begin);

        var entries = new List<TmbEntry>(count);
        Span<byte> entryBuf = stackalloc byte[40];
        for (var i = 0; i < count; i++)
        {
            fileStream.ReadExactly(entryBuf);
            var name = ExtractAsciiName(entryBuf.Slice(0, 32));
            var offset = BinaryPrimitives.ReadInt32LittleEndian(entryBuf.Slice(32, 4));
            var size = BinaryPrimitives.ReadInt32LittleEndian(entryBuf.Slice(36, 4));
            entries.Add(new TmbEntry(name, offset, size));
        }

        return new TmbReader(version, entries, fileStream, backingBuffer: null, headerBytes);
    }

    public byte[] ReadSubMesh(TmbEntry entry)
    {
        if (entry.Offset < 0 || entry.Size < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(entry), "negative offset/size");
        }

        var buffer = new byte[entry.Size];
        if (_backingBuffer is not null)
        {
            Array.Copy(_backingBuffer, _dataAreaOffset + entry.Offset, buffer, 0, entry.Size);
        }
        else if (_fileStream is not null)
        {
            _fileStream.Seek(_dataAreaOffset + entry.Offset, SeekOrigin.Begin);
            _fileStream.ReadExactly(buffer);
        }
        else
        {
            throw new ObjectDisposedException(nameof(TmbReader));
        }
        return buffer;
    }

    private static string ExtractAsciiName(ReadOnlySpan<byte> field)
    {
        var end = field.Length;
        while (end > 0 && field[end - 1] == 0)
        {
            end--;
        }
        return Encoding.ASCII.GetString(field[..end]);
    }

    public void Dispose()
    {
        _fileStream?.Dispose();
    }
}

public readonly record struct TmbEntry(string Name, int Offset, int Size);
