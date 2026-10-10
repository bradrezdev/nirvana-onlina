// ExtractTpaSchemaCommand - extracts the 4 CREATE TABLE schema definitions embedded in
// tantradll.dll and emits them as a structured JSON document.
//
// Tantra's tantradll.dll has the SQL CREATE TABLE statements for Item, Monster, NPC, and
// Portal hardcoded as ANSI strings inside the binary. TantraParam_converting.exe reads them
// out of the DLL, substitutes the table name into "%s", and uses them to export the
// .tpa TantraParam data to Excel via ODBC. We do the same extraction here, but emit JSON
// suitable for downstream tooling (e.g. a future C# TpaReader for the .tpa binary itself,
// which is encrypted and out of scope for Phase 1).
//
// The TantraParam.tpa binary format itself is a separate, encrypted format not handled by
// this tool. See reverse/format-specs/tpa.md for details on that gap.

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NirvanaOnline.AssetPipeline.Formats;

namespace NirvanaOnline.AssetPipeline.Commands;

public static class ExtractTpaSchemaCommand
{
    private static readonly byte[] CreateTableMarker = Encoding.ASCII.GetBytes("CREATE TABLE %s (");
    private static readonly string[] TableNames = { "Monster", "Item", "NPC", "Portal" };

    public static int Run(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("usage: dump-tpa-schema <path-to-tantradll.dll> [--out <file>]");
            return 1;
        }

        var dllPath = args[0];
        string? outPath = null;
        for (var i = 1; i < args.Length - 1; i++)
        {
            if (args[i] == "--out")
            {
                outPath = args[i + 1];
            }
        }

        if (!File.Exists(dllPath))
        {
            Console.Error.WriteLine($"file not found: {dllPath}");
            return 1;
        }

        var data = File.ReadAllBytes(dllPath);
        var schema = Extract(data, dllPath);
        var json = JsonSerializer.Serialize(schema, new JsonSerializerOptions { WriteIndented = true });

        if (outPath != null)
        {
            var dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(outPath, json);
            Console.WriteLine($"wrote {outPath} ({json.Length} bytes, {schema.Tables.Count} tables)");
        }
        else
        {
            Console.WriteLine(json);
        }

        return schema.Tables.Count == TableNames.Length ? 0 : 2;
    }

    public static TpaSchema Extract(byte[] dllData, string sourcePath)
    {
        // Find every occurrence of "CREATE TABLE %s (".
        var positions = new List<int>();
        var firstByte = CreateTableMarker[0];
        for (var i = 0; i <= dllData.Length - CreateTableMarker.Length; i++)
        {
            if (dllData[i] != firstByte) continue;
            var match = true;
            for (var j = 1; j < CreateTableMarker.Length; j++)
            {
                if (dllData[i + j] != CreateTableMarker[j])
                {
                    match = false;
                    break;
                }
            }
            if (match)
            {
                positions.Add(i);
            }
        }

        // Each CREATE TABLE statement is a C string (null-terminated). Extract until
        // the first null byte after the opening paren.
        var rawSql = new List<string>();
        foreach (var pos in positions)
        {
            var start = pos;
            var end = start;
            while (end < dllData.Length && dllData[end] != 0)
            {
                end++;
            }
            rawSql.Add(Encoding.ASCII.GetString(dllData, start, end - start));
        }

        // Each CREATE TABLE references the table name via "%s" placeholder. The actual
        // table name string lives nearby in the binary (we identified these via Hopper
        // disassembly of tantradll.dll: Item=0x1001d168, Monster=0x1001d5e0, NPC=0x1001cdb0,
        // Portal=0x1001cc28). For runtime extraction we infer the table name by counting
        // the number of columns and matching to the known schema size.
        //
        // Monster: 4 columns
        // Portal: 22 columns
        // NPC: 50 columns
        // Item: 54 columns
        var expectedColumnCounts = new Dictionary<string, int>
        {
            ["Item"] = 54,
            ["Monster"] = 4,
            ["NPC"] = 56,
            ["Portal"] = 23,
        };

        var tables = new List<TpaTable>();
        foreach (var sql in rawSql)
        {
            var columns = ParseColumns(sql);
            var matched = expectedColumnCounts.FirstOrDefault(kv => kv.Value == columns.Count);
            if (matched.Key is null)
            {
                // Skip unrecognized CREATE TABLE (defensive).
                continue;
            }
            tables.Add(new TpaTable
            {
                Name = matched.Key,
                ColumnCount = columns.Count,
                Columns = columns,
                RawCreateTable = sql,
            });
        }

        // Stable order: Item, Monster, NPC, Portal.
        tables.Sort((a, b) => Array.IndexOf(TableNames, a.Name).CompareTo(Array.IndexOf(TableNames, b.Name)));

        return new TpaSchema
        {
            Version = 1,
            Source = sourcePath,
            ExtractedAt = DateTime.UtcNow.ToString("o"),
            TableCount = tables.Count,
            Tables = tables,
        };
    }

    private static List<TpaColumn> ParseColumns(string createTableSql)
    {
        // Format: "CREATE TABLE %s (ID NUMBER,chi_szName TEXT,byteSize NUMBER,...byteReserve7 NUMBER)"
        var match = Regex.Match(createTableSql, @"\(([^)]*)\)", RegexOptions.Singleline);
        if (!match.Success) return new List<TpaColumn>();

        var inner = match.Groups[1].Value;
        var parts = inner.Split(',').Select(p => p.Trim()).ToList();

        var columns = new List<TpaColumn>();
        foreach (var part in parts)
        {
            // Skip the "%s" placeholder.
            if (part.StartsWith("%s")) continue;

            var tokens = part.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2) continue;

            var colName = tokens[0];
            var colOdbcType = tokens[1];
            var (csharpType, sizeBytes) = InferType(colName);

            columns.Add(new TpaColumn
            {
                Name = colName,
                OdbcType = colOdbcType,
                CSharpType = csharpType,
                SizeBytes = sizeBytes,
            });
        }

        return columns;
    }

    private static (string CSharpType, int SizeBytes) InferType(string columnName)
    {
        // Infer the wire-format type from the column name prefix used by the Tantra codebase.
        if (columnName.StartsWith("chi_sz", StringComparison.Ordinal)) return ("string", 0);
        if (columnName.StartsWith("byte", StringComparison.Ordinal)) return ("byte", 1);
        if (columnName.StartsWith("dw", StringComparison.Ordinal)) return ("uint", 4);
        if (columnName.StartsWith("s", StringComparison.Ordinal)) return ("short", 2);
        if (columnName.StartsWith("id", StringComparison.Ordinal)) return ("int", 4);
        if (columnName.StartsWith("i", StringComparison.Ordinal)) return ("int", 4);
        // Fallback (shouldn't happen with the known schema).
        return ("int", 4);
    }
}
