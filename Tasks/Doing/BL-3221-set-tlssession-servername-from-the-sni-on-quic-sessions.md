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
completed:
---
# BL-3221 — Set TlsSession.ServerName from the SNI on QUIC sessions

## Goal

A QUIC connection's `TlsSession.ServerName` is the SNI host name of the ClientHello the handshake ran on, as on TCP.

## Context

Found in BL-3210. `TlsSession.ServerName` is documented as that SNI (the inner one when ECH was accepted), but `Http3ApplicationProtocol`, `WebTransportApplicationProtocol` and `MasqueApplicationProtocol` pass `ServerName: null`. `QuicServerConnection` holds it as `TlsServerHandshake.ClientHello.ServerName`. Check what reads `ServerName` before changing it.

## Acceptance criteria

- [ ] HTTP/3, WebTransport and MASQUE sessions carry the SNI name, and null when none was sent, shown by fast tests.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
