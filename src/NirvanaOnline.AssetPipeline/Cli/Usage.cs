// Usage - the canonical help text for NirvanaOnline.AssetPipeline.
//
// Printed on:
//   - bare invocation (no args)
//   - --help / -h flag
//   - unknown verb (with a short hint)
//
// Keep this single source-of-truth string so every command path surfaces
// the same command list.

namespace NirvanaOnline.AssetPipeline.Cli;

public static class Usage
{
    public const string Banner =
        "NirvanaOnline.AssetPipeline — Tantra asset reverse-engineering CLI (Phase 1).";

    public static readonly string[] Commands =
    [
        "  dump-header <path>           Print first 64 bytes of any file as hex+ASCII.",
        "  parse-hpk <path> [--out <dir>]   List/extract entries from a .hpk pack.",
        "  parse-tpa <path>             Stub. Implemented in PR #2.",
        "  parse-tmb <path>             Stub. Implemented in PR #3.",
        "  parse-tcc <path>             Stub. Implemented in PR #4.",
    ];

    public static void WriteTo(TextWriter writer)
    {
        writer.WriteLine(Banner);
        writer.WriteLine();
        writer.WriteLine("Usage: NirvanaOnline.AssetPipeline <command> [options]");
        writer.WriteLine();
        foreach (var line in Commands)
        {
            writer.WriteLine(line);
        }
        writer.WriteLine();
        writer.WriteLine("Run `NirvanaOnline.AssetPipeline <command> --help` for command-specific help.");
        writer.WriteLine();
    }
}
