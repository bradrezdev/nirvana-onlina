using System.Buffers.Binary;
using System.Text;

namespace NirvanaOnline.Local;

/// <summary>Read the texture atlas shipped in the Jina1st HPK. No archive paths are extracted.</summary>
internal sealed class JinaTerrain
{
    private const int EntrySize = 264;
    private const int SectionCount = 16;
    private const int SectionPixels = 512;
    private sealed record Entry(long Offset, int Length);
    private readonly string path;
    private readonly Entry[]? entries;
    private readonly long sourceLength;
    private readonly DateTime lastModified;

    private JinaTerrain(string path, Entry[]? entries = null, long sourceLength = 0,
        DateTime lastModified = default, string? error = null)
    {
        this.path = path;
        this.entries = entries;
        this.sourceLength = sourceLength;
        this.lastModified = lastModified;
        Error = error;
    }

    public bool Available => entries is not null;
    public string? Error { get; }

    internal static JinaTerrain Open(string path)
    {
        if (!File.Exists(path)) return new(path);
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length is < 12 or > 32 * 1024 * 1024)
                throw new InvalidDataException();
            Span<byte> header = stackalloc byte[12];
            file.ReadExactly(header);
            var count = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
            var directoryEnd = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
            if (BinaryPrimitives.ReadInt32LittleEndian(header) != 1 || count is < 17 or > 1024 ||
                directoryEnd != 12 + count * EntrySize || directoryEnd >= file.Length)
                throw new InvalidDataException();

            var directory = new byte[count * EntrySize];
            file.ReadExactly(directory);
            var found = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            long previousEnd = directoryEnd;
            for (var i = 0; i < count; i++)
            {
                ReadOnlySpan<byte> row = directory.AsSpan(i * EntrySize, EntrySize);
                var name = Encoding.ASCII.GetString(row[..32]).Split('\0')[0];
                var size = BinaryPrimitives.ReadInt32LittleEndian(row[256..]);
                var start = (long)directoryEnd + BinaryPrimitives.ReadUInt32LittleEndian(row[260..]);
                // This terrain pack indexes the beginning of each payload, not its end.
                if (size < 0 || start != previousEnd || start + size > file.Length || !found.TryAdd(name, new(start, size)))
                    throw new InvalidDataException();
                previousEnd = start + size;
            }
            if (previousEnd != file.Length || !found.ContainsKey("Minimap_Jina1st.dds"))
                throw new InvalidDataException();

            var tiles = new Entry[SectionCount];
            Span<byte> dds = stackalloc byte[128];
            for (var i = 0; i < tiles.Length; i++)
            {
                if (!found.TryGetValue($"section{i}.dds", out var entry) ||
                    entry.Length < 128 + SectionPixels * SectionPixels / 2 || entry.Length > 1024 * 1024)
                    throw new InvalidDataException();
                file.Position = entry.Offset;
                file.ReadExactly(dds);
                if (!dds[..4].SequenceEqual("DDS "u8) || !dds[84..88].SequenceEqual("DXT1"u8) ||
                    BinaryPrimitives.ReadInt32LittleEndian(dds[12..]) != SectionPixels ||
                    BinaryPrimitives.ReadInt32LittleEndian(dds[16..]) != SectionPixels)
                    throw new InvalidDataException();
                tiles[i] = entry;
            }
            return new(path, tiles, file.Length, File.GetLastWriteTimeUtc(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new(path, error: "No se pudo leer el TerrainTex.hpk de Jina1st.");
        }
    }

    internal IResult Read(int index)
    {
        if (entries is null || index < 0 || index >= entries.Length) return Results.NotFound();
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length != sourceLength || File.GetLastWriteTimeUtc(path) != lastModified)
                return Results.Problem("El paquete cambió. Reinicia Nirvana para volver a leerlo.", statusCode: 409);
            var entry = entries[index];
            var bytes = new byte[entry.Length];
            file.Position = entry.Offset;
            file.ReadExactly(bytes);
            return Results.Bytes(bytes, "application/octet-stream");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Results.Problem("No se pudo leer la sección del terreno.", statusCode: 422);
        }
    }
}
