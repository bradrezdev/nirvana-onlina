# Phase 1: Easy-Format RE Asset Pipeline

> SDD change `phase1-asset-re` for project `NirvanaOnline`.
> Persistence: hybrid (markdown + engram `sdd/phase1-asset-re/proposal`).

## 1. Title

**Phase 1: Easy-Format RE Asset Pipeline** — reimplement Tantra Online's four easy (non-encrypted) asset formats into a modern .NET 8 CLI that can extract, inspect, and document them. Foundation for Phase 3 (Unity importers) and Phase 5 (server data flow).

## 2. Intent

This change ships a C# .NET 8 console tool (`NirvanaOnline.AssetPipeline`) that understands four Tantra asset formats already known to be non-encrypted (`.hpk`, `.tpa`, `.tmb`, `.tcc`) plus a generic `dump-header` reverse helper. Today the only way to inspect those formats is opening the original binary in a hex editor; we need a structured reader so every later phase (Unity importers in Phase 3, server data seeding in Phase 5) can read these files without re-discovering the layout. Success means: a single `dotnet run -- <command>` produces human-readable output for any real Tantra file, all four readers have round-trip xUnit tests, and the format knowledge lives in `reverse/format-specs/*.md` instead of being scattered across binary RE sessions.

## 3. Scope — In

- New project `src/NirvanaOnline.AssetPipeline/NirvanaOnline.AssetPipeline.csproj` (.NET 8 console, added to `NirvanaOnline.sln`).
- New test project `tests/NirvanaOnline.AssetPipeline.Tests/` (xUnit 2.5.3 + coverlet 6.0.0, mirroring `learning/BinaryCodec.Tests/`).
- Four format readers in `Formats/`: `HpkReader`, `TpaReader`, `TmbReader`, `TccReader` (read-only `Stream`/`Span<byte>` API).
- One utility command `dump-header <path>` that prints first 64 bytes as hex + ASCII (the workhorse of RE validation).
- Four format-spec markdowns under `reverse/format-specs/`: `hpk.md`, `tpa.md`, `tmb.md`, `tcc.md`.
- CLI surface using hand-rolled `string[] args` parsing (no `System.CommandLine`, no new top-level package deps).
- One end-to-end sample run per format against real Tantra binaries (read-only inputs).

## 4. Scope — Out

- **Ghidra decompile of Tantra.exe / TantraH.exe / HT3DHeaven.dll** — Phase 2.
- **Geometry interpretation of `.tmb` payloads** (raw bytes only, sub-mesh names list) — Phase 3.
- **Encrypted formats `.tmx` and `.pt-file`** — Phase 3 (Ghidra-dependent).
- **Unity ScriptedImporters** — Phase 3.
- **Server changes** — Phase 5.
- **`README.md` phase table rewrite** — tiny follow-up PR after Phase 1 ships; keeps this PR scoped.
- **Coverage of all 232 `.hpk` entries** — only `MAINUI.hpk` in sample fixtures; CLI must work on any but tests focus on MAINUI.

## 5. Approach — 4 Chained PRs (each ≤ 400 LOC review budget)

| PR | Conventional commit title | Files added / modified | Acceptance criteria | Why this order |
|---|---|---|---|---|
| **#1** | `feat(assetpipeline): scaffold project + dump-header + HpkReader + hpk.md` | `src/NirvanaOnline.AssetPipeline/Program.cs`, `Formats/HpkReader.cs`, `Commands/DumpHeaderCommand.cs`, `tests/NirvanaOnline.AssetPipeline.Tests/HpkReaderTests.cs`, `reverse/format-specs/hpk.md`, `NirvanaOnline.sln`, `.gitignore` (if needed) | `dotnet build NirvanaOnline.sln` clean; `HpkReader_RoundTrip` and `DumpHeader_KnownFile` tests pass; `dump-header resource/UI/MAINUI.hpk` prints readable output; CLI uses hand-rolled parser. | Lowest risk format; proves scaffolding works end-to-end before any complex format lands. `dump-header` validates every later reader's assumptions. |
| **#2** | `feat(assetpipeline): parse-tpa + tantradll strings dump + tpa.md + SQLite output` | `Formats/TpaReader.cs`, generated records (`ItemRecord`, `NpcRecord`, `MonsterRecord`, `PortalRecord`), `tools/ExtractTantradllSql.cs` (or static dump), `Data/TpaSqliteWriter.cs` (uses `Microsoft.Data.Sqlite`), `reverse/format-specs/tpa.md`, tests `TpaReaderTests.cs` (row counts, schema field parse, SQLite round-trip), one updated `Program.cs` command dispatch. | `parse-tpa Server/TantraParam_sv.tpa --sqlite nirvana.db` creates a SQLite with tables `items`, `monsters`, `npcs`, `portals`; row counts match expected per the extracted DLL schema; first 5 rows agree with the schema field types; round-trip test on a packed-then-unpacked subset passes. | Highest-risk reader (schema lives only in `tantradll.dll`), but isolated to one PR so a Ghidra-shaped surprise cannot block later PRs. SQLite output means the data is immediately useful (Phase 4 server can already query it). |
| **#3** | `feat(assetpipeline): parse-tmb + tmb.md` | `Formats/TmbReader.cs`, `reverse/format-specs/tmb.md`, tests `TmbReaderTests.cs`. | First sub-mesh name of `PC_Asura_Basic.tmb` equals `TypeA_Rboots_L1` (matches observation #1068); reader emits per-sub-mesh `{name, offset, size, rawBlob}` without interpreting geometry; round-trip on the raw blob passes. | Lightest RE work after PR #1; no schema dependency. Locks the raw-bytes-only contract for Phase 3 Unity importer. |
| **#4** | `feat(assetpipeline): parse-tcc MVP (Jina1st) + tcc.md + docs update` | `Formats/TccReader.cs`, `Formats/TccVisualizer.cs` (PNG heightmap emission via `SixLabors.ImageSharp` or `System.Drawing.Common`), `reverse/format-specs/tcc.md`, tests `TccReaderTests.cs`, `docs/00-getting-started.md` (one new "AssetPipeline" subsection), `reverse/analysis-notes.md` (small asset-format section). | `parse-tcc resource/map/Jina1st/MAP_Jina1st.tcc` emits `tile_data.json` (header metadata + raw tile data) AND `terrain_heightmap.png` (visualized heightmap, openable in Preview); header parses `1.3\0` + `TANTRA_MAP\0` + date `X2004.04.27 00:44:03`. | Closes Phase 1 with a working CLI on all four formats; PNG emission gives a quick "is this map sane?" visual check before Phase 3 Unity importer. Docs update is the natural PR boundary. |

Each PR auto-merges to `main` before the next starts. Branch chain: PR #1 → `main`, PR #2 → `main` (must show clean diff vs main), etc. — confirmed per `skills/_shared/sdd-phase-common.md §E`.

## 6. Constraints

- **Hardware**: M4 + 16 GB unified RAM target. Phase 1 needs none of Ghidra / Unity; only `dotnet` + a text editor. Other heavy tools (Ghidra, Unity) are mutually exclusive and do not run during Phase 1.
- **External drive hygiene**: `export COPYFILE_DISABLE=1` is mandatory before every `dotnet new` / `dotnet build` / `git` invocation on this USB drive. Otherwise macOS emits `._*.cs` shadow files that break `dotnet` MSBuild step.
- **Read-only on originals**: Original Tantra files under `/Volumes/KINGSTON/Nueva carpeta/{Tantra Level Cliente,Server,Tantra Tools y XMLs}` are never written to by the CLI or tests. Outputs go to `_out/` and `tests/.../Fixtures/_out/` only.
- **C# in English**: identifiers, comments, UI strings all English; user-facing docs may be bilingual.
- **xUnit 2.5.3 + coverlet 6.0.0** (`Microsoft.NET.Test.Sdk 17.8.0`) — same stack as `learning/BinaryCodec.Tests/`. Pattern exemplar: `learning/BinaryCodec/Player.cs` + `PlayerCodec.cs` for `Span<byte>` round-trip discipline.
- **No new top-level dependencies.** `System.IO`, `System.Buffers`, `System.Collections.Generic`, `System.Text.Json` (in-box, no package) only. Hand-rolled `string[] args` parser per locked user decision.
- **Nullable + ImplicitUsings enabled** in every csproj (matches existing pattern from observation #1067).
- **`.sln` is pinned**: every new csproj added in PR #1; later PRs modify only `Program.cs` / `Formats/` / tests.

## 7. Risks

| Risk | Likelihood | Mitigation |
|---|---|---|
| `tantradll.dll` strings may truncate or be hidden in Unicode — TpaReader field list derives from a partial schema extract. | Med | PR #2 includes a `tools/ExtractTantradllSql.cs` step that emits the full `strings`-style dump before TpaReader is locked. Reader uses `try/catch` for unknown columns and surfaces them rather than guessing. |
| `.hpk` / `.tmb` layout assumptions from observation #1068 (e.g. header bytes, count field location) may be wrong. | Med | PR #1 ships `dump-header` first. The first action of every reader's test is `dump-header <sample>` to confirm the magic bytes match the reader's open logic. |
| macOS resource-fork shadows (`.DS_Store`, `._*`) break `dotnet new` or MSBuild. | Med | `COPYFILE_DISABLE=1` documented in `00-getting-started.md` and enforced in commit hooks (PR #1 adds a sanity-check script). |
| M4 16 GB may swap if Ghidra is left running when Unity opens in later phases. | Low for Phase 1 | Phase 1 has zero Ghidra/Unity dependency; only `dotnet` + editor (~0.5 GB). Phase 2/3 must sequence Ghidra → close → Unity per observation #1067 rules. |
| `csproj` reference changes (e.g. swapping relative path to `..\..\src\..\..\Protocol\`) can break the build. | Low | All csproj edits made in PR #1; later PRs do not touch csproj. `sln` is the source of truth. CI not configured in Phase 1; manual `dotnet build NirvanaOnline.sln` per PR. |

## 8. Test plan

- **Per-reader round-trip tests** using `Span<byte>` pattern from `learning/BinaryCodec.Tests/PlayerCodecTests.cs`:
  - `HpkReader_RoundTrip_PreservesBytes`
  - `HpkReader_UnpackedFiles_AreReReadable`
  - `TpaReader_Count_MatchesKnownFixture`
  - `TpaReader_FirstRow_SchemaFieldsParseable`
  - `TmbReader_FirstSubMeshName_MatchesKnownFixture` ("TypeA_Rboots_L1")
  - `TmbReader_RawGeometryBlob_RoundTrips`
  - `TccReader_Header_ParsesMagicAndDate` ("1.3\0", "TANTRA_MAP\0", "X2004.04.27 00:44:03")
- **`dump-header` tests** against one sample per format; asserts a deterministic substring (e.g. first four bytes of MAINUI.hpk as hex).
- **CLI smoke test** in each PR — a `dotnet run -- <command> <sample>` invocation, asserted via stdout.
- **No CI configured in Phase 1.** Manual `dotnet build NirvanaOnline.sln` + `dotnet test` per PR.
- **Property-style test for HPK** (`[Theory]` with two .hpk samples) to validate the per-entry-header layout invariant.

## 9. Resolved questions (user-locked, 2026-10-09)

1. **TpaReader output**: **SQLite** (`nirvana.db` with tables `items`, `monsters`, `npcs`, `portals`). Adds `Microsoft.Data.Sqlite` dependency in PR #2. The same SQLite is what the server will use (Phase 4), so this is the foundation.
2. **TccReader output**: **PNG heightmap + JSON metadata + raw tile data**. PNG gives a quick visual check ("is this map sane?") before Phase 3 Unity importer. Requires `SixLabors.ImageSharp` or `System.Drawing.Common` in PR #4.
3. **Docs split**: **PR #4 includes the docs update**. `docs/00-getting-started.md` gets a new "AssetPipeline" subsection and `reverse/analysis-notes.md` gets a small asset-format section pointing at `format-specs/`.

## 10. Estimated effort

4–6 weeks per plan (observation #1066 Phase 1 budget). Per-PR breakdown above maps to roughly 1–1.5 weeks each:

- PR #1 — scaffolding + dump-header + HpkReader: 3–5 days.
- PR #2 — TpaReader + `tantradll.dll` schema extract (highest risk): 1.5–2 weeks.
- PR #3 — TmbReader (raw only): 3–5 days.
- PR #4 — TccReader MVP (Jina1st only) + docs: 1–1.5 weeks.

## 11. Acceptance criteria — Phase 1 done

- [ ] All 4 chained PRs merged to `main`, each ≤ 400 LOC changed.
- [ ] `dotnet build NirvanaOnline.sln` exits 0 from a clean tree.
- [ ] `dotnet test` passes for all four readers + `dump-header` (target: ≥ 10 tests, all green).
- [ ] CLI runs all four commands end-to-end on real Tantra files (`MAINUI.hpk`, `TantraParam_sv.tpa`, `PC_Asura_Basic.tmb`, `MAP_Jina1st.tcc`) producing readable output.
- [ ] `parse-tpa` produces a SQLite `nirvana.db` with non-empty `items`, `monsters`, `npcs`, `portals` tables.
- [ ] `parse-tcc` produces `tile_data.json` + `terrain_heightmap.png` (PNG openable in Preview).
- [ ] `reverse/format-specs/{hpk,tpa,tmb,tcc}.md` exist and reference real byte offsets / field names from the C# readers.
- [ ] `docs/00-getting-started.md` has an "AssetPipeline" subsection, and `reverse/analysis-notes.md` has an "Asset formats" section pointing at `format-specs/`.
- [ ] `README.md` phase table rewrite deferred to a separate follow-up PR (tracked; not in this change).
- [ ] Original Tantra binaries unchanged (read-only invariant verified by `eza -la` before/after each PR).
