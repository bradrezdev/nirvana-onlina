# Phase 1: Easy-Format RE Asset Pipeline — Delta Spec

**Status**: APPROVED (proposal accepted 2026-10-09, 3 decisions locked).
**Change**: `phase1-asset-re`
**Project**: NirvanaOnline (`/Volumes/KINGSTON/Nueva carpeta/Source/`)
**Stack**: C# .NET 8, xUnit 2.5.3, hand-rolled CLI dispatch, .sln structure from Phase 0.

---

## 1. Context Recap

Phase 1 implements the `NirvanaOnline.AssetPipeline` CLI: four format readers (HpkReader, TpaReader, TmbReader, TccReader) plus a `dump-header` RE aid, gated by a hand-rolled command dispatcher. Scope is the four UNENCRYPTED Tantra formats only (`.hpk`, `.tpa`, `.tmb`, `.tcc`). The work lands across four chained PRs (each ≤ 400 LOC): PR #1 scaffolding + dump-header + HpkReader + `hpk.md`; PR #2 TpaReader + tantradll.dll strings dump + `tpa.md` + SQLite; PR #3 TmbReader + `tmb.md`; PR #4 TccReader (Jina1st MVP) + `tcc.md` + docs. Constraints: dev host is macOS M4 with 16 GB RAM (no Ghidra or Unity opened concurrently, no full map-batch builds), tests must round-trip on real binaries, no engine rewrite, original Tantra files are read-only invariants. New top-level dependencies are limited to `Microsoft.Data.Sqlite` (PR #2) and one image library (PR #4).

## 2. Delta Requirements

### REQ-001: `dump-header` command
- **Scenario: prints first 64 bytes as hex+ASCII for any file path** — GIVEN a path to any existing file, WHEN the user invokes `dump-header <path>`, THEN the tool emits a hex+ASCII dump of the first 64 bytes to stdout, AND returns exit code 0.
- **Scenario: handles non-existent path** — GIVEN a path that does not exist, WHEN the user invokes `dump-header <missing>`, THEN stderr carries a clear "file not found" message AND the process exits with a non-zero code.
- **Scenario: handles files smaller than 64 bytes** — GIVEN a file shorter than 64 bytes, WHEN the command runs, THEN it prints whatever bytes are available without throwing AND still returns exit code 0.
- **Scenario: returns exit 0 on success** — GIVEN any readable file, WHEN the command completes, THEN the exit code is 0.

### REQ-002: HpkReader
- **Scenario: reads `MAINUI.hpk` and produces the expected entry list** — GIVEN the sample `MAINUI.hpk`, WHEN HpkReader parses it, THEN the result SHALL list every entry with `{name, offset, size}` and the entry-count equals the on-disk table size minus header.
- **Scenario: round-trip on a 1-entry HPK** — GIVEN an in-memory HPK containing exactly one payload, WHEN the writer encodes and HpkReader decodes, THEN the decoded payload bytes equal the original bytes byte-for-byte.
- **Scenario: handles empty HPK (count = 0)** — GIVEN an HPK with zero entries, WHEN HpkReader parses, THEN it returns an empty list without throwing AND exit code is 0.
- **Scenario: rejects file with wrong magic** — GIVEN a file whose first 4 bytes (little-endian u32) do NOT equal the expected HPK magic, WHEN HpkReader parses, THEN it throws `InvalidDataException` citing the magic mismatch.

### REQ-003: TpaReader + SQLite output
- **Scenario: parses `TantraParam_sv.tpa` with observed counts** — GIVEN the TantraParam server TPA, WHEN TpaReader parses, THEN it SHALL emit N items, M monsters, K npcs, J portals — the counts SHALL be extracted as literals from `tools/ExtractTantradllSql.cs` output and recorded in `reverse/format-specs/tpa.md`.
- **Scenario: SQLite output creates 4 non-empty tables** — GIVEN `parse-tpa <path> --sqlite nirvana.db`, WHEN the command runs, THEN `nirvana.db` opens and SHALL contain tables `items`, `monsters`, `npcs`, `portals` each with at least one row.
- **Scenario: first Item row matches tantradll.dll schema** — GIVEN the parsed TPA, WHEN the first Item is read, THEN its fields SHALL match the column list extracted from `tantradll.dll`'s `CREATE TABLE Item` (must include `ID`, `chi_szName`, `dwServerID`, etc., as enumerated by the schema dump).
- **Scenario: round-trip on small TPA sample** — GIVEN an in-memory TPA (single table, few rows), WHEN encoded and decoded, THEN bytes equal AND the row count is preserved.
- **Scenario: `tools/ExtractTantradllSql.cs` emits full CREATE TABLEs to stdout** — GIVEN `dotnet run --project src/NirvanaOnline.AssetPipeline -- extract-sql`, WHEN invoked, THEN stdout SHALL contain every `CREATE TABLE` and `INSERT INTO` template recovered from `tantradll.dll`, AND this dump is the source of truth that gates TpaReader field generation.

### REQ-004: TmbReader
- **Scenario: first sub-mesh of `PC_Asura_Basic.tmb`** — GIVEN the sample, WHEN TmbReader parses, THEN the first sub-mesh `name` SHALL equal `"TypeA_Rboots_L1"`.
- **Scenario: per-sub-mesh blob equals declared size** — GIVEN any sub-mesh, WHEN read, THEN `rawBlob.Length == size` from the directory entry.
- **Scenario: does NOT interpret geometry bytes** — TmbReader SHALL return raw bytes only; vertex/normal/UV decoding is out of scope (Phase 3 / Unity importer).

### REQ-005: TccReader (Jina1st MVP)
- **Scenario: parses `MAP_Jina1st.tcc` header** — GIVEN the sample, WHEN parsed, THEN the header SHALL expose `magic == "1.3\0"`, `signature == "TANTRA_MAP\0"`, `date == "X2004.04.27 00:44:03"`.
- **Scenario: emits `tile_data.json`** — GIVEN `parse-tcc <path> --out <dir>`, WHEN run, THEN `<dir>/tile_data.json` SHALL contain header metadata AND the raw tile data block (base64 or hex encoded).
- **Scenario: emits a valid PNG heightmap** — GIVEN the same invocation, WHEN run, THEN `<dir>/terrain_heightmap.png` SHALL exist and SHALL be a valid non-empty PNG file openable in Preview.
- **Scenario: cross-references `.tme` (water) and `.tmd` (rigid bodies)** — WHEN the Jina1st folder is scanned, THEN TccReader SHALL also read `.tme` and `.tmd` siblings for context only; their ASCII layout is documented in `tcc.md` but NOT the focus of Phase 1.

### REQ-006: CLI dispatch
- **Scenario: `dump-header` dispatch** — GIVEN `dotnet run --project src/NirvanaOnline.AssetPipeline -- dump-header <path>`, WHEN invoked, THEN the command runs and exits 0 on success.
- **Scenario: `parse-tpa --sqlite` dispatch** — GIVEN `dotnet run --project src/NirvanaOnline.AssetPipeline -- parse-tpa <path> --sqlite <db>`, WHEN invoked, THEN the SQLite sink fires.
- **Scenario: `parse-tmb` dispatch** — GIVEN `dotnet run --project src/NirvanaOnline.AssetPipeline -- parse-tmb <path>`, WHEN invoked, THEN the JSON + raw blob output is written.
- **Scenario: `parse-tcc` dispatch** — GIVEN `dotnet run --project src/NirvanaOnline.AssetPipeline -- parse-tcc <path>`, WHEN invoked, THEN the JSON + PNG outputs are written.
- **Scenario: `--help` (or bare `--`) prints usage** — GIVEN either flag, WHEN invoked, THEN stdout SHALL carry a usage block listing every command with one-line description.
- **Scenario: unknown command exits non-zero with usage hint** — GIVEN an unrecognized verb, WHEN invoked, THEN exit code SHALL be non-zero AND stderr SHALL include a "usage:" line.

### REQ-007: Format specs
- **Scenario: `reverse/format-specs/hpk.md` exists and references real byte offsets** — GIVEN PR #1 ships, WHEN the file is opened, THEN it SHALL record the HPK magic, entry size (72 bytes from observation), and the offset math used by HpkReader.
- **Scenario: `tpa.md`, `tmb.md`, `tcc.md` exist and reflect their readers** — GIVEN each ships in its PR, WHEN opened, THEN each SHALL document the magic, header layout, and cross-references to its reader source file with line numbers.

### REQ-008: PR cadence invariants
- **Scenario: PR #1 sln diff is minimal** — GIVEN PR #1, WHEN the diff is reviewed, THEN it SHALL contain only `NirvanaOnline.sln` (with the two added csprojs) plus files under `src/NirvanaOnline.AssetPipeline/`, `tests/NirvanaOnline.AssetPipeline.Tests/`, and `reverse/format-specs/hpk.md`.
- **Scenario: only PR #2 adds `Microsoft.Data.Sqlite`** — GIVEN PR history, WHEN reviewed, THEN no other PR SHALL add or bump the SQLite package reference.
- **Scenario: only PR #4 adds an image package** — GIVEN PR history, WHEN reviewed, THEN no other PR SHALL add or bump an image package reference.

## 3. Non-Functional Requirements

- **NFR-001**: Each PR SHALL produce `dotnet build NirvanaOnline.sln` with zero compiler warnings.
- **NFR-002**: The total xUnit count across all four PRs SHALL be ≥ 10, ALL green per PR (`dotnet test` exit code 0).
- **NFR-003**: Each PR SHALL change ≤ 400 LOC (excluding generated code, test fixtures, and committed sample binaries).
- **NFR-004**: Original Tantra files under `/Volumes/KINGSTON/Nueva carpeta/{Server,Tantra Level Cliente,Tantra Tools y XMLs,XAMPP}` SHALL remain read-only; PR authors MUST `eza -la` the touched path before/after and confirm timestamps are unchanged.
- **NFR-005**: Phase 1 SHALL NOT open Ghidra, Unity Editor, or the Tantra.exe Windows host during dev; `reverse/ghidra-db/` and `unity/` directories SHALL remain empty/touched-by-recipe-only.

## 4. Out of Scope (recap)

Ghidra / Tantra.exe / HT3DHeaven.dll decompile (Phase 2); `.tmx` decryption (Phase 3); `.pt-file` crypto (Phase 3); Unity ScriptedImporters (Phase 3+4); server implementation (Phase 5); geometry interpretation of `.tmb` (Phase 3); terrain heightmap AUTO-generation pipeline (the PNG emission IS in scope, but turning those heightmaps into `UnityEngine.TerrainData` is NOT); `README.md` phase-table rewrite (separate small follow-up PR).

## 5. Acceptance Criteria for Spec Sign-Off

The user (Bradrez) approves this spec document. After approval, `sdd-design` is likely skipped (no UI, no architectural fork in Phase 1), then `sdd-tasks` decomposes the spec into the four chained PRs defined in the proposal.

## 6. Open Questions for `sdd-tasks` (deferrable, defaults proposed)

1. **PR #2 tantradll.dll schema extraction strategy** — option A: runtime tool (`tools/ExtractTantradllSql.cs`) emits `reverse/format-specs/tpa-schema.json` at dev time and TpaReader consumes the JSON; option B: source generator reading the DLL at compile time. **Default**: option A (runtime tool + JSON consumer) — keeps the csproj simple, makes schema diffs reviewable.
2. **PR #4 image library** — option A: `SixLabors.ImageSharp` (cross-platform, MIT, no native deps); option B: `System.Drawing.Common` (Windows-leaning, deprecated on non-Windows in .NET 8). **Default**: `SixLabors.ImageSharp`.
3. **PR cadence routing** — option A: stack PR #2 on top of PR #1 (sequenced PRs); option B: cherry-pick onto independent branches and rebase to `main` after each merges. **Default**: option A (chain) — keeps review scope tight and respects the 400-LOC cap.
