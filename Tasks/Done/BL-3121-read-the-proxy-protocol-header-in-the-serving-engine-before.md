---
id: BL-3121
title: Read the PROXY protocol header in the serving engine before TLS and the protocol
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3120]
touches: [Foundation/Surl.Core.UnitLibrary/ServingEngine.cs, Foundation/Surl.Core.UnitLibrary/ProxyProtocolConnection.cs, Foundation/Surl.Core.UnitLibrary/CLAUDE.md, Foundation/Surl.Core.UnitTests/ServingEngineTests.ProxyProtocol.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/ExchangeStartedEvent.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/PeerRefusedEvent.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3121 — Read the PROXY protocol header in the serving engine before TLS and the protocol

## Goal

With its setting on, `ServingEngine` reads the header before TLS and the protocol server, and the exchange knows the claimed client address.

## Context

Part of BL-3088; ADR-0239 decides what the claimed address changes; BL-3120 reads the header. Add an init-only setting
on `ServingEngine` (off by default) and `ProxyProtocolConnection.cs`, an `IConnection` wrapper whose `RemoteEndPoint` is
the claimed one, forwarding every other member (`PeekByteAsync`, `WatchForPeerCloseAsync`, `UpgradeToTlsAsync`,
`EndLingeringCloseWhenCancelled` included). The place is around `SecureThenServeAsync`. Observed through the event
stream; change `ExchangeStartedEvent.cs` only if ADR-0239 asks for a new member. Faults: existing rules apply as the ADR
says. Each connection is its own, so there is nothing to seed or reset.

## Acceptance criteria

- [x] `ServingEngineTests.ProxyProtocol` shows a plaintext server receiving only the bytes after the header and seeing the claimed remote endpoint.
- [x] A test shows an implicit-TLS listen URL reading the header before the handshake.
- [x] A missing, malformed or late header does what ADR-0239 says, within its clock on an injected `TimeProvider`, with a note in the exchange log.
- [x] The event stream and the per-address limit treat the claimed address as ADR-0239 says, each shown by a test.
- [x] With the setting off every existing `ServingEngineTests` test passes unchanged.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Core.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- `ServingEngine.ReadsProxyProtocolHeader` (off by default) and `ServingEngine.ProxyProtocol.cs`; `ExchangeStartedEvent.TransportClient` is new, so the control and MCP event writers and their tests gained it too.
- A reset in the header is refused as a close is (missing before any byte, malformed after one). The idle timeout, `--max-time` and shutdown close the connection with a note and no event.
- FTP still gets the claimed address until BL-3191, so no host may turn the setting on before it (BL-3098 waits for it).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. With ReadsProxyProtocolHeader set, the serving engine reads the PROXY protocol header before TLS and the protocol server, and the exchange knows the claimed client.
