// ParseTmbCommand - lists entries in a .tmb mesh bundle and optionally extracts
// them. Geometry interpretation is out of scope (Phase 3 / Unity ScriptedImporter).

using NirvanaOnline.AssetPipeline.Formats;

namespace NirvanaOnline.AssetPipeline.Commands;

public static class ParseTmbCommand
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            Console.WriteLine("usage: parse-tmb <path> [--out <dir>]");
            Console.WriteLine("  Lists every sub-mesh in a .tmb archive; if --out is given,");
            Console.WriteLine("  also extracts each entry's raw blob to <dir>/<name>.bin.");
            return 0;
        }

        var path = args[0];
        string? outputDir = null;
        for (var i = 1; i < args.Length - 1; i++)
        {
            if (args[i] == "--out")
            {
                outputDir = args[i + 1];
                i++;
            }
        }

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"parse-tmb: file not found: {path}");
            return 1;
        }

        using var reader = TmbReader.Open(path);
        Console.WriteLine($"# parse-tmb: {path}");
        Console.WriteLine($"# version={reader.Version} entries={reader.Entries.Count} dataOffset=0x{GetDataOffset(reader):X}");
        foreach (var entry in reader.Entries)
        {
            Console.WriteLine($"  {entry.Size,8}  0x{entry.Offset:X}  {entry.Name}");
        }

        if (outputDir is not null)
        {
            Directory.CreateDirectory(outputDir);
            foreach (var entry in reader.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue;
                var safeName = entry.Name.Replace('/', '_').Replace('\\', '_');
                var outPath = Path.Combine(outputDir, safeName + ".bin");
                var bytes = reader.ReadSubMesh(entry);
                File.WriteAllBytes(outPath, bytes);
            }
            Console.WriteLine($"# extracted to: {outputDir}");
        }

        return 0;
    }

    private static int GetDataOffset(TmbReader reader)
    {
        // Same layout as .hpk: 12-byte header + count * 40-byte entry table.
        // Exposed via a small probe in the reader; for now the public surface
        // is the entry list, so the offset is recomputed in the command.
        return 12 + reader.Entries.Count * 40;
    }

    private static bool IsHelp(string s) => s is "--help" or "-h" or "/?";
}
