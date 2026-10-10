# Getting started

## Prerequisites

- **.NET 8 SDK** (8.0.425+ verified). The repo ships scripts; install with:
  ```bash
  curl -sSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
  chmod +x /tmp/dotnet-install.sh
  /tmp/dotnet-install.sh --channel 8.0 --install-dir "$HOME/.dotnet"
  export PATH="$HOME/.dotnet:$PATH"
  ```
  Add the PATH export to `~/.zshrc` to make it persistent.
- **ripgrep, fd, eza, bat** (`brew install ripgrep fd eza bat`) — for tooling, optional.
- **Ghidra** (Phase 1+) — download from https://ghidra-sre.org/. Not on Homebrew.
- **Wireshark** (Phase 1+) — `brew install --cask wireshark`.
- A **Windows 10/11 VM** for end-to-end client testing (Parallels, UTM, or VMware Fusion).

## Build & test

```bash
# Main solution
dotnet build NirvanaOnline.sln

# Learning projects (Phase 0, NOT in the main sln)
dotnet build learning/BinaryCodec.Tests/BinaryCodec.Tests.csproj
dotnet test  learning/BinaryCodec.Tests/BinaryCodec.Tests.csproj

# All-in-one sweep
dotnet build NirvanaOnline.sln && \
  dotnet build learning/BinaryCodec.Tests/BinaryCodec.Tests.csproj && \
  dotnet test  learning/BinaryCodec.Tests/BinaryCodec.Tests.csproj
```

## Run the learning echo server

In one terminal:
```bash
dotnet run --project learning/EchoServer
```

In another:
```bash
echo "Hello Nirvana" | nc -w 1 localhost 9000
# expect: Hello Nirvana
```

## Platform notes

- **macOS on external/USB drive** — `dotnet` will fail with mysterious "binary file" errors if macOS leaves `._` resource-fork shadow files alongside the source. Workarounds:
  - Set `export COPYFILE_DISABLE=1` before running `dotnet`/`git`/etc.
  - Or clean periodically: `fd '^\._' -H -x rm {} \;`
  - Best fix: develop on the internal SSD; copy to the USB drive only for backup.
- **Ghidra on macOS** — Java 17+ required. Download the `.zip`, unzip, run `./ghidraRun`.
- **Wireshark on macOS** — needs the ChmodBPF helper installed. `brew install --cask wireshark` does this for you, but you'll be prompted for permission to capture.

## AssetPipeline CLI (Phase 1)

The `NirvanaOnline.AssetPipeline` console is the workhorse for parsing
Tantra's binary formats into a form the .NET server (and the Unity client,
in Phase 3) can consume. After `dotnet build`, you can run any of:

```bash
# Inspect a binary's first 64 bytes (hex+ASCII).
dotnet run --project src/NirvanaOnline.AssetPipeline -- dump-header <path>

# Unpack a .hpk (general pack) and list every entry.
dotnet run --project src/NirvanaOnline.AssetPipeline -- parse-hpk <path>

# Extract the 4 CREATE TABLE schema definitions from tantradll.dll.
dotnet run --project src/NirvanaOnline.AssetPipeline -- \
    dump-tpa-schema "/Volumes/KINGSTON/Nueva carpeta/Tantra Tools y XMLs/tantradll.dll" \
    --out reverse/format-specs/tpa-schema.json

# Parse TantraParam.xml (SpreadsheetML 2003) into a SQLite DB the server can read.
dotnet run --project src/NirvanaOnline.AssetPipeline -- \
    parse-tpa --schema reverse/format-specs/tpa-schema.json \
    --xml    "/Volumes/KINGSTON/Nueva carpeta/Tantra Tools y XMLs/XML del Server/Patch 0.9.9/TantraParam.xml" \
    --sqlite ./nirvana.db

# Inspect a .tmb mesh bundle (sub-mesh names + raw blob extraction).
dotnet run --project src/NirvanaOnline.AssetPipeline -- parse-tmb <path>

# Inspect a .tcc map file's header + emit a raw-preview PNG of the first 64 KB.
dotnet run --project src/NirvanaOnline.AssetPipeline -- \
    parse-tcc <path> --out ./jina1st-preview
```

All commands take `--help` for usage. Output formats are documented in
`reverse/format-specs/{hpk,tpa,tmb,tcc}.md`.

The `Tantra Tools y XMLs` path on the KINGSTON drive is the canonical
location for `tantradll.dll` and the 6 master XMLs. Adjust if your
checkout lives elsewhere.



- `src/NirvanaOnline.Protocol/` — packet codec (Phase 3).
- `src/NirvanaOnline.Data/` — EF Core + SQLite (Phase 4).
- `src/NirvanaOnline.Capture/` — MITM proxy (Phase 2).
- `src/NirvanaOnline.Server.Host/` — server entrypoint (Phase 5).
- `learning/` — Phase 0 throwaway training projects, not in the main sln.
- `docs/` — design docs.
- `reverse/` — RE artifacts, packet dumps, Ghidra project.

## Troubleshooting

| Symptom | Cause | Fix |
|---|---|---|
| `dotnet build` fails with "binary file" error mentioning `._foo.cs` | macOS resource fork on external drive | `fd '^\._' -H -x rm {} \;` and set `COPYFILE_DISABLE=1` |
| `dotnet: command not found` | PATH not set | `export PATH="$HOME/.dotnet:$PATH"` or add to `~/.zshrc` |
| `dotnet sln add` reports "varios archivos de solución" | Two sln files (one is `._NirvanaOnline.sln` shadow) | `fd -e sln -H -x rm {} \;` then re-run |
| Tests fail with `CS9035: required member 'X' must be set` | Removed a required field from a record | Add the field back or remove `required` |
| `stackalloc` error in async method | C# 12 needs `LangVersion=preview` for that combo | Add `<LangVersion>preview</LangVersion>` to csproj |
