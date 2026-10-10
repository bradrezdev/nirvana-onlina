// CommandDispatcher - hand-rolled verb dispatcher.
//
// Constraint: no System.CommandLine, no Microsoft.Extensions.Hosting.
// We split argv[0..] on whitespace, lower-case the verb, and route to a
// static Run(string[]) on the right command class. Each command returns
// its own exit code; the dispatcher propagates it.
//
// REQ-006 acceptance:
//   - bare invocation         -> usage on stdout, exit 0
//   - --help / -h             -> usage on stdout, exit 0
//   - unknown verb            -> usage hint on stderr, exit 1
//   - recognized verb         -> delegate, propagate exit code

using NirvanaOnline.AssetPipeline.Commands;
using NirvanaOnline.AssetPipeline.Formats;

namespace NirvanaOnline.AssetPipeline.Cli;

public static class CommandDispatcher
{
    public static int Dispatch(string[] args)
    {
        // No args or help flag -> print usage to stdout, exit 0.
        if (args.Length == 0 || IsHelp(args[0]))
        {
            Usage.WriteTo(Console.Out);
            return 0;
        }

        // Strip the verb off the front; everything after is the command's argv.
        var verb = args[0];
        var rest = args.Length > 1 ? args[1..] : Array.Empty<string>();

        return verb switch
        {
            "dump-header"      => DumpHeaderCommand.Run(rest),
            "dump-tpa-schema"  => ExtractTpaSchemaCommand.Run(rest),
            "parse-hpk"        => ParseHpkCommand.Run(rest),
            "parse-tpa"        => ParseTpaCommand.Run(rest),
            "parse-tmb"        => NotYetImplemented("parse-tmb", "PR #3"),
            "parse-tcc"        => NotYetImplemented("parse-tcc", "PR #4"),
            _                  => UnknownVerb(verb),
        };
    }

    private static bool IsHelp(string s) =>
        s is "--help" or "-h" or "/?" or "help";

    private static int UnknownVerb(string verb)
    {
        Console.Error.WriteLine($"unknown command: {verb}");
        Console.Error.WriteLine("usage: NirvanaOnline.AssetPipeline <command> [options]");
        return 1;
    }

    private static int NotYetImplemented(string verb, string inPr)
    {
        Console.WriteLine($"{verb}: implemented in {inPr} — coming soon.");
        return 0;
    }
}

/// <summary>
/// Inner command class for `parse-hpk &lt;path&gt; [--out &lt;dir&gt;]`. Lives next
/// to the dispatcher on purpose: a CLI sub-command should not need its own
/// source file when it's a few lines of glue around a reader.
/// </summary>
internal static class ParseHpkCommand
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            Console.WriteLine("usage: parse-hpk <path> [--out <dir>]");
            Console.WriteLine("  Lists every entry in a .hpk archive; if --out is given,");
            Console.WriteLine("  also extracts each non-empty entry to <dir>/<name>.");
            return 0;
        }

        var path = args[0];
        string? outputDir = null;
        for (var i = 1; i < args.Length - 1; i++)
        {
            if (args[i] == "--out")
            {
                outputDir = args[i + 1];
                i++; // skip the value too.
            }
        }

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"parse-hpk: file not found: {path}");
            return 1;
        }

        using var reader = HpkReader.Open(path);
        Console.WriteLine($"# parse-hpk: {path}");
        Console.WriteLine($"# version={reader.Version} entries={reader.Entries.Count} dataOffset=0x{reader.DataAreaOffset:X}");
        foreach (var entry in reader.Entries)
        {
            Console.WriteLine($"  {entry.Size,8}  0x{entry.Offset:X}  {entry.Name}");
        }

        if (outputDir != null)
        {
            Directory.CreateDirectory(outputDir);
            reader.ExtractAll(outputDir);
            Console.WriteLine($"# extracted to: {outputDir}");
        }

        return 0;
    }

    private static bool IsHelp(string s) => s is "--help" or "-h" or "/?";
}
