# Reverse engineering — analysis notes

This file tracks the RE work for Tantra Online. Start here when picking up Phase 1.

## Subject: `Tantra.exe` (client) and the `ZoneXX.exe` server binaries

- **Version**: 6.9.0.6
- **Format**: PE32, x86, GUI subsystem
- **Compression**: UPX on `Tantra.exe` (decompress with `upx -d Tantra.exe` if Ghidra doesn't auto-detect)
- **Strings**: Korean-origin ("HT Series" engine). Localization data is binary (`.txl`, `.sys`).

## Open questions (fill in as we discover)

### Packet structure

- [ ] Header layout: `size` field offset, width, endianness.
- [ ] Opcode field offset, width, range.
- [ ] Is there a checksum / CRC / HMAC?
- [ ] Is the payload encrypted? (XOR per opcode? Rolling key? Static IV?)
- [ ] Is the payload compressed? (zlib / lz4 / custom?)
- [ ] Are there length-prefixed strings? Fixed-size? Pascal?

### Dispatch

- [ ] How many opcodes are there? (estimate: 200-500)
- [ ] Single dispatcher or per-subsystem? (LoginServer vs ZoneServer)
- [ ] Are opcodes the same across servers, or does each subservice have its own opcode space?

### Encryption / signing

- [ ] LoginServer: any RSA / DH handshake before sending credentials?
- [ ] Are credentials hashed (MD5/SHA1) or sent plaintext?
- [ ] Is there a session token rotation cadence?

### Packing

- [ ] Is there a `<header><size><body>` or `<size><header><body>` pattern?
- [ ] How is fragmentation handled? (TCP guarantees order, but is the protocol packet-oriented?)

## RE workflow

1. Open `Tantra.exe` in Ghidra.
2. Search for `WSAStartup`, `connect`, `send`, `recv` strings → identify socket setup.
3. Find `send()` and `recv()` call sites, walk callers.
4. Identify the "packet builder" and "packet parser" functions.
5. Map opcodes to handlers.
6. Document in `packet-catalog.md`.

## Tools we'll use

- **Ghidra** for static analysis.
- **Wireshark** for runtime traffic capture.
- **REA MCP** (this session has it): `open_binary`, `search_strings`, `search_procedures`, `analyze_function`, `xrefs`, `procedure_callees`/`callers` for the Tantra.exe analysis.
- **NirvanaOnline.Capture** (Phase 2) for offline pcap analysis.
- **NirvanaOnline.Protocol** (Phase 3) for decode round-trip verification.

## Sessions log

- *2026-10-09* — Phase 0 complete; solution scaffolded; learning projects verified. Ready to begin Phase 1.
- *2026-10-10* — Phase 1 PRs #1, #2, #3, #4 all shipped. Asset RE produced:
  - HpkReader (PR #1) — clean PAK format, version 1, 32-byte ASCII name table, 403 entries in MAINUI.hpk.
  - TpaReader pivot to XML (PR #2) — discovered TantraParam_sv.tpa is cryptographically encrypted (Shannon entropy 7.9999/8.0); pivoted to parsing TantraParam.xml (SpreadsheetML 2003) directly via dump-tpa-schema + parse-tpa; populates a SQLite DB with 4 tables (item, monster, npc, portal) and ~6,500 rows total.
  - TmbReader (PR #3) — same PAK shape as .hpk; 1,977 .tmb files in the client; geometry decoding deferred to Phase 3 (Ghidra RE of Tantra.exe + HT3DHeaven.dll).
  - TccReader (PR #4) — header parser + raw-preview PNG; 64-byte header (`1.3\0` + build timestamp + `TANTRA_MAP\0` magic); data area is sparse pairs; full heightmap decode deferred to Phase 3.
  - 16/16 xunit tests pass across the four PRs.

## Asset formats

The reverse/format-specs/ folder contains one markdown spec per format:

| Spec | Format | Status |
|---|---|---|
| `hpk.md` | .hpk general pack | READ-AND-WRITE (PR #1) |
| `tpa.md` | TantraParam XML → SQLite | READ-AND-WRITE (PR #2, XML pipeline) |
| `tpa-schema.json` | TantraParam schema from tantradll.dll | GENERATED (PR #2) |
| `tmb.md` | .tmb mesh bundle | HEADER ONLY (PR #3) |
| `tcc.md` | .tcc map data | HEADER + PREVIEW (PR #4) |

The .tpa binary and .tmx/.pt-file formats are documented as out of scope
(encrypted / require Ghidra RE). The .tcc data area is observed as a
sparse (index, value) layout but the grid dimensions and stride need
Phase 3 work.
