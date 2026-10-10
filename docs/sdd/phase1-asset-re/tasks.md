# Phase 1: Easy-Format RE Asset Pipeline — Tasks

**Status**: APPROVED proposal + spec (2026-10-09, 3 user-locked decisions).
**Change**: `phase1-asset-re`
**Project**: NirvanaOnline (`/Volumes/KINGSTON/Nueva carpeta/Source/`)
**Stack**: C# .NET 8, xUnit 2.5.3, hand-rolled `string[] args` dispatch, no `System.CommandLine`.
**Delivery strategy**: `auto-chain` (4 PRs already split and approved in proposal §5).

---

## Review Workload Forecast

| Field | Value |
|-------|-------|
| Estimated changed lines | ~1,300 across 4 PRs; each ≤ 400 |
| 400-line budget risk | Low (per PR); Medium (cumulative) |
| Chained PRs recommended | Yes (locked by proposal §5) |
| Suggested split | PR #1 → PR #2 → PR #3 → PR #4 |
| Chain strategy | stacked-to-main (each PR targets `main` after predecessor merges) |

Decision needed before apply: No
Chained PRs recommended: Yes
Chain strategy: stacked-to-main
400-line budget risk: Low

---

## Resolved Questions (from spec §6)

1. **TpaReader schema source** — runtime tool `tools/ExtractTantradllSql.cs` emits `reverse/format-specs/tpa-schema.json` at dev time; TpaReader consumes the JSON. **Locked.**
2. **Image library** — `SixLabors.ImageSharp` 3.x (cross-platform, MIT, no native deps). **Locked.**
3. **PR cadence routing** — stack PR #2/3/4 on `main` after predecessor merges. **Locked.**

---

## Global Sequencing

```
PR #1 ---> main ---> PR #2 ---> main ---> PR #3 ---> main ---> PR #4 ---> main
```

| # | Branch | Base | Target |
|---|--------|------|--------|
| 1 | `feature/phase1-pr1-assetpipeline-scaffold` | `main` | `main` |
| 2 | `feature/phase1-pr2-assetpipeline-tpa` | `main` (after #1 merges) | `main` |
| 3 | `feature/phase1-pr3-assetpipeline-tmb` | `main` (after #2 merges) | `main` |
| 4 | `feature/phase1-pr4-assetpipeline-tcc` | `main` (after #3 merges) | `main` |

### `gh pr create` template (each PR)

- **Title**: `feat(asset-pipeline): <short summary>`
- **Body**:
  ```
  ## Summary
  <one-paragraph description>

  ## Linked requirements
  - REQ-NNN, REQ-NNN

  ## Test evidence
  - `dotnet build NirvanaOnline.sln` → 0 warnings
  - `dotnet test` → N green

  ## LOC
  - changed: <count>

  ## Out of scope
  - <list, or "none">
  ```

---

## Pre-PR-1 sanity check (user runs before PR #1)

- [ ] `java -version` not required (Phase 1 has no Java/Ghidra).
- [ ] `dotnet --version` returns 8.0.425+.
- [ ] `git status` clean on `main`.
- [ ] `export COPYFILE_DISABLE=1` in shell init (avoid macOS resource-fork pollution).
- [ ] On M4: no Unity Editor, no Ghidra, no Tantra.exe open.
- [ ] Source dir: `/Volumes/KINGSTON/Nueva carpeta/Source/` is writable.
- [ ] Originals dir: `/Volumes/KINGSTON/Nueva carpeta/{Server,Tantra Level Cliente,Tantra Tools y XMLs,XAMPP}` is read-only (verify with `eza -la`).

---

## Stop points / hand-offs

- After PR #1 merges → user runs `dotnet test` to confirm green, then orchestrator proceeds to PR #2.
- After PR #2 merges → same gate.
- After PR #3 merges → same gate.
- After PR #4 merges → orchestrator marks Phase 1 complete; `mem_session_summary` with Phase 1 deliverables.

---

## PR #1: Scaffolding + dump-header + HpkReader

**Conventional commit**: `feat(asset-pipeline): scaffold solution, add dump-header and HpkReader`
**Branch**: `feature/phase1-pr1-assetpipeline-scaffold`
**Base**: `main`
**LOC budget**: ~180 (new code + sln edits + `hpk.md`)
**Files**:
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/NirvanaOnline.AssetPipeline.csproj`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Program.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Cli/CommandDispatcher.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Cli/Usage.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Commands/DumpHeaderCommand.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Formats/HpkReader.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/tests/NirvanaOnline.AssetPipeline.Tests/NirvanaOnline.AssetPipeline.Tests.csproj`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/tests/NirvanaOnline.AssetPipeline.Tests/HpkReaderTests.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/tests/NirvanaOnline.AssetPipeline.Tests/DumpHeaderCommandTests.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/tests/Fixtures/MAINUI.hpk` (committed read-only)
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/reverse/format-specs/hpk.md`
- MOD `/Volumes/KINGSTON/Nueva carpeta/Source/NirvanaOnline.sln` (add 2 csprojs + nested folders)

### Sub-tasks

- [ ] 1.1 `cd "/Volumes/KINGSTON/Nueva carpeta/Source" && export COPYFILE_DISABLE=1 && mkdir -p src/NirvanaOnline.AssetPipeline/{Commands,Formats,Cli} tests/NirvanaOnline.AssetPipeline.Tests tests/Fixtures reverse/format-specs`.
- [ ] 1.2 `dotnet new console -n NirvanaOnline.AssetPipeline -o src/NirvanaOnline.AssetPipeline --framework net8.0`.
- [ ] 1.3 `dotnet new xunit -n NirvanaOnline.AssetPipeline.Tests -o tests/NirvanaOnline.AssetPipeline.Tests --framework net8.0`.
- [ ] 1.4 `dotnet sln NirvanaOnline.sln add src/NirvanaOnline.AssetPipeline/NirvanaOnline.AssetPipeline.csproj tests/NirvanaOnline.AssetPipeline.Tests/NirvanaOnline.AssetPipeline.Tests.csproj`.
- [ ] 1.5 Add `<ProjectReference Include="..\..\src\NirvanaOnline.AssetPipeline\NirvanaOnline.AssetPipeline.csproj" />` to the test csproj (mirror `learning/BinaryCodec.Tests` shape).
- [ ] 1.6 Implement `Cli/CommandDispatcher.cs`: hand-rolled `string[] args` parse, switch on `args[0]`; `--help` / bare `--` → `Usage.Print()`; unknown verb → stderr `usage:` line + `Environment.Exit(1)`.
- [ ] 1.7 Implement `Cli/Usage.cs`: static text listing every command with one-line description.
- [ ] 1.8 Implement `Commands/DumpHeaderCommand.cs`: validate path exists, read up to 64 bytes via `File.Read`, print hex+ASCII table to stdout, return `0` on success / non-zero on missing path with stderr message.
- [ ] 1.9 Implement `Formats/HpkReader.cs`: `public sealed record HpkEntry(string Name, long Offset, int Size)`; `Read(string path)` validates magic (LE u32), reads u32 entry count, walks 72-byte table records (32-byte name + 4-byte offset + 4-byte size + padding), exposes `IReadOnlyList<HpkEntry>`. Throws `InvalidDataException` on bad magic. Use `BinaryPrimitives` (mirror `learning/BinaryCodec/Player.cs`).
- [ ] 1.10 Wire `dump-header` into dispatcher. Defer `parse-hpk` verb to a later PR (not required by REQ-002/006; keep diff minimal).
- [ ] 1.11 Copy `MAINUI.hpk` from `/Volumes/KINGSTON/Nueva carpeta/Tantra Level Cliente/Resource/MAINUI.hpk` to `tests/Fixtures/MAINUI.hpk`; `chmod 444` the fixture.
- [ ] 1.12 Write `reverse/format-specs/hpk.md`: HPK magic, header bytes, 72-byte entry layout, offset math, cross-ref `Formats/HpkReader.cs:Read` line numbers.
- [ ] 1.13 Tests: `HpkReaderTests` (3 cases): `MAINUI_hpk_entry_count_matches_table_size_minus_header`, `Empty_hpk_returns_empty_list`, `Wrong_magic_throws_InvalidDataException`. `DumpHeaderCommandTests` (2 cases): `Missing_path_exits_nonzero`, `Short_file_prints_partial_bytes_exit_zero`.

### Acceptance criteria (spec)
- REQ-001 (dump-header: hex+ASCII, missing path, short file, exit 0).
- REQ-002 (HpkReader: MAINUI counts, empty, wrong-magic throw).
- REQ-006 (`dump-header` dispatch, `--help`, unknown command non-zero).
- REQ-007 (`hpk.md` exists with real byte offsets).
- REQ-008 (PR #1 sln diff minimal; no SQLite/image deps).
- NFR-001 / NFR-003 / NFR-004 / NFR-005.

### Verification
```bash
cd "/Volumes/KINGSTON/Nueva carpeta/Source"
dotnet build NirvanaOnline.sln
dotnet test tests/NirvanaOnline.AssetPipeline.Tests
dotnet run --project src/NirvanaOnline.AssetPipeline -- dump-header tests/Fixtures/MAINUI.hpk
dotnet run --project src/NirvanaOnline.AssetPipeline -- dump-header /no/such/file
dotnet run --project src/NirvanaOnline.AssetPipeline --
```

---

## PR #2: TpaReader + tantradll.dll strings dump + tpa.md + SQLite

**Conventional commit**: `feat(asset-pipeline): add TpaReader, ExtractTantradllSql tool, SQLite writer`
**Branch**: `feature/phase1-pr2-assetpipeline-tpa`
**Base**: `main` (after PR #1 merges)
**LOC budget**: ~380
**Risk**: highest — schema source is `tantradll.dll` strings only.
**Files**:
- MOD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/NirvanaOnline.AssetPipeline.csproj` (add `<PackageReference Include="Microsoft.Data.Sqlite" Version="8.0.4" />`)
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Formats/TpaReader.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Formats/TpaSqliteWriter.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Commands/ParseTpaCommand.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Commands/ExtractSqlCommand.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/tools/ExtractTantradllSql.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/tools/TpaSchemaEmitter.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/tests/NirvanaOnline.AssetPipeline.Tests/TpaReaderTests.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/tests/NirvanaOnline.AssetPipeline.Tests/TpaSqliteWriterTests.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/tests/Fixtures/TantraParam_sv.tpa` (committed read-only)
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/reverse/format-specs/tpa-schema.json` (generated by tool; committed after first run)
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/reverse/format-specs/tpa.md`

### Sub-tasks

- [ ] 2.1 Add `<PackageReference Include="Microsoft.Data.Sqlite" Version="8.0.4" />` to AssetPipeline csproj; `dotnet restore`.
- [ ] 2.2 Author `tools/ExtractTantradllSql.cs`: scan `/Volumes/KINGSTON/Nueva carpeta/Tantra Tools y XMLs/tantradll.dll` for ASCII runs ≥ 8 chars matching `CREATE TABLE` / `INSERT INTO`; emit `tpa-schema.json` to stdout (or to `--out <path>` if given).
- [ ] 2.3 Run `dotnet run --project src/NirvanaOnline.AssetPipeline -- extract-sql --out reverse/format-specs/tpa-schema.json` against the real `tantrad.dll`. Inspect output: expect `Item`, `Monster`, `NPC`, `Portal` `CREATE TABLE` blocks.
- [ ] 2.4 Design `TpaReader` API: `public sealed class TpaReader` with `Read(string path)` returning `TpaDatabase { Items, Monsters, Npcs, Portals }`. Use `Span<byte>` + `BinaryPrimitives` (mirror `learning/BinaryCodec/Player.cs`).
- [ ] 2.5 Implement `TpaReader`: detect TPA magic, walk per-table sections using offsets from `tpa-schema.json`, map columns to typed CLR records. Throw `InvalidDataException` on bad magic.
- [ ] 2.6 Design `TpaSqliteWriter` API: `Write(TpaDatabase db, string dbPath)` opens/creates DB via `Microsoft.Data.Sqlite`, ensures `items`/`monsters`/`npcs`/`portals` tables from schema, truncates-then-bulk-inserts.
- [ ] 2.7 Wire `parse-tpa <path> [--sqlite <db>]` in dispatcher: parse; if `--sqlite` given, write SQLite; otherwise emit JSON to stdout.
- [ ] 2.8 Wire `extract-sql [--out <path>]` in dispatcher.
- [ ] 2.9 Write `tpa.md`: TPA magic, per-table header layout, link to `tpa-schema.json`, cross-ref `Formats/TpaReader.cs` and `Formats/TpaSqliteWriter.cs` line numbers.
- [ ] 2.10 Tests: `TpaReaderTests` (3 cases): `real_TantraParam_sv_counts_match_schema_dump`, `in_memory_round_trip_bytes_equal_and_row_count_preserved`, `wrong_magic_throws_InvalidDataException`. `TpaSqliteWriterTests` (2 cases): `creates_four_nonempty_tables`, `first_Item_row_matches_schema_columns`.

### Acceptance criteria (spec)
- REQ-003 (TPA counts, SQLite 4 tables, first Item row matches, round-trip, `extract-sql` source-of-truth).
- REQ-006 (`parse-tpa --sqlite` dispatch).
- REQ-007 (`tpa.md` with real byte offsets + schema cross-ref).
- REQ-008 (only PR #2 adds SQLite).
- NFR-001..005.

### Verification
```bash
cd "/Volumes/KINGSTON/Nueva carpeta/Source"
dotnet build NirvanaOnline.sln
dotnet test
dotnet run --project src/NirvanaOnline.AssetPipeline -- extract-sql --out reverse/format-specs/tpa-schema.json
dotnet run --project src/NirvanaOnline.AssetPipeline -- parse-tpa tests/Fixtures/TantraParam_sv.tpa --sqlite /tmp/nirvana.db
sqlite3 /tmp/nirvana.db "SELECT COUNT(*) FROM items; SELECT COUNT(*) FROM monsters; SELECT COUNT(*) FROM npcs; SELECT COUNT(*) FROM portals;"
```

---

## PR #3: TmbReader + tmb.md

**Conventional commit**: `feat(asset-pipeline): add TmbReader for sub-mesh extraction`
**Branch**: `feature/phase1-pr3-assetpipeline-tmb`
**Base**: `main` (after PR #2 merges)
**LOC budget**: ~140
**Risk**: medium (large fixture file; format is simple).
**Files**:
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Formats/TmbReader.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Commands/ParseTmbCommand.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/tests/NirvanaOnline.AssetPipeline.Tests/TmbReaderTests.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/tests/Fixtures/PC_Asura_Basic.tmb` (committed read-only)
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/reverse/format-specs/tmb.md`

### Sub-tasks

- [ ] 3.1 Design `TmbReader` API: `public sealed record TmbSubMesh(string Name, int DeclaredSize, byte[] RawBlob)`; `Read(string path)` returns `IReadOnlyList<TmbSubMesh>`. NO geometry interpretation.
- [ ] 3.2 Implement `TmbReader`: detect TMB magic, walk directory entries (name + declared size + offset), slice raw blob of declared size per sub-mesh using `BinaryPrimitives` (mirror `learning/BinaryCodec/Player.cs`).
- [ ] 3.3 Wire `parse-tmb <path>` in dispatcher: writes JSON manifest `{name, declaredSize, blobBase64}` to stdout (or `--out <file>`).
- [ ] 3.4 Write `tmb.md`: magic, header layout, sub-mesh directory entry format, offset math, cross-ref `Formats/TmbReader.cs` line numbers. Document that vertex/normal/UV interpretation is Phase 3 (Unity importer).
- [ ] 3.5 Tests: `TmbReaderTests` (2 cases): `first_submesh_of_PC_Asura_Basic_named_TypeA_Rboots_L1`, `every_submesh_raw_blob_length_equals_declared_size`.

### Acceptance criteria (spec)
- REQ-004 (TMB first sub-mesh name, blob length equals declared size, no interpretation).
- REQ-006 (`parse-tmb` dispatch).
- REQ-007 (`tmb.md` with real byte offsets).
- NFR-001..005.

### Verification
```bash
cd "/Volumes/KINGSTON/Nueva carpeta/Source"
dotnet build NirvanaOnline.sln
dotnet test
dotnet run --project src/NirvanaOnline.AssetPipeline -- parse-tmb tests/Fixtures/PC_Asura_Basic.tmb | head -c 400
```

---

## PR #4: TccReader (Jina1st MVP) + tcc.md + PNG heightmap + docs

**Conventional commit**: `feat(asset-pipeline): add TccReader with PNG heightmap and format docs`
**Branch**: `feature/phase1-pr4-assetpipeline-tcc`
**Base**: `main` (after PR #3 merges)
**LOC budget**: ~350
**Risk**: medium-high (image lib + map format is least documented; Jina1st MVP scope keeps it bounded).
**Files**:
- MOD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/NirvanaOnline.AssetPipeline.csproj` (add `<PackageReference Include="SixLabors.ImageSharp" Version="3.1.5" />`)
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Formats/TccReader.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Formats/TccVisualizer.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/src/NirvanaOnline.AssetPipeline/Commands/ParseTccCommand.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/tests/NirvanaOnline.AssetPipeline.Tests/TccReaderTests.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/tests/NirvanaOnline.AssetPipeline.Tests/TccVisualizerTests.cs`
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/tests/Fixtures/MAP_Jina1st.tcc` (committed read-only)
- ADD `/Volumes/KINGSTON/Nueva carpeta/Source/reverse/format-specs/tcc.md`
- MOD `/Volumes/KINGSTON/Nueva carpeta/Source/docs/00-getting-started.md` (AssetPipeline subsection)
- MOD `/Volumes/KINGSTON/Nueva carpeta/Source/reverse/analysis-notes.md` (asset-format section)

### Sub-tasks

- [ ] 4.1 Add `<PackageReference Include="SixLabors.ImageSharp" Version="3.1.5" />` to AssetPipeline csproj; `dotnet restore`.
- [ ] 4.2 Design `TccReader` API: `public sealed record TccHeader(string Magic, string Signature, string Date)`; `public sealed record TccTileData(byte[] Raw)`; `Read(string path)` returns `(TccHeader, TccTileData)`.
- [ ] 4.3 Implement `TccReader`: read magic `"1.3\0"`, signature `"TANTRA_MAP\0"`, ASCII date string, raw tile data block. Validate constants from spec (REQ-005).
- [ ] 4.4 Cross-ref siblings: scan Jina1st folder for `.tme` (water) and `.tmd` (rigid bodies); record metadata only, document ASCII layout in `tcc.md`.
- [ ] 4.5 Design `TccVisualizer` API: `Render(TccTileData data, string pngPath)` decodes tile heights from raw bytes into a 2D array, emits grayscale PNG via `ImageSharp.Image<L8>`.
- [ ] 4.6 Wire `parse-tcc <path> --out <dir>` in dispatcher: writes `<dir>/tile_data.json` (header + base64 raw blob) AND `<dir>/terrain_heightmap.png`.
- [ ] 4.7 Write `tcc.md`: magic, header offsets, tile data block size math, cross-ref `Formats/TccReader.cs` and `Formats/TccVisualizer.cs` line numbers. Document `.tme`/`.tmd` ASCII layout as "context only".
- [ ] 4.8 Update `docs/00-getting-started.md`: AssetPipeline subsection listing the four commands with sample invocations.
- [ ] 4.9 Update `reverse/analysis-notes.md`: asset-format section pointing at the four `format-specs/*.md` files.
- [ ] 4.10 Tests: `TccReaderTests` (2 cases): `Jina1st_header_constants_match_expected`, `tile_data_json_contains_header_and_raw_blob_base64`. `TccVisualizerTests` (1 case): `renders_valid_nonempty_png_loadable_by_ImageSharp_Image_L8`.

### Acceptance criteria (spec)
- REQ-005 (TCC magic/signature/date, `tile_data.json`, valid openable PNG, `.tme`/`.tmd` cross-ref).
- REQ-006 (`parse-tcc` dispatch).
- REQ-007 (`tcc.md` with real byte offsets).
- REQ-008 (only PR #4 adds image package).
- NFR-001..005.

### Verification
```bash
cd "/Volumes/KINGSTON/Nueva carpeta/Source"
dotnet build NirvanaOnline.sln
dotnet test
mkdir -p /tmp/jina1st-out
dotnet run --project src/NirvanaOnline.AssetPipeline -- parse-tcc tests/Fixtures/MAP_Jina1st.tcc --out /tmp/jina1st-out
file /tmp/jina1st-out/terrain_heightmap.png
open /tmp/jina1st-out/terrain_heightmap.png
cat /tmp/jina1st-out/tile_data.json | head -c 400
```

---

## Per-PR risk notes

- **PR #1**: lowest risk; scaffolding + one reader; magic + count-only.
- **PR #2**: highest risk; schema source is `tantradll.dll` strings only; brittle across Kore client revisions.
- **PR #3**: medium risk; format is simple, no new deps; main risk is committing a large `.tmb` fixture (verify size budget).
- **PR #4**: medium-high risk; image lib adds native dep, map format is least documented; Jina1st MVP scope keeps it bounded.