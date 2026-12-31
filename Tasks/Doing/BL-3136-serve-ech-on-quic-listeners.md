---
id: BL-3136
title: Serve ECH on QUIC listeners
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3104, BL-3106]
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Application/Surl.Composition.UnitLibrary/QuicServerCertificate.cs, Application/Surl.Composition.UnitLibrary/ServerTlsComposition.cs, Application/Surl.Composition.UnitTests/EchQuicCompositionTests.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlUsesEncryptedClientHelloOverQuicWithSurlTests.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3136 — Serve ECH on QUIC listeners

## Goal

QUIC listeners (HTTP/3, WebTransport, MASQUE, DNS over QUIC) serve Encrypted Client Hello with the configured keys.

## Context

Part of BL-3089; ADR-0240 decision 8. `Surl.Quic` uses `TlsServerHandshake`, so only the keys have to reach `QuicServerConnectionOptions` from the composition. Each QUIC server builds its own options.

## Acceptance criteria

- [ ] With ECH keys, a QUIC handshake offering ECH completes on the inner ClientHello, shown by a `Surl.Quic` test.
- [ ] With keys, a GREASE or unknown `config_id` offer gets `retry_configs`; with none, QUIC handshakes are unchanged.
- [ ] An `Integration` test shows pinned upstream curl completing `--http3-only --ech hard` against `surl`.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
