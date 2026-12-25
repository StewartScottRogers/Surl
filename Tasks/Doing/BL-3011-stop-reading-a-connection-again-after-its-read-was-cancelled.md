---
id: BL-3011
title: Stop reading a connection again after its read was cancelled, or show that SslStream allows it
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.WebSocket.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary]
requirement: none
created: 2026-12-24
completed:
---
# BL-3011 — Stop reading a connection again after its read was cancelled, or show that SslStream allows it

## Goal

No server reads a connection again after cancelling a read of it, unless .NET's `SslStream` is shown to allow that.

## Context

Found by BL-3010. After a limit cancels a pending WebSocket frame read, `WebSocketLingeringClose` reads and discards from the same connection (`SignalRWebSocketTransport`, `SocketIoWebSocketTransport`), and `StompServerConnection.LingerAsync` can do the same after its reading was stopped. Surl's own TLS streams now allow this; whether `SslStream`, which carries most TLS connections, does is not known. Only discarded bytes are read, after the server has decided to close.

## Acceptance criteria

- [ ] A test or .NET's documentation shows what an `SslStream` read does after a cancelled one, and the Notes record it.
- [ ] If it is not safe, each of the callers above drains the connection without reading the TLS stream again, with a test that failed first.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
