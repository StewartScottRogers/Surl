---
id: BL-3136
title: Serve ECH on QUIC listeners
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3104, BL-3106]
touches: [Protocols/Http/Surl.Quic.UnitLibrary, Protocols/Http/Surl.Quic.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary, Application/Surl.Composition.UnitLibrary/QuicServerCertificate.cs, Application/Surl.Composition.UnitLibrary/ServerTlsComposition.cs, Application/Surl.Composition.UnitTests/EchQuicCompositionTests.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlUsesEncryptedClientHelloOverQuicWithSurlTests.cs, Application/Surl.Composition.UnitLibrary/ExtendedProtocolServers.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Serving.cs, Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests, Application/Surl.Api/README.md, Protocols/Http/Surl.Protocol.Http.UnitTests, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3136 — Serve ECH on QUIC listeners

## Goal

QUIC listeners (HTTP/3, WebTransport, MASQUE, DNS over QUIC) serve Encrypted Client Hello with the configured keys.

## Context

Part of BL-3089; ADR-0240 decision 8. `Surl.Quic` uses `TlsServerHandshake`, so only the keys have to reach `QuicServerConnectionOptions` from the composition. Each QUIC server builds its own options.

## Acceptance criteria

- [x] With ECH keys, a QUIC handshake offering ECH completes on the inner ClientHello, shown by a `Surl.Quic` test.
- [x] With keys, a GREASE or unknown `config_id` offer gets `retry_configs`; with none, QUIC handshakes are unchanged.
- [x] An `Integration` test shows pinned upstream curl completing `--http3-only --ech hard` against `surl`.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- The keys go with `QuicServerCertificate.EchKeys` to HTTP/3, WebTransport, MASQUE and DNS over QUIC, and through `QuicServerConnectionOptions.EchKeys`. The help texts that said QUIC did not serve ECH are corrected.
- Pinned builds with both ECH and HTTP3 exist (the static 8.21.0 Windows build; the Linux and macOS references list both). Measured on Windows only; ADR-0240 amendment 3: over QUIC curl writes no `ECH: result` line and ends a rejected offer with exit 60, not 101.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. QUIC listeners serve ECH; curl --http3-only --ech hard completes against surl on Windows
