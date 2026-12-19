# Nirvana Online

## RPG web de Nirvana: Valle del Alba

Juega **Valle del Alba** desde el navegador. La prealfa usa pixel art original, personajes personalizables y ocho clases que pueden combinarse con cualquier arma incluida. Consulta [cómo jugar y editar el mundo](src/NirvanaOnline.Server.Host/LOCAL.md). El plan de compatibilidad con el cliente de Tantra, descrito abajo, sigue separado de esta prealfa. Para preparar un entorno compartido, consulta la [guía de despliegue web](deployment/README.md).

A reimplementation of the **Tantra Online** MMORPG (v6.9.0.6, HT Series engine) in **C# / .NET 8**, preserving the original client and assets while replacing the server with clean, modern code we can edit freely.

## Goals

- **Server**: C# .NET 8 server that the original `Tantra.exe` can connect to via the RE'd network protocol.
- **Client mods**: minimal hooks/extensions on the existing PE32 binary (no recompilation, no engine rewrite).
- **Data layer**: ingest the 6 master XMLs from `../Tantra Tools y XMLs/XML del Server/` into SQLite, replacing the legacy MS SQL dependency.

## Non-goals

- No engine rewrite. `HT3DHeaven.dll` and the rest of the Win32 client stay as-is.
- No recompilation of `Tantra.exe`.
- No support for macOS or Linux for the *client* (it is PE32 + DirectX 9 + Winsock). The **server** is fully cross-platform.

## Platform support

| Component | Win 10+ | macOS M+ | Linux |
|---|---|---|---|
| NirvanaOnline.Server.* | yes | yes | yes |
| NirvanaOnline.Protocol | yes | yes | yes |
| NirvanaOnline.Data + SQLite | yes | yes | yes |
| NirvanaOnline.Capture | yes | yes | yes |
| NirvanaOnline.DataGen | yes | yes | yes |
| NirvanaOnline.ModLoader | **yes only** | no | no |
| Tantra.exe (client) | **yes only** | no | no |

## Project structure

```
Source/
├── NirvanaOnline.sln             # main production solution
├── src/
│   ├── NirvanaOnline.Protocol/   # packet codec (Phase 3)
│   ├── NirvanaOnline.Data/       # SQLite + EF Core (Phase 4)
│   ├── NirvanaOnline.Capture/    # MITM packet sniffer (Phase 2)
│   └── NirvanaOnline.Server.Host/ # entrypoint (Phase 5)
├── tests/
│   └── NirvanaOnline.Protocol.Tests/
├── learning/                     # Phase 0 warm-up projects (NOT in main sln)
│   ├── EchoServer/               # low-level TCP echo (verified Phase 0)
│   ├── BinaryCodec/              # Span<byte> encoder/decoder (verified Phase 0)
│   ├── BinaryCodec.Tests/        # xunit, 5/5 passing
│   └── AsyncPipeline/            # Channel<T> producer/consumer, 724k msg/s
├── docs/                         # design notes, packet structure, etc.
├── reverse/                      # RE work (Ghidra DB, packet dumps, notes)
│   ├── ghidra-db/
│   ├── packet-dumps/
│   ├── analysis-notes.md         # current RE state
│   └── packet-catalog.md         # opcode → name → bytes
└── .gitignore
```

## Quick start

```bash
# Build everything
dotnet build Source/NirvanaOnline.sln
dotnet build Source/learning/BinaryCodec.Tests/BinaryCodec.Tests.csproj

# Run tests
dotnet test  Source/learning/BinaryCodec.Tests/BinaryCodec.Tests.csproj

# Run the learning echo server
dotnet run --project Source/learning/EchoServer
# (in another terminal) echo "hello" | nc -w 1 localhost 9000
```

See [`docs/00-getting-started.md`](docs/00-getting-started.md) for prerequisites and troubleshooting.

## Status

- ✅ **Phase 0** — Foundations complete (.NET 8, solution, learning projects).
- ⏳ **Phase 1** — Tantra.exe RE (Ghidra, packet structure, opcode catalog).
- ⏳ **Phase 2** — Packet sniffer.
- ⏳ **Phase 3** — Protocol codec.
- ⏳ **Phase 4** — Data layer (XML → SQLite).
- ⏳ **Phase 5** — Server core (login flow end-to-end).
- ⏳ **Phase 6+** — Gameplay features, mod loader, web panel.

See [`/Users/bradrez/.claude/plans/ninguno-vamos-a-trabajar-zany-map.md`](/Users/bradrez/.claude/plans/ninguno-vamos-a-trabajar-zany-map.md) for the full plan.
