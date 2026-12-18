---
id: BL-2940
title: Name MasqueProtocolServer for what it serves, the HTTP/3 over QUIC half, as MasqueHttp3ProtocolServer
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2938]
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/README.md, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/MasqueProtocolServer.cs, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/MasqueServerCertificate.cs, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/MasqueUpgradeProtocolServer.cs, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary/CLAUDE.md, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests/MasqueProtocolServerTests.cs, Application/Surl.Composition.UnitLibrary/ExtendedProtocolServers.cs, Application/Surl.Composition.UnitLibrary/MasqueTunnelComposition.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Composition.UnitTests/ExtendedProtocolServersTests.cs, Documentation/Planning/Decisions/ADR-0216-the-masque-proxy.md]
requirement: FR-091
created: 2026-12-17
completed: 2026-12-17
---
# BL-2940 — Name MasqueProtocolServer for what it serves, the HTTP/3 over QUIC half, as MasqueHttp3ProtocolServer

## Goal

The class that serves `masque` over HTTP/3 and QUIC on UDP is named `MasqueHttp3ProtocolServer`, so it reads as the sibling of `MasqueUpgradeProtocolServer`.

## Context

`MasqueProtocolServer` (Masque library) is only the UDP, HTTP/3 half; the TCP half is `MasqueUpgradeProtocolServer`. The name hides that (root `CLAUDE.md`, "Say what it does"). References found by search on 2026-12-17: `MasqueProtocolServer.cs`, `MasqueServerCertificate.cs`, `MasqueUpgradeProtocolServer.cs`, the library `CLAUDE.md`, `Surl.Composition.UnitLibrary`'s `ExtendedProtocolServers.cs`, `MasqueTunnelComposition.cs` and `CLAUDE.md`, `Surl.Composition.UnitTests/ExtendedProtocolServersTests.cs`, `Surl.Extended.Protocol.Masque.UnitTests/MasqueProtocolServerTests.cs` and ADR-0216. Re-run `Grep` over the whole repository (ProtocolIsolationTests, Documentation, Wiki) and add any further hit to `touches` before starting. A rename needs an ADR-0216 amendment marked "Decided by Claude under Stewart's delegation"; the registered scheme `masque` and every option and event stay as they are.

## Acceptance criteria

- [x] No `MasqueProtocolServer` identifier remains in `.cs` or current `.md` files (archived tasks and old Log lines excepted); the type, its file and `MasqueHttp3ProtocolServerTests.cs` are renamed.
- [x] An ADR-0216 amendment records the rename, why, and that no behaviour or registered scheme changed.
- [x] The class summary says it serves HTTP/3 over QUIC on UDP and names `MasqueUpgradeProtocolServer` as the TCP half.
- [x] `dotnet build -warnaserror` of the whole solution is clean and the Masque and Composition unit tests pass.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Coordinator: BL-2938 found that the XML summary in Application/Surl.Composition.UnitLibrary/ExtendedProtocolServers.cs (around line 107) still says the MASQUE proxy answers only over QUIC and HTTP/3 on UDP, though the Upgrade server is registered there too. This task already touches that file, so correct the summary here.
- 2026-12-17: Doing -> Done. Renamed MasqueProtocolServer to MasqueHttp3ProtocolServer; ADR-0216 amendment 3
