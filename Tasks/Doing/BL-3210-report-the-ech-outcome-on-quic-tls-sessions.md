---
id: BL-3210
title: Report the ECH outcome on QUIC TLS sessions
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3136]
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-31
completed:
---
# BL-3210 — Report the ECH outcome on QUIC TLS sessions

## Goal

The `TlsSession` of a QUIC connection carries the ECH outcome and, when accepted, the outer name, as a TCP listener's does.

## Context

Left by BL-3137 (ADR-0240 decision 9 and Amendment 2). `Http3ApplicationProtocol`, `WebTransportApplicationProtocol` and `MasqueApplicationProtocol` each build a `TlsSession` for a QUIC connection and leave `EchOutcome` at `NotOffered`. BL-3136 makes QUIC listeners serve ECH; the outcome has to reach them through `Surl.Quic`, possibly from `Surl.Tls13`'s `TlsServerHandshake`.

## Acceptance criteria

- [ ] An HTTP/3, a WebTransport and a MASQUE session report accepted (with the outer name), rejected and not offered, shown by fast tests.
- [ ] The TlsSession.EchOutcome documentation and ADR-0240 no longer say QUIC sessions do not report it.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
