// ParseTpaCommand - parses TantraParam.xml (SpreadsheetML 2003) using a schema
// previously extracted from tantradll.dll, and writes the result to SQLite.
//
// This is the XML-driven path: TantraParam.xml is the human-editable source of truth
// that TantraParam_converting.exe normally converts into the encrypted .tpa binary.
// We skip the .tpa round-trip entirely and ingest the XML directly.

using System.Text.Json;
using NirvanaOnline.AssetPipeline.Formats;

namespace NirvanaOnline.AssetPipeline.Commands;

public static class ParseTpaCommand
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            Console.WriteLine("usage: parse-tpa --schema <tpa-schema.json> --xml <tantraparam.xml> --sqlite <out.db> [--no-overwrite]");
            Console.WriteLine("  Parses TantraParam.xml (SpreadsheetML 2003) using the schema");
            Console.WriteLine("  extracted from tantradll.dll, and writes the 4 canonical tables");
            Console.WriteLine("  (item, monster, npc, portal) to <out.db>.");
            return 0;
        }

        string? schemaPath = null;
        string? xmlPath = null;
        string? sqlitePath = null;
        var overwrite = true;

        for (var i = 0; i < args.Length - 1; i++)
        {
            switch (args[i])
            {
                case "--schema": schemaPath = args[i + 1]; i++; break;
                case "--xml": xmlPath = args[i + 1]; i++; break;
                case "--sqlite": sqlitePath = args[i + 1]; i++; break;
                case "--no-overwrite": overwrite = false; break;
            }
        }

        if (schemaPath is null || xmlPath is null || sqlitePath is null)
        {
            Console.Error.WriteLine("parse-tpa: --schema, --xml and --sqlite are required");
            return 1;
        }

        if (!File.Exists(schemaPath))
        {
            Console.Error.WriteLine($"parse-tpa: schema not found: {schemaPath}");
            return 1;
        }
        if (!File.Exists(xmlPath))
        {
            Console.Error.WriteLine($"parse-tpa: xml not found: {xmlPath}");
            return 1;
        }

        TpaSchema schema;
        try
        {
            var json = File.ReadAllText(schemaPath);
            schema = JsonSerializer.Deserialize<TpaSchema>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
            }) ?? throw new InvalidDataException("schema deserialized to null");
        }
        catch (JsonException ex)
        {
            Console.Error.WriteLine($"parse-tpa: invalid schema JSON: {ex.Message}");
            return 1;
        }

        var parser = new TantraParamXmlParser();
        var parsed = parser.Parse(xmlPath, schema);
        var writer = new TantraParamSqliteWriter();
        var result = writer.Write(sqlitePath, schema, parsed, overwrite);

        Console.WriteLine($"# parse-tpa: {xmlPath} -> {sqlitePath}");
        foreach (var (table, count) in result.RowsWritten)
        {
            Console.WriteLine($"  {table,-10} {count,6} rows");
        }
        return 0;
    }

    private static bool IsHelp(string s) => s is "--help" or "-h" or "/?";
}
