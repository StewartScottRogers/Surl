---
id: BL-3221
title: Set TlsSession.ServerName from the SNI on QUIC sessions
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3221 — Set TlsSession.ServerName from the SNI on QUIC sessions

## Goal

A QUIC connection's `TlsSession.ServerName` is the SNI host name of the ClientHello the handshake ran on, as on TCP.

## Context

Found in BL-3210. `TlsSession.ServerName` is documented as that SNI (the inner one when ECH was accepted), but `Http3ApplicationProtocol`, `WebTransportApplicationProtocol` and `MasqueApplicationProtocol` pass `ServerName: null`. `QuicServerConnection` holds it as `TlsServerHandshake.ClientHello.ServerName`. Check what reads `ServerName` before changing it.

## Acceptance criteria

- [x] HTTP/3, WebTransport and MASQUE sessions carry the SNI name, and null when none was sent, shown by fast tests.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

`QuicServerConnection.ServerName` (and `QuicApplicationConnection.ServerName`) is the SNI of the accepted ClientHello, and the
three application protocols pass it to `TlsSession`. Nothing in production reads `TlsSession.ServerName` today (checked by
search), so no behaviour changes. Coverage measured: 0 failing members in Surl.Quic, Surl.Protocol.Http, WebTransport and MASQUE.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. HTTP/3, WebTransport and MASQUE TlsSession.ServerName is the handshake's SNI name, null when none was sent
