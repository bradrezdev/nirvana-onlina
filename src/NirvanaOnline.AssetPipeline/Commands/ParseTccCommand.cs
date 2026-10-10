// ParseTccCommand - parses a .tcc map file's header and emits a raw-preview PNG.
//
// MVP for PR #4: this proves the file is readable, the header parses, and
// we can produce SOME image. The actual heightmap decode is Phase 3 work
// (see reverse/format-specs/tcc.md for the hand-off).

using System.Text.Json;
using NirvanaOnline.AssetPipeline.Formats;

namespace NirvanaOnline.AssetPipeline.Commands;

public static class ParseTccCommand
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            Console.WriteLine("usage: parse-tcc <path> [--out <dir>] [--preview-bytes N]");
            Console.WriteLine("  Parses a .tcc map file's header (version, magic, build timestamp)");
            Console.WriteLine("  and emits a raw-preview PNG of the first --preview-bytes bytes");
            Console.WriteLine("  of the data area. NOT a real heightmap render — see");
            Console.WriteLine("  reverse/format-specs/tcc.md for the full hand-off to Phase 3.");
            return 0;
        }

        var path = args[0];
        string? outputDir = null;
        var previewBytes = 65536;
        for (var i = 1; i < args.Length - 1; i++)
        {
            switch (args[i])
            {
                case "--out": outputDir = args[i + 1]; i++; break;
                case "--preview-bytes" when int.TryParse(args[i + 1], out var n):
                    previewBytes = n; i++; break;
            }
        }

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"parse-tcc: file not found: {path}");
            return 1;
        }

        using var reader = TccReader.Open(path);
        Console.WriteLine($"# parse-tcc: {path}");
        Console.WriteLine($"# version:     {reader.Header.Version}");
        Console.WriteLine($"# magic:       {reader.Header.Magic}");
        Console.WriteLine($"# build:       {reader.Header.BuildTimestamp}");
        Console.WriteLine($"# dataOffset:  0x{reader.DataAreaOffset:X}");
        Console.WriteLine($"# dataLength:  {reader.DataAreaLength} bytes");

        if (outputDir is not null)
        {
            Directory.CreateDirectory(outputDir);
            var jsonPath = Path.Combine(outputDir, "tile_data.json");
            var pngPath = Path.Combine(outputDir, "terrain_preview.png");
            var stem = Path.GetFileNameWithoutExtension(path);

            File.WriteAllText(jsonPath, JsonSerializer.Serialize(new
            {
                source = path,
                header = new
                {
                    version = reader.Header.Version,
                    magic = reader.Header.Magic,
                    build = reader.Header.BuildTimestamp,
                },
                dataAreaOffset = reader.DataAreaOffset,
                dataAreaLength = reader.DataAreaLength,
                note = "preview PNG visualises the first bytes of the data area; it is NOT a real heightmap render",
            }, new JsonSerializerOptions { WriteIndented = true }));

            TccVisualizer.WritePreviewPng(reader, pngPath, previewBytes);

            Console.WriteLine($"# wrote {jsonPath}");
            Console.WriteLine($"# wrote {pngPath} (preview of first {previewBytes} bytes)");
        }

        return 0;
    }

    private static bool IsHelp(string s) => s is "--help" or "-h" or "/?";
}
