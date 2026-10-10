# Tmb (.tmb) — Tantra mesh bundle format

> **What this doc covers:** the header layout, entry table, and current known limitations
> of the `.tmb` PAK-style format. Geometry interpretation (vertex buffers, bone weights,
> animation tracks) is **out of scope** for PR #3 and will be handled in Phase 3 by a
> Unity `ScriptedImporter`.

> **What this doc does NOT cover:** the proprietary 3D mesh and animation encoding
> inside the data blobs. The raw bytes are extracted losslessly but their semantic
> structure is not decoded yet.

---

## File overview

**Path on disk:** `Tantra Level Cliente/resource/object/{PC,Monster,NPC,Item}/Mesh/*.tmb`

| Class | Count | Typical size |
|---|---:|---:|
| PC | 1,107 | mostly 5-15 KB, some up to 50 KB |
| Monster | 284 | 1-20 KB |
| NPC | 69 | 5-50 KB |
| Item | 517 | 1-5 KB |
| **Total** | **1,977** | ~50 MB across the client |

---

## Header layout

Same simple PAK shape as `.hpk` — `parse-hpk` and `parse-tmb` are intentionally
near-mirrors of each other in `NirvanaOnline.AssetPipeline.Cli.CommandDispatcher`.

```
Offset  Size  Field         Notes
------  ----  ------------  ----------------------------------------------
0x00    4     version       LE int32, observed value = 1
0x04    4     entryCount    LE int32, number of sub-mesh entries
0x08    4     dataSize      LE int32, total size of the data area in bytes
0x0C    ...   entries[0]   First entry (see below)
...     ...   entries[i]   ...
```

Each entry is exactly **40 bytes** (32-byte name + 4-byte offset + 4-byte size):

```
Offset  Size  Field         Notes
------  ----  ------------  ----------------------------------------------
+0x00   32    name          ASCII null-padded to 32 bytes (no terminator required)
+0x14   4     offset        LE int32, byte offset within the data area
+0x18   4     size          LE int32, byte length of the entry's data blob
```

After the last entry, `dataSize` bytes of opaque mesh/animation data follow.
**Within a single .tmb the offsets are relative to the start of the data area**,
not the start of the file.

### Sample: `PC_Asura_Basic.tmb` (279,944 bytes)

```
offset  bytes                          field          value
------  ------------------------------  -------------  -----
0x00    01 00 00 00                     version        1
0x04    02 00 00 00                     entryCount     2
0x08    0b 00 00 00                     dataSize       11
0x0c    "TypeA_Rboots_L1" (32 bytes)    name[0]        TypeA_Rboots_L1
0x2c    00 00 00 00                     offset[0]      0
0x30    00 00 00 00                     size[0]        0
0x34    "" (32 bytes)                   name[1]        (empty)
0x54    00 00 00 00                     offset[1]      0
0x58    00 00 00 00                     size[1]        0
0x5c    11 bytes of data                data[]         (opaque)
```

This particular file is unusual: the entries have offset=0 / size=0 (degenerate
"named placeholders" with no embedded geometry) and 11 bytes of shared data
follow the entry table. The "real" mesh is loaded from another file
(`PC_Asura_Body.tmb` or similar — Tantra splits body parts across multiple .tmb
files per character).

### Sample: `PC_ASU_CostumeA.tmb` (233,370 bytes)

```
0x00    01 00 00 00 04 00 00 00 0a 00 00 00   version=1 count=4 dataSize=10
0x0c    "CostumeA_RUArm"                name[0]
...    00 00 00 00 00 00 00 00            offset[0]=0 size[0]=0  (placeholder)
0x4c    ""                               name[1]
...    00 00 00 00 00 00 00 00            offset[1]=0 size[1]=0
0x8c    ""                               name[2]
...    00 00 00 00 00 00 00 00            offset[2]=0 size[2]=0
0xcc    ""                               name[3]
...    00 00 00 00 00 00 00 00            offset[3]=0 size[3]=0
0x100   0a 00 00 00 48 00 00 00          sub-header (size=0x48 floats)
0x108   72 bytes of IEEE-754 floats      bounding box / root bone data
0x150   ...                              actual mesh+anim data
```

This file shows the typical .tmb pattern: after the entry table there's a
sub-header with the actual data area size, then a bounding-box / root-bone
block, then the rest of the geometry. The entry table is "thin" — it just
labels the parts; the real offsets are inside the data blob itself.

---

## Known limitations of the current reader

1. **`offset` and `size` from the entry table are not always meaningful.** Many
   files (including the largest `GM_Punk.tmb` at 580 KB) have the entry
   offsets pointing to a degenerate shared region. The actual per-part
   geometry starts at the second sub-header inside the data area, which
   this PR does not parse.
2. **No geometry decoding.** The data blob is treated as opaque bytes. A
   Phase 3 Unity `ScriptedImporter` will need to:
   - Decompile `Tantra.exe` or `HT3DHeaven.dll` to recover the vertex format
   - Implement an animated-mesh importer
   - Hook up Mecanim `AnimationClip` tracks
3. **No animation support yet.** Tantra's animation system uses its own
   format (separate `.act` files and bone-weight tables) that the
   `HT3DHeaven.dll` engine understands. Out of scope for PR #3.

These limitations are documented so a Phase 3 contributor can pick up the
work without re-discovering them.

---

## CLI surface

### `parse-tmb <path> [--out <dir>]`

Lists every entry in the .tmb mesh bundle; if `--out` is given, also writes
each entry's raw data blob to `<dir>/<name>.bin` for offline inspection.

Sample run:

```
$ dotnet run --project src/NirvanaOnline.AssetPipeline --no-build -- \
    parse-tmb "/Volumes/KINGSTON/Nueva carpeta/Tantra Level Cliente/resource/object/PC/Mesh/PC_Asura_Basic.tmb"

# parse-tmb: ...PC_Asura_Basic.tmb
# version=1 entries=2 dataOffset=0x5C
         0  0x0  TypeA_Rboots_L1
         0  0x0
```

Exit code: `0` on success, `1` on file not found, exception on unsupported
version.

---

## Test coverage (2 xunit tests)

| Test | What it verifies |
|---|---|
| `TmbReader_SmallFile_HeaderIsVersion1WithTwoEntries` | `PC_Asura_Basic.tmb` opens; version=1, entry count=2. |
| `TmbReader_FirstSubMeshName_IsNonEmptyAscii` | First entry name is non-empty, ≥3 chars, all printable ASCII (no header bytes leaking in). |

Both tests `Skip` (early-return) if the Tantra install path is missing.

Run with:
```bash
dotnet test tests/NirvanaOnline.AssetPipeline.Tests --filter "FullyQualifiedName~Tmb"
```

---

## File map

| File | Role |
|---|---|
| `src/NirvanaOnline.AssetPipeline/Formats/TmbReader.cs` | Reads the 12-byte global header + 40-byte entry table; exposes `Entries` and `ReadSubMesh(entry)`. |
| `src/NirvanaOnline.AssetPipeline/Commands/ParseTmbCommand.cs` | CLI verb `parse-tmb`. |
| `tests/NirvanaOnline.AssetPipeline.Tests/TmbReaderTests.cs` | 2 xunit tests. |
| `reverse/format-specs/tmb.md` | This file. |

---

## Future work (Phase 3 / Unity importer)

- Decompile `Tantra.exe` and `HT3DHeaven.dll` to recover the mesh+animation
  encoding (RE work, 4-6 weeks estimated).
- Implement a Unity `ScriptedImporter<TmbAsset>` that reads each entry,
  decodes the vertex/index/bone-weight/animation data, and produces a
  `Mesh` + `AnimationClip` pair.
- Wire the importer into the `unity/NirvanaOnline.Client` project so
  importing the Tantra client folder populates `Assets/Meshes/...` with
  Unity assets.
- Map sub-mesh names like `TypeA_Rboots_L1` to the body-part hierarchy
  Tantra uses (Tauren Rboots Level 1, slot = legs, variant = Asura).
