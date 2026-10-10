# .hpk — Tantra HPack archive format

**Status:** Empirically derived from `MAINUI.hpk` and three sibling archives
(`INTROUI.hpk`, `PCSound.hpk`, `fxPCTexture.hpk`).
**Verified on:** macOS, .NET 8, `MAINUI.hpk = 3,996,026 bytes`.

## Overview

`.hpk` is the pack format Tantra Online uses to bundle UI bitmaps, sound
files, and texture/model/animation packs. The files are **unencrypted**;
every byte is plain ASCII or LE u32.

There are no compression or encryption layers. Every payload sits in a
single contiguous data area at the end of the file; the directory at the
start uses fixed-size entries so an `O(1)` index can map name → offset +
size.

`.hpk` files were observed under:

```
resource/UI/MAINUI.hpk          (403 entries, 3.8 MB)
resource/UI/INTROUI.hpk         (110 entries, 282 KB)
resource/UI/MAIN_RESOURCE.hpk
resource/UI/GuildMark.hpk
resource/sound/PCSound.hpk      (121 entries, 312 KB)
resource/fx/fxPCTexture.hpk     (219 entries, 564 KB)
resource/fx/fxPCModel.hpk
resource/fx/fxMAPRuinModel.hpk
... (and many more)
```

## Header layout (12 bytes)

| Offset | Size | Field           | Type  | Value (MAINUI.hpk) | Notes                          |
|-------:|-----:|-----------------|-------|--------------------|--------------------------------|
|   0x00 |    4 | magic           | u32LE | `0x00000001` (`1`) | Format version; observed: 1.   |
|   0x04 |    4 | count           | u32LE | `0x00000193` (`403`) | Number of directory entries.   |
|   0x08 |    4 | dir_size        | u32LE | `0x00019FA4` (`106404`) | `= 12 + 264 * count`.          |

`dir_size` is redundant (it can be re-derived from `count`) but emitting it
lets a reader reject truncated files before walking the directory. We
verify the invariant in `HpkReader.Parse` and refuse to load if it doesn't
hold.

## Directory entry layout (264 bytes × count)

| Offset (rel entry) | Size | Field             | Type  | Notes                                       |
|-------------------:|-----:|-------------------|-------|---------------------------------------------|
|                0x00 |   32 | name              | bytes | ASCII filename; **null-padded** (not space-padded). |
|               0x20 |  224 | reserved padding  | bytes | Always zero in observed files; possibly alignment to a 256-byte boundary for the next two fields. |
|              0x100 |    4 | payload_size      | u32LE | Declared size of this entry's payload (informational). |
|              0x104 |    4 | cumulative_end    | u32LE | End offset of this entry within the data area (= sum of all preceding payload sizes + this entry's payload size). |

The 224-byte reserved area appears to be padding introduced when the
original format was extended (perhaps to host CRC or compression metadata
that was never populated in this client). We treat it as opaque in PR #1.

**Why a separate `payload_size` AND `cumulative_end`?** Because some files
(MAINUI.hpk around entry 11 onwards) show a small drift between the
two — `payload_size` differs from the actual delta by ±2 bytes for some
entries. The reader treats `cumulative_end` as the source of truth and
ignores `payload_size` for offset/length math. `payload_size` is preserved
on the entry record for debugging.

For each entry i ≥ 1:

```
length[i]      = cumulative_end[i] - cumulative_end[i-1]   (= this entry's payload size)
data_offset[i] = dir_size + cumulative_end[i-1]           (absolute file offset)
```

Entry 0 is always a 0-length stub: `payload_size = 0` and
`cumulative_end = 0`, but its `name` still carries a real filename and is
preserved. In MAINUI.hpk the first 30 entries are 3128-byte PC bitmaps;
entry 0 is the leading stub.

## Data area

| Offset | Notes |
|-------:|-------|
| `dir_size` (= `12 + 264 * count`) | First byte of payload data. |
| EOF    | End of last payload. |

Payloads are stored back-to-back in file order. Each payload's length is
the delta described above. There are no alignment/padding gaps between
payloads.

### Worked example for entry `BMP_ADDRESS_DEVA.BMP` (MAINUI.hpk, index 2)

```
cumulative_end[1] = 0x00000C38  (= 3128)
cumulative_end[2] = 0x00001870  (= 6256)
length[2]         = 6256 - 3128  = 3128
data_offset[2]    = 0x19FA4 + 0xC38 = 0x1ABDC
payload bytes     = file[0x1ABDC .. 0x1ABDC + 3128)
```

`file <payload>` returns `PC bitmap, Windows 98/2000 and newer format, 32 x 32 x 24` —
verified.

## Naming convention

Filenames embed the original asset type as a prefix and the asset's purpose
in the rest of the name. Examples observed in `MAINUI.hpk`:

| Prefix | Meaning | Sample |
|--------|---------|--------|
| `BMP_` | Windows `.BMP` bitmap | `BMP_ADDRESS_ASURA.BMP`, `BMP_QUICKSKILL_BOX.BMP` |
| `CB_`  | Color button (.BMP)  | `CB_COMMAND_D.BMP`, `CB_Premium_D.bmp` |
| `COMMAND_` | Action icon (.BMP) | `COMMAND_ACTIVEASSIST.bmp`, `COMMAND_ATTACK.BMP` |
| `UI_`  | HUD widget (.BMP)   | `UI_Box02_79X19.bmp`, `UI_Worldwar_base.tga` |
| (no prefix, in sound packs) | raw audio | `cast_001.wav`, etc. |
| (TGA files later in the archive) | `.tga` textures | `UI_Worldwar_02_wall_02.tga` |

Extensions are mixed-case — `.BMP` and `.bmp` appear in the same archive;
the reader preserves the byte-exact casing.

## Observed file table

The following `.hpk` files were inspected for this spec. **All four** share
the same `dir_size = 12 + 264 * count` invariant:

| File (under `Tantra Level Cliente/`)            | magic | count | dir_size |
|--------------------------------------------------|------:|------:|---------:|
| `resource/UI/MAINUI.hpk`                         |     1 |   403 |  106404 |
| `resource/UI/INTROUI.hpk`                        |     1 |   110 |   29052 |
| `resource/sound/PCSound.hpk`                     |     1 |   121 |   31956 |
| `resource/fx/fxPCTexture.hpk`                    |     1 |   219 |   57828 |

## Annotated hex dump (first 96 bytes of MAINUI.hpk)

```
00000000: 01 00 00 00 93 01 00 00 a4 9f 01 00 42 4d 50 5f   ............BMP_
00000010: 41 44 44 52 45 53 53 5f 41 53 55 52 41 2e 42 4d   ADDRESS_ASURA.BM
00000020: 50 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00   P...............
00000030: 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00   ................
00000040: 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00   ................
00000050: 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00   ................
```

Decoded:

```
+0x00   magic=1   | count=403 | dir_size=0x19FA4 (=106404)
+0x0C   name[0] = "BMP_ADDRESS_ASURA.BMP" (32 bytes null-padded)
+0x2C   reserved padding (zeros) — extends to +0x108, all zero in this entry
+0x108  payload_size[0]    = 0
+0x10C  cumulative_end[0]  = 0
```

## Implementation reference

The reader in PR #1 is at:

```
src/NirvanaOnline.AssetPipeline/Formats/HpkReader.cs
```

Map back to this doc:

| Spec section          | HpkReader line range | Notes                              |
|-----------------------|----------------------|-------------------------------------|
| Header parse          | `Parse(...)`         | `BinaryPrimitives.ReadInt32LittleEndian` on bytes 0..11. |
| Directory walk        | `for (var i = 0; i < count; i++)` loop in `Parse(...)` | Reads 264 bytes per entry, splits name + payload_size + cumulative_end. |
| Cumulative-size delta | after the loop var `prevCumulativeEnd` | Computes `thisSize = cumulative_end - prevCumulativeEnd` for i >= 1. |
| Data area seek        | `Extract(...)`       | `_stream.Seek(entry.Offset, ...)` then `Span<byte>` copy. |
| Extract-all + traversal safety | `ExtractAll(...)` | Skips empty / path-traversal names. |

## Open questions

1. **Payload-size drift**. Around entry 11 in MAINUI.hpk, `payload_size`
   sometimes differs from the cumulative-end delta by ±2 bytes. This may
   reflect a real underlying size (e.g. uncompressed) or a hand-edit on
   the client. Confirmed `cumulative_end` is authoritative for the
   sequential layout.
2. **Reserved 224-byte area** — possibly a vestigial hash or compression
   header slot. Investigate via `tantradll.dll` in Phase 2.
3. **No second header in this version**. The `magic = 1` suggests there
   could be a version 2 with a different layout. We treat any `magic != 1`
   as `InvalidDataException`.
4. **End-of-archive padding**. We observed no trailing gap between the
   last payload and EOF in MAINUI.hpk, but smaller archives
   (`NPCSound_*`) might. Not blocking.
5. **Names above 31 bytes.** No entry in MAINUI.hpk exceeds 31 ASCII bytes
   (the loop stops at the first null). `.tpa` `.tcc` filenames in other
   pack files might — revalidate if extended coverage is needed.
