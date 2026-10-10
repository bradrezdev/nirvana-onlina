# Tcc (.tcc) — Tantra map data pack (heightmap + geometry)

> **What this doc covers:** the header layout of the .tcc file and the
> observed byte structure of the data area.
>
> **What this doc does NOT cover:** the actual mesh/heightmap encoding
> inside the data area. Decoding that requires Ghidra RE of `Tantra.exe`
> and `HT3DHeaven.dll` (Phase 3 work, 4-6 weeks estimated).

---

## File overview

**Path on disk:** `Tantra Level Cliente/resource/map/<MapName>/MAP_<MapName>.tcc`
(per-zone heightmap + geometry pack) and the server-side consolidated
`Tantra Tools y XMLs/MapData.tcm` (all 31 zones).

**Observed sizes (all maps identical in Patch 0.9.9):**

| File | Size | Notes |
|---|---:|---|
| `*.tcc` | 8,388,674 | per-zone heightmap + geometry |
| `*.thm` | 4,215,140 | per-zone header table |
| `*.tml` | varies (1.5 MB) | per-zone lookup table |
| `*.tmd` | 5,249 / 30,664 | rigid-body definitions (ASCII) |
| `*.tme` | 29 / 376 | water config (ASCII) |
| `*.tms` | 19 | version marker (ASCII) |
| `MapData.tcm` | 22,020,172 | all 31 zones consolidated |

**Key observation:** all per-zone `.tcc` and `.thm` files have identical
sizes across maps — they are base templates; the unique map data is in
the `.tml`/`.tmd`/`.tme` files.

---

## Header layout (observed, partial)

```
Offset  Size  Field          Notes
------  ----  -------------  -----------------------------------------
0x00    4     version        ASCII NUL-terminated: "1.3\0"            (5 bytes used)
0x04    20    buildTimestamp ASCII NUL-terminated: "X2004.04.27 00:44:03\0" + padding
0x1D    10    magic          ASCII NUL-terminated: "TANTRA_MAP\0"
0x27    19    unknown        zeroes on Jina1st; possibly reserved/padding
0x3A    4     flags          int16 pair (0x0002, 0x0004) observed on Jina1st
0x3E    2     flags2         0x0004 on Jina1st
0x40    ...   data           mesh+heightmap data (see below)
```

The 64-byte header is followed by `dataLength` bytes of opaque mesh and
heightmap data. Total file size = 64 + dataLength.

### Sample: `MAP_Jina1st.tcc` first 64 bytes (hex)

```
00000000: 31 2e 33 00 58 32 30 30  1.3.X200
00000008: 34 2e 30 34 2e 32 37 20  4.04.27 
00000010: 30 30 3a 34 34 3a 30 33  00:44:03
00000018: 00 00 00 00 54 41 4e 54  ....TANT
00000020: 52 41 5f 4d 41 50 00 00  RA_MAP..
00000028: 00 00 00 00 00 00 00 00  ........
00000030: 00 00 00 00 00 00 00 00  ........
00000038: 00 00 00 00 02 00 04 00  ........
```

### Sample: `MapData.tcm` first 64 bytes (hex)

```
00000000: 31 2e 33 00 37 32 30 30  1.3.7200
00000008: 37 2e 30 36 2e 32 39 20  7.06.29 
00000010: 30 37 3a 30 38 3a 35 36  07:08:56
00000018: 00 00 00 00 54 41 4e 54  ....TANT
00000020: 52 41 5f 4d 41 50 00 00  RA_MAP..
00000028: 00 00 00 00 00 00 00 00  ........
00000030: 00 00 00 00 00 00 00 00  ........
00000038: 00 00 00 00 02 00 04 00  ........
```

The header layout is identical; only the build timestamp differs (per-zone
files were 2004.04.27, the consolidated was 2007.06.29).

---

## Data area (observed, NOT decoded)

The data area is **8,388,610 bytes** for `MAP_Jina1st.tcc` (8,388,674 - 64).
The first few 8-byte records are sparse pairs:

```
0x40: 10 00 00 00 00 00 00 00   index=0x10,  value=0.0
0x48: 10 00 01 00 00 00 00 00   index=0x10010 (?), value=0.0
0x50: 10 00 02 00 00 00 00 00
0x58: 10 00 03 00 00 00 00 00
0x60: 10 00 04 00 00 00 00 00
0x68: 10 00 05 00 00 00 00 00
0x70: 10 00 06 00 00 00 00 00
0x78: 10 00 07 00 00 00 00 00
...
```

Hypothesis: the data area is a sparse grid of (u32 gridIndex, f32 height)
pairs. The grid dimensions and stride are not documented; without Ghidra RE
of the loader we cannot turn this into a real heightmap. The Phase 3
contributor should:

1. Decompile `Tantra.exe` / `HT3DHeaven.dll` and find the function that
   reads `.tcc` (search for string literals like "TANTRA_MAP" in Hopper).
2. Document the exact layout: per-record size, the meaning of `gridIndex`,
   whether the rest of the data is a vertex/index buffer or something
   else.
3. Update this doc with the new findings.

---

## CLI surface

### `parse-tcc <path> [--out <dir>] [--preview-bytes N]`

Reads the 64-byte header, prints version / magic / build timestamp /
data-area length. If `--out` is given, also writes:

- `tile_data.json` — header metadata + a note that the PNG is a preview
  (not a real heightmap render).
- `terrain_preview.png` — a square greyscale PNG of the first
  `--preview-bytes` bytes of the data area (default 65,536). Each byte
  becomes one greyscale pixel; the image is `ceil(sqrt(N)) x ceil(sqrt(N))`.

Sample run:

```
$ dotnet run --project src/NirvanaOnline.AssetPipeline --no-build -- \
    parse-tcc ".../Tantra Level Cliente/resource/map/Jina1st/MAP_Jina1st.tcc" \
    --out /tmp/jina1st-out

# parse-tcc: ...MAP_Jina1st.tcc
# version:     1.3
# magic:       TANTRA_MAP
# build:       2004.04.27 00:44:03
# dataOffset:  0x40
# dataLength:  8388610 bytes
# wrote /tmp/jina1st-out/tile_data.json
# wrote /tmp/jina1st-out/terrain_preview.png (preview of first 65536 bytes)
```

Exit code: `0` on success, `1` on file not found, exception on bad magic.

---

## Test coverage (3 xunit tests)

| Test | What it verifies |
|---|---|
| `TccReader_OpensKnownTcc_HeaderHasExpectedMagic` | `MAP_Jina1st.tcc` opens; magic = "TANTRA_MAP", version = "1.3", data offset = 64. |
| `TccReader_BuildTimestamp_IsFrom2004` | Per-zone build timestamp contains "2004". |
| `TccVisualizer_WritesPng_ThatOpensAsImage` | `WritePreviewPng` produces a non-empty, openable PNG file. |

All tests `Skip` (early-return) if the Tantra install path is missing.

Run with:
```bash
dotnet test tests/NirvanaOnline.AssetPipeline.Tests --filter "FullyQualifiedName~Tcc"
```

---

## File map

| File | Role |
|---|---|
| `src/NirvanaOnline.AssetPipeline/Formats/TccReader.cs` | Reads the 64-byte header. |
| `src/NirvanaOnline.AssetPipeline/Formats/TccVisualizer.cs` | Emits the raw-preview PNG via SixLabors.ImageSharp. |
| `src/NirvanaOnline.AssetPipeline/Commands/ParseTccCommand.cs` | CLI verb `parse-tcc`. |
| `tests/NirvanaOnline.AssetPipeline.Tests/TccReaderTests.cs` | 3 xunit tests. |
| `reverse/format-specs/tcc.md` | This file. |

---

## Future work (Phase 3 / Unity importer)

- Ghidra RE of `Tantra.exe` and `HT3DHeaven.dll` to recover the
  heightmap/grid encoding. Estimated 4-6 weeks; produces a complete
  `TccMeshImporter` in Unity.
- Wire the importer into the `unity/NirvanaOnline.Client` project so
  importing the Tantra client populates a `TerrainData` asset per map.
- Cross-reference the `.thm` and `.tml` files per zone — they likely
  contain the texture-tile atlas, zone boundaries, and spawn-point tables
  the server needs to bring a player into a map.
