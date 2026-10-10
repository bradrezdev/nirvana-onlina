// Tests for ExtractTpaSchemaCommand and the TantraParam XML -> SQLite pipeline.
//
// The Tantra client install path is required to run the end-to-end parse-tpa tests.
// Tests that only need tantradll.dll (e.g. schema extraction) skip on missing fixture.

using System.Text.Json;
using NirvanaOnline.AssetPipeline.Commands;
using NirvanaOnline.AssetPipeline.Formats;
using Xunit;

namespace NirvanaOnline.AssetPipeline.Tests;

public class ExtractTpaSchemaTests
{
    private const string TantraDllPath = "/Volumes/KINGSTON/Nueva carpeta/Tantra Tools y XMLs/tantradll.dll";
    private const string TantraParamXmlPath = "/Volumes/KINGSTON/Nueva carpeta/Tantra Tools y XMLs/XML del Server/Patch 0.9.9/TantraParam.xml";

    [Fact]
    public void ExtractTpaSchema_ExtractsAllFourTables()
    {
        if (!File.Exists(TantraDllPath))
        {
            return; // tantradll.dll not present
            return;
        }

        var bytes = File.ReadAllBytes(TantraDllPath);
        var schema = ExtractTpaSchemaCommand.Extract(bytes, TantraDllPath);

        Assert.Equal(4, schema.Tables.Count);
        var names = schema.Tables.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("Item", names);
        Assert.Contains("Monster", names);
        Assert.Contains("NPC", names);
        Assert.Contains("Portal", names);
    }

    [Fact]
    public void ExtractTpaSchema_ItemHas54Columns()
    {
        if (!File.Exists(TantraDllPath))
        {
            return; // tantradll.dll not present
            return;
        }

        var bytes = File.ReadAllBytes(TantraDllPath);
        var schema = ExtractTpaSchemaCommand.Extract(bytes, TantraDllPath);
        var item = schema.Tables.First(t => t.Name == "Item");

        Assert.Equal(54, item.ColumnCount);
        Assert.Equal("ID", item.Columns[0].Name);
        Assert.Equal("int", item.Columns[0].CSharpType);
        Assert.Contains(item.Columns, c => c.Name == "chi_szName" && c.CSharpType == "string");
        Assert.Contains(item.Columns, c => c.Name == "iRupiah" && c.CSharpType == "int");
    }

    [Fact]
    public void ParseTpaCommand_EndToEnd_ProducesPopulatedSqlite()
    {
        if (!File.Exists(TantraDllPath) || !File.Exists(TantraParamXmlPath))
        {
            return; // tantra install path missing
            return;
        }

        var schemaBytes = File.ReadAllBytes(TantraDllPath);
        var schema = ExtractTpaSchemaCommand.Extract(schemaBytes, TantraDllPath);

        var tmpDir = Path.Combine(Path.GetTempPath(), "nirvana-tpa-test-" + Guid.NewGuid().ToString("N"));
        var schemaPath = Path.Combine(tmpDir, "schema.json");
        var dbPath = Path.Combine(tmpDir, "nirvana.db");
        Directory.CreateDirectory(tmpDir);
        try
        {
            File.WriteAllText(schemaPath,
                JsonSerializer.Serialize(schema, new JsonSerializerOptions { WriteIndented = true }));

            var exit = InvokeParseTpa(schemaPath, TantraParamXmlPath, dbPath);
            Assert.Equal(0, exit);
            Assert.True(File.Exists(dbPath));

            using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}");
            conn.Open();

            foreach (var tableName in new[] { "item", "monster", "npc", "portal" })
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"SELECT COUNT(*) FROM \"{tableName}\";";
                var count = Convert.ToInt32(cmd.ExecuteScalar());
                Assert.True(count > 0, $"expected {tableName} to be non-empty but had {count} rows");
            }
        }
        finally
        {
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, recursive: true);
        }
    }

    [Fact]
    public void TantraParamSqliteWriter_CreatesAllFourTables()
    {
        if (!File.Exists(TantraDllPath) || !File.Exists(TantraParamXmlPath))
        {
            return; // tantra install path missing
            return;
        }

        var schema = ExtractTpaSchemaCommand.Extract(File.ReadAllBytes(TantraDllPath), TantraDllPath);
        var parser = new TantraParamXmlParser();
        var parsed = parser.Parse(TantraParamXmlPath, schema);

        var tmpPath = Path.Combine(Path.GetTempPath(), "nirvana-sql-test-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            var writer = new TantraParamSqliteWriter();
            var result = writer.Write(tmpPath, schema, parsed);

            Assert.Equal(4, result.RowsWritten.Count);
            Assert.All(result.RowsWritten.Values, count => Assert.True(count > 0));
        }
        finally
        {
            if (File.Exists(tmpPath)) File.Delete(tmpPath);
        }
    }

    [Fact]
    public void TantraParamSqliteWriter_RejectsOverwriteOfExistingFile()
    {
        if (!File.Exists(TantraDllPath) || !File.Exists(TantraParamXmlPath))
        {
            return; // tantra install path missing
        }

        var schema = ExtractTpaSchemaCommand.Extract(File.ReadAllBytes(TantraDllPath), TantraDllPath);
        var parser = new TantraParamXmlParser();
        var parsed = parser.Parse(TantraParamXmlPath, schema);
        var writer = new TantraParamSqliteWriter();

        var tmpPath = Path.Combine(Path.GetTempPath(), "nirvana-overwrite-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            // First write succeeds (no file exists yet).
            writer.Write(tmpPath, schema, parsed);
            Assert.True(File.Exists(tmpPath));

            // A second write with overwrite=false must throw because the file is there.
            Assert.Throws<IOException>(() =>
                writer.Write(tmpPath, schema, parsed, overwrite: false));
        }
        finally
        {
            if (File.Exists(tmpPath)) File.Delete(tmpPath);
        }
    }

    private static int InvokeParseTpa(string schemaPath, string xmlPath, string dbPath)
    {
        // Same dispatch path as the CLI uses. We avoid spawning a child dotnet process
        // because that needs a built binary, and this test is self-contained.
        var json = File.ReadAllText(schemaPath);
        var schema = JsonSerializer.Deserialize<TpaSchema>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        }) ?? throw new InvalidDataException("schema deserialized to null");

        var parser = new TantraParamXmlParser();
        var parsed = parser.Parse(xmlPath, schema);
        var writer = new TantraParamSqliteWriter();
        writer.Write(dbPath, schema, parsed);
        return 0;
    }
}
