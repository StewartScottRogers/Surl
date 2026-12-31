---
id: BL-3210
title: Report the ECH outcome on QUIC TLS sessions
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3136]
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests, Cryptography/Surl.Tls13.UnitLibrary, Cryptography/Surl.Tls13.UnitTests, Protocols/Http/Surl.Http3.TestClient.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitLibrary/TlsSession.cs, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3210 — Report the ECH outcome on QUIC TLS sessions

## Goal

The `TlsSession` of a QUIC connection carries the ECH outcome and, when accepted, the outer name, as a TCP listener's does.

## Context

Left by BL-3137 (ADR-0240 decision 9 and Amendment 2). `Http3ApplicationProtocol`, `WebTransportApplicationProtocol` and `MasqueApplicationProtocol` each build a `TlsSession` for a QUIC connection and leave `EchOutcome` at `NotOffered`. BL-3136 makes QUIC listeners serve ECH; the outcome has to reach them through `Surl.Quic`, possibly from `Surl.Tls13`'s `TlsServerHandshake`.

## Acceptance criteria

- [x] An HTTP/3, a WebTransport and a MASQUE session report accepted (with the outer name), rejected and not offered, shown by fast tests.
- [x] The TlsSession.EchOutcome documentation and ADR-0240 no longer say QUIC sessions do not report it.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- `TlsServerHandshake` says whether ECH was offered and accepted and the outer SNI; `QuicServerConnection` and `QuicApplicationConnection` turn that into `EchOutcome` and `EchOuterServerName`, which the three servers put on their `TlsSession` (ADR-0240 amendment 4).
- `Http3TestQuicClient.ForEchOutcome` drives the server-level tests. Measure-CodeQuality: 0 failing members in the five libraries changed.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. HTTP/3, WebTransport and MASQUE sessions report the ECH outcome and outer name
