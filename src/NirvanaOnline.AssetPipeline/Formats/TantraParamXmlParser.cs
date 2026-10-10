// TantraParamXmlParser - reads the SpreadsheetML 2003 format of TantraParam.xml.
//
// The XML is the human-editable source of truth. Tantra's TantraParam_converting.exe
// consumes the XML, opens an ODBC connection to Excel, and emits a binary .tpa for
// the runtime. We skip the .tpa round-trip entirely and parse the XML directly.
//
// Schema source: tantradll.dll embeds the canonical column names and ODBC types as
// four CREATE TABLE statements. ExtractTpaSchemaCommand pulls them out to
// tpa-schema.json; this parser consumes that JSON to know which cells to extract
// from each worksheet.

using System.Globalization;
using System.Xml.Linq;

namespace NirvanaOnline.AssetPipeline.Formats;

public sealed class TantraParamXmlParser
{
    private static readonly XNamespace Ss = "urn:schemas-microsoft-com:office:spreadsheet";

    public ParsedTantraParam Parse(string xmlPath, TpaSchema schema)
    {
        var doc = XDocument.Load(xmlPath);
        var root = doc.Root ?? throw new InvalidDataException($"empty XML: {xmlPath}");

        var byName = schema.Tables.ToDictionary(t => t.Name, StringComparer.Ordinal);
        var result = new Dictionary<string, List<Dictionary<string, object?>>>(StringComparer.Ordinal);

        foreach (var worksheet in root.Elements(Ss + "Worksheet"))
        {
            var wsName = (string?)worksheet.Attribute(Ss + "Name");
            if (wsName is null) continue;
            var matched = byName.FirstOrDefault(kv => MatchWorksheet(wsName, kv.Key));
            if (matched.Key is null) continue;

            var table = matched.Value;
            var tableNode = worksheet.Element(Ss + "Table");
            if (tableNode is null) continue;

            var rows = tableNode.Elements(Ss + "Row").ToList();
            if (rows.Count < 2) continue;

            // Build a header index: column name -> cell index.
            var headerCells = rows[0].Elements(Ss + "Cell").ToList();
            var columnIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < headerCells.Count; i++)
            {
                var name = ExtractCellText(headerCells[i]);
                if (!string.IsNullOrEmpty(name) && !columnIndex.ContainsKey(name))
                {
                    columnIndex[name] = i;
                }
            }

            var records = new List<Dictionary<string, object?>>();
            for (var r = 1; r < rows.Count; r++)
            {
                var dataCells = rows[r].Elements(Ss + "Cell").ToList();
                if (dataCells.Count == 0) continue;

                var record = new Dictionary<string, object?>(StringComparer.Ordinal);
                foreach (var col in table.Columns)
                {
                    if (!columnIndex.TryGetValue(col.Name, out var idx)) continue;
                    if (idx >= dataCells.Count) { record[col.Name] = null; continue; }
                    var rawText = ExtractCellText(dataCells[idx]);
                    record[col.Name] = ConvertCell(rawText, col);
                }
                records.Add(record);
            }

            result[matched.Key] = records;
        }

        return new ParsedTantraParam(result);
    }

    // The schema names (Item, Monster, NPC, Portal) are the canonical "DB table" names.
    // The worksheets in TantraParam.xml have localized names ("아이템", "몹", "NPC", "포탈").
    // We don't try to match by display name (would need a localization table per client
    // patch); we match by the FIRST schema column (ID) being present in the header.
    private static bool MatchWorksheet(string worksheetName, string schemaTableName)
    {
        // Tantra's TantraParam.xml uses ASCII names: "Monster", "Item", "NPC", "Portal".
        // We use case-insensitive match because some patches may use "monster" or "ITEM".
        return string.Equals(worksheetName, schemaTableName, StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractCellText(XElement cell)
    {
        var data = cell.Element(Ss + "Data");
        return data?.Value;
    }

    private static object? ConvertCell(string? raw, TpaColumn schemaColumn)
    {
        if (string.IsNullOrEmpty(raw)) return null;

        try
        {
            return schemaColumn.CSharpType switch
            {
                "string" => raw,
                "byte" => byte.Parse(raw, CultureInfo.InvariantCulture),
                "short" => short.Parse(raw, CultureInfo.InvariantCulture),
                "int" => int.Parse(raw, CultureInfo.InvariantCulture),
                "uint" => uint.Parse(raw, CultureInfo.InvariantCulture),
                _ => raw,
            };
        }
        catch (FormatException)
        {
            // Tantra's editor sometimes leaves "#REF!" or other marker strings in numeric
            // columns. Surface them as null rather than failing the whole row.
            return null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }
}

public sealed class ParsedTantraParam
{
    public IReadOnlyDictionary<string, IReadOnlyList<Dictionary<string, object?>>> Tables { get; }

    public ParsedTantraParam(Dictionary<string, List<Dictionary<string, object?>>> tables)
    {
        Tables = tables.ToDictionary(
            kv => kv.Key,
            kv => (IReadOnlyList<Dictionary<string, object?>>)kv.Value,
            StringComparer.Ordinal);
    }
}
