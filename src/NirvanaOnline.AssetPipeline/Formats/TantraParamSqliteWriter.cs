// TantraParamSqliteWriter - persists parsed TantraParam XML data into a SQLite database.
//
// The output schema mirrors the 4 canonical tables (Item, Monster, NPC, Portal) with
// column types inferred from the schema extracted from tantradll.dll. The SQLite file
// is the runtime format for NirvanaOnline.Server (Phase 4/5); running parse-tpa once
// before the server starts gives it a fully populated database.

using System.Globalization;
using Microsoft.Data.Sqlite;

namespace NirvanaOnline.AssetPipeline.Formats;

public sealed class TantraParamSqliteWriter
{
    public WriterResult Write(string sqlitePath, TpaSchema schema, ParsedTantraParam data, bool overwrite = true)
    {
        if (File.Exists(sqlitePath))
        {
            if (!overwrite)
            {
                throw new IOException($"SQLite file already exists and overwrite=false: {sqlitePath}");
            }
            // SQLite writes a -wal and -shm file alongside the main db when journal_mode=WAL
            // is enabled (the default in Microsoft.Data.Sqlite for some connection strings).
            // Those files must be deleted too or the next open() will replay the WAL and
            // resurrect the table data on top of our fresh CREATE TABLE.
            File.Delete(sqlitePath);
            TryDelete(sqlitePath + "-wal");
            TryDelete(sqlitePath + "-shm");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(sqlitePath))!);

        var connStr = new SqliteConnectionStringBuilder { DataSource = sqlitePath }.ToString();
        using var conn = new SqliteConnection(connStr);
        conn.Open();

        var rowsWritten = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var table in schema.Tables)
        {
            CreateTable(conn, table);
            var written = 0;
            if (data.Tables.TryGetValue(table.Name, out var records))
            {
                written = BulkInsert(conn, table, records);
            }
            rowsWritten[table.Name] = written;
        }

        return new WriterResult(sqlitePath, rowsWritten);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* best-effort */ }
    }

    private static void CreateTable(SqliteConnection conn, TpaTable table)
    {
        using var cmd = conn.CreateCommand();
        var cols = new List<string> { "id INTEGER PRIMARY KEY" };
        foreach (var col in table.Columns)
        {
            if (string.Equals(col.Name, "ID", StringComparison.Ordinal)) continue;
            cols.Add($"{QuoteIdent(col.Name)} {SqlTypeFor(col)}");
        }
        cmd.CommandText = $"CREATE TABLE IF NOT EXISTS {QuoteIdent(table.Name.ToLowerInvariant())} ({string.Join(", ", cols)});";
        cmd.ExecuteNonQuery();
    }

    private static int BulkInsert(SqliteConnection conn, TpaTable table, IReadOnlyList<Dictionary<string, object?>> records)
    {
        if (records.Count == 0) return 0;

        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;

        var colNames = table.Columns.Select(c => c.Name).ToList();
        var quotedCols = string.Join(", ", colNames.Select(QuoteIdent));
        var placeholders = string.Join(", ", colNames.Select((_, i) => $"@p{i}"));
        cmd.CommandText = $"INSERT INTO {QuoteIdent(table.Name.ToLowerInvariant())} ({quotedCols}) VALUES ({placeholders});";

        for (var i = 0; i < colNames.Count; i++)
        {
            cmd.Parameters.Add(new SqliteParameter($"@p{i}", SqliteType.Blob));
        }

        var written = 0;
        foreach (var record in records)
        {
            for (var i = 0; i < colNames.Count; i++)
            {
                var raw = record.TryGetValue(colNames[i], out var v) ? v : null;
                cmd.Parameters[i].Value = NormalizeForSqlite(raw);
            }
            written += cmd.ExecuteNonQuery();
        }

        tx.Commit();
        return written;
    }

    private static object NormalizeForSqlite(object? value)
    {
        // SqliteParameter.Value DBNull.Value means NULL.
        if (value is null) return DBNull.Value;
        if (value is string s)
        {
            return string.IsNullOrEmpty(s) ? DBNull.Value : s;
        }
        return value;
    }

    private static string SqlTypeFor(TpaColumn col)
    {
        return col.CSharpType switch
        {
            "string" => "TEXT",
            "byte" => "INTEGER",
            "short" => "INTEGER",
            "int" => "INTEGER",
            "uint" => "INTEGER",
            _ => "TEXT",
        };
    }

    private static string QuoteIdent(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

    public sealed class WriterResult
    {
        public string SqlitePath { get; }
        public IReadOnlyDictionary<string, int> RowsWritten { get; }

        public WriterResult(string sqlitePath, IReadOnlyDictionary<string, int> rowsWritten)
        {
            SqlitePath = sqlitePath;
            RowsWritten = rowsWritten;
        }
    }
}
