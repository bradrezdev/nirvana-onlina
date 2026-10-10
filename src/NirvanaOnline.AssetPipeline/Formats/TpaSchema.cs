// Shared domain types for the TantraParam (.tpa) schema. Produced by
// ExtractTpaSchemaCommand (extracted from tantradll.dll) and consumed by
// TantraParamXmlParser and TantraParamSqliteWriter.

namespace NirvanaOnline.AssetPipeline.Formats;

public sealed class TpaSchema
{
    public int Version { get; set; }
    public string Source { get; set; } = "";
    public string ExtractedAt { get; set; } = "";
    public int TableCount { get; set; }
    public List<TpaTable> Tables { get; set; } = new();
}

public sealed class TpaTable
{
    public string Name { get; set; } = "";
    public int ColumnCount { get; set; }
    public List<TpaColumn> Columns { get; set; } = new();
    public string RawCreateTable { get; set; } = "";
}

public sealed class TpaColumn
{
    public string Name { get; set; } = "";
    public string OdbcType { get; set; } = "";
    public string CSharpType { get; set; } = "";
    public int SizeBytes { get; set; }
}
