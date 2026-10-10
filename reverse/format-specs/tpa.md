# TantraParam (.tpa) — Source of truth and PR #2 pipeline

> **What this doc covers:** the human-editable XML source that Tantra's
> `TantraParam_converting.exe` consumes, the binary `.tpa` it produces, the
> `dump-tpa-schema` tool that extracts the canonical schema from
> `tantradll.dll`, and the `parse-tpa` CLI command that ingests the XML
> directly into a SQLite file the server can use.

> **What this doc does NOT cover:** the binary `.tpa` file format itself.
> See [`tpa-binary-format.md` § Why we skip the .tpa binary](#why-we-skip-the-tpa-binary)
> for the reason and what would be needed to RE it.

---

## Why we skip the .tpa binary

The Tantra server reads from a binary `TantraParam_sv.tpa` (~2 MB) at startup.
We analyzed the file directly and via Hopper decompilation of `tantradll.dll`:

- **Shannon entropy 7.9999 / 8.0** — uniformly random.
- 256/256 byte values appear; byte-frequency distribution is flat.
- No magic, no header, no structure at any offset in the first 256 bytes.
- No `xor` / `aes` / `des` / `rc4` / `zlib` / `lz4` literals appear in
  `tantradll.dll`; the strings embedded in the DLL (the SQL `CREATE TABLE`
  statements, ODBC Excel driver string, etc.) describe the ODBC export path,
  not a file format reader.

`tantradll.dll` is ~176 KB and Hopper's public Python API exposes **only
stubs** for the actual reader/writer functions (`body.available: false,
reason: "Hopper's public Python API does not expose complete function body
ranges"`). To recover the file format we'd need a real Ghidra GUI
session, 1-3 weeks of work, and a strong chance the algorithm is a custom
cipher used by the Korean MMORPG development team in 2007-2010.

**We don't need any of that.** The XML is the human-editable source of
truth, and `TantraParam_converting.exe` is just the legacy
XML→`.tpa` tool. We bypass it and parse the XML directly. The server
(Phase 4/5) reads from our generated SQLite, not from the `.tpa`.

---

## Source of truth: `TantraParam.xml`

**Path on disk:** `Tantra Tools y XMLs/XML del Server/Patch 0.9.9/TantraParam.xml`
(canonical LATAM patch as of 2025-07).

**Format:** SpreadsheetML 2003 (`urn:schemas-microsoft-com:office:spreadsheet`).
~42k rows across 12+ worksheets. The file opens cleanly in
`System.Xml.Linq.XDocument`.

**Key observation:** the SpreadsheetML uses ASCII worksheet names
`"Monster"`, `"Item"`, `"NPC"`, `"Portal"` (case-insensitive). The
schema column names inside the four canonical tables match the
`CREATE TABLE` statements embedded in `tantradll.dll`.

| Worksheet | Rows (Patch 0.9.9) | Tantra domain |
|---|---:|---|
| Monster | 1,270 | monsters by ID |
| Item | 4,612 | items by ID |
| NPC | 405 | NPCs by ID |
| Portal | 182 | portals by ID |
| (other sheets) | varies | tasks, sets, towns, refinement, etc. — out of scope for PR #2 |

---

## Schema source: `tantradll.dll` (canonical)

`tantradll.dll` (176,128 bytes, 2017) embeds the 4 canonical `CREATE TABLE`
statements as ANSI strings inside the binary. They are the same strings
`TantraParam_converting.exe` reads when it exports to Excel via ODBC. We
extract them once and use the column definitions to drive the XML→SQLite
pipeline.

### Verified byte positions of the 4 CREATE TABLE strings (from Hopper RE)

| Address in DLL | Length | Table | Columns |
|---|---:|---|---:|
| `0x1d5e0` | 79 | Monster | 4 |
| `0x1d168` | 1,128 | Item | 54 |
| `0x1cdb0` | 946 | NPC | 56 |
| `0x1cc28` | 376 | Portal | 23 |

The strings are not encrypted or compressed — they are C-style null-terminated
ANSI strings starting with the literal `CREATE TABLE %s (`. `dump-tpa-schema`
finds all four positions, reads each to its null terminator, parses the
column list with a regex, and matches each statement to a table name
by column count (4→Monster, 54→Item, 56→NPC, 23→Portal).

### C# type inference from column name prefix

The Tantra codebase uses prefix conventions in the column names:

| Prefix | Inferred C# type | Wire size (bytes) |
|---|---|---:|
| `chi_sz*` | `string` | variable |
| `byte*` | `byte` | 1 |
| `s*` | `short` | 2 |
| `i*` | `int` | 4 |
| `id*` | `int` | 4 |
| `dw*` | `uint` | 4 |

The pattern matches what we see in Hopper-decompiled C++ function
signatures in `tantradll.dll` (the `Item` struct is a `STGItem` with
these field types).

---

## Pipeline: from XML to SQLite

```
TantraParam.xml
     │
     │  (human-editable source)
     ▼
dump-tpa-schema <tantradll.dll> --out tpa-schema.json
     │
     │  (4 tables, ~22 KB JSON, repeatable)
     ▼
parse-tpa  --schema tpa-schema.json \
            --xml TantraParam.xml    \
            --sqlite nirvana.db
     │
     │  (4 tables, ~6500 rows total in Patch 0.9.9)
     ▼
SQLite DB (item, monster, npc, portal tables)
     │
     │  (NirvanaOnline.Server reads at startup — Phase 4/5)
     ▼
Game runtime
```

---

## CLI surface

### `dump-tpa-schema <path-to-tantradll.dll> [--out <file>]`

Reads the DLL, extracts the 4 `CREATE TABLE` strings, emits JSON:

```json
{
  "Version": 1,
  "Source": "/path/to/tantradll.dll",
  "ExtractedAt": "2026-10-10T...Z",
  "TableCount": 4,
  "Tables": [
    {
      "Name": "Monster",
      "ColumnCount": 4,
      "Columns": [
        { "Name": "ID", "OdbcType": "NUMBER", "CSharpType": "int",   "SizeBytes": 4 },
        { "Name": "chi_szName", "OdbcType": "TEXT", "CSharpType": "string", "SizeBytes": 0 },
        { "Name": "byteSize", "OdbcType": "NUMBER", "CSharpType": "byte", "SizeBytes": 1 },
        { "Name": "byteReserve7", "OdbcType": "NUMBER", "CSharpType": "byte", "SizeBytes": 1 }
      ],
      "RawCreateTable": "CREATE TABLE %s (ID NUMBER,chi_szName TEXT,byteSize NUMBER,byteReserve7 NUMBER)"
    },
    { "Name": "Item",  ... 54 columns ... },
    { "Name": "NPC",   ... 56 columns ... },
    { "Name": "Portal",... 23 columns ... }
  ]
}
```

Exit code: `0` on success, `1` on file not found, `2` if fewer than 4
tables were matched (defensive — signals a missing or future-tantra
binary).

### `parse-tpa --schema <tpa-schema.json> --xml <TantraParam.xml> --sqlite <out.db> [--no-overwrite]`

Loads the schema, walks the SpreadsheetML 2003 worksheets, matches each
schema table to a worksheet by name (case-insensitive), reads the
header row to find the column index for each schema column, and inserts
each data row into a SQLite table named after the schema table
(lower-cased: `item`, `monster`, `npc`, `portal`).

Exit code: `0` on success, `1` on argument/parse error, `IOException`
on `--no-overwrite` if the SQLite file already exists.

Sample run (Patch 0.9.9):

```
$ dotnet run --project src/NirvanaOnline.AssetPipeline -- parse-tpa \
    --schema reverse/format-specs/tpa-schema.json \
    --xml "/Volumes/KINGSTON/Nueva carpeta/Tantra Tools y XMLs/XML del Server/Patch 0.9.9/TantraParam.xml" \
    --sqlite /tmp/nirvana.db

# parse-tpa: ...TantraParam.xml -> /tmp/nirvana.db
  Monster      1270 rows
  Item         4612 rows
  NPC           405 rows
  Portal        182 rows
```

---

## Output SQLite schema

```sql
CREATE TABLE item (
    id INTEGER PRIMARY KEY,
    "chi_szName" TEXT,
    "chi_szDescription" TEXT,
    "byteLevel" INTEGER,
    "byteClass" INTEGER,
    "sType" INTEGER,
    "iRupiah" INTEGER,
    "iSellRupiah" INTEGER,
    ...  (47 more columns per Item schema)
);
-- (similar for monster, npc, portal)
```

Notes:
- `ID` from the schema becomes the lower-cased `id` PRIMARY KEY column.
- All other column names are quoted (preserves case-sensitivity).
- Empty cells in the XML become `NULL` in SQLite (not `0` for numerics).
- Cell values that fail numeric parsing (e.g. `#REF!` from broken
  Excel references) become `NULL` rather than failing the whole row.

---

## Test coverage (5 xunit tests)

| Test | What it verifies |
|---|---|
| `ExtractTpaSchema_ExtractsAllFourTables` | `dump-tpa-schema` produces 4 tables (Item, Monster, NPC, Portal). |
| `ExtractTpaSchema_ItemHas54Columns` | Item table has 54 columns, first is `ID` (int), contains `chi_szName` (string), `iRupiah` (int). |
| `ParseTpaCommand_EndToEnd_ProducesPopulatedSqlite` | End-to-end XML→SQLite produces 4 non-empty tables. |
| `TantraParamSqliteWriter_CreatesAllFourTables` | Direct writer call produces 4 tables with >0 rows each. |
| `TantraParamSqliteWriter_RejectsOverwriteOfExistingFile` | `overwrite=false` throws `IOException` when file exists. |

Run with:
```bash
dotnet test tests/NirvanaOnline.AssetPipeline.Tests
```

---

## Future work (out of scope for PR #2)

- **Re-parse other TantraParam sheets** (Tasks, Sets, Towns, ItemRefining,
  Portals-by-area). The current parser only handles the 4 tables the
  schema describes. Adding more is a matter of expanding the expected
  column counts in `ExtractTpaSchemaCommand` once we know the full
  schema.
- **RE the .tpa binary** if a non-SQLite runtime source is ever needed
  (e.g. for direct read against a running Tantra.exe private server).
  This requires a real Ghidra GUI session on tantradll.dll and is
  estimated at 1-3 weeks of focused work.
- **Auto-watch the XML** and re-run `parse-tpa` on save, so editing
  TantraParam.xml automatically refreshes the server's SQLite. That's
  Phase 6/8 polish work.

---

## File map

| File | Role |
|---|---|
| `src/NirvanaOnline.AssetPipeline/Commands/ExtractTpaSchemaCommand.cs` | `dump-tpa-schema` CLI command + DLL parser. |
| `src/NirvanaOnline.AssetPipeline/Commands/ParseTpaCommand.cs` | `parse-tpa` CLI command (end-to-end orchestrator). |
| `src/NirvanaOnline.AssetPipeline/Formats/TpaSchema.cs` | Shared domain types (`TpaSchema`, `TpaTable`, `TpaColumn`). |
| `src/NirvanaOnline.AssetPipeline/Formats/TantraParamXmlParser.cs` | SpreadsheetML 2003 reader; maps worksheets to schema tables by name. |
| `src/NirvanaOnline.AssetPipeline/Formats/TantraParamSqliteWriter.cs` | Persists parsed records to a SQLite file; rejects overwrites unless opted in. |
| `tests/NirvanaOnline.AssetPipeline.Tests/ExtractTpaSchemaTests.cs` | 5 xunit tests (see above). |
| `reverse/format-specs/tpa-schema.json` | Committed generated schema (from `dump-t-schema` against the 2017 tantradll.dll). Update when patching tantradll.dll. |
