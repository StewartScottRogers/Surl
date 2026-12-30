---
id: BL-3095
title: End a fault rule's delay on an HTTP/2 WebSocket stream when the client resets it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Ws.UnitLibrary, Protocols/Http/Surl.Protocol.Ws.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3095 — End a fault rule's delay on an HTTP/2 WebSocket stream when the client resets it

## Goal

End a fault rule's delay on an HTTP/2 WebSocket stream when the client resets it.

## Context

`WebSocketHttp2Connection.OpenAsync` asks `HttpCommandFaults.FindAndApplyAsync` with the connection's `ExchangeContext`, so a delay is held after the client resets the stream. `WebSocketHttp3ExtendedConnectHandler` does the same on HTTP/3; check it too. Found by BL-3093, which fixed the HTTPS proxy. A login delay already being served stays with the exchange.

## Acceptance criteria

- [ ] A test resets a delayed stream and sees its handler end, with a test-side timeout.
- [ ] The failed-login delay is unchanged.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ws.UnitLibrary` reports no failing member.
- [ ] The fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
