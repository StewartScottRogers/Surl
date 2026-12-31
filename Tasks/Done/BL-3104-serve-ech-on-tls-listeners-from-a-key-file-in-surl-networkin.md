---
id: BL-3104
title: Serve ECH on TLS listeners from a key file in Surl.Networking
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3103]
touches: [Foundation/Surl.Networking.UnitLibrary/ServerTlsSettings.cs, Foundation/Surl.Networking.UnitLibrary/ServerTlsHandshake.cs, Foundation/Surl.Networking.UnitLibrary/ClientHelloPeek.cs, Foundation/Surl.Networking.UnitLibrary/EchKeyFileLoader.cs, Foundation/Surl.Networking.UnitLibrary/TlsFileLoadFailure.cs, Foundation/Surl.Networking.UnitLibrary/Surl.Networking.UnitLibrary.csproj, Foundation/Surl.Networking.UnitLibrary/CLAUDE.md, Foundation/Surl.Networking.UnitTests/ServerTlsHandshakeEchTests.cs, Foundation/Surl.Networking.UnitTests/EchKeyFileLoaderTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3104 — Serve ECH on TLS listeners from a key file in Surl.Networking

## Goal

`ServerTlsSettings` can hold ECH keys, loaded from a file or generated as ADR-0240 says, and TLS listeners serve ECH with them.

## Context

Part of BL-3089; BL-3103 finished the handshake. `ServerTlsHandshake.AuthenticateAsync` uses `SslStream` for most
platforms: with ECH keys set, a ClientHello carrying `encrypted_client_hello` must go to the hand-built
`Tls13ServerStream` on every platform (`ClientHelloPeek.cs`). The loader is `EchKeyFileLoader.cs`, beside
`ServerCertificateFileLoader`; failures use `TlsFileLoadException`. QUIC is as ADR-0240 says (a follow-up task if it
needs `Surl.Quic`).

## Acceptance criteria

- [x] `ServerTlsHandshakeEchTests` completes an ECH handshake over in-memory streams whether or not `ITls13Support` says `SslStream` lacks TLS 1.3.
- [x] A hello without the extension, and every hello when no keys are set, takes the same path as before.
- [x] `EchKeyFileLoaderTests` loads the ADR-0240 format and gives a `TlsFileLoadException` for a missing, unreadable, malformed or mismatched file.
- [x] A generated key, if ADR-0240 allows one, takes its randomness from an injected source and yields a usable `ECHConfigList`.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Networking.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- `EchKeyFileLoader`, `ThrowawayEchKey`, `ServerTlsSettings.EchKeys` and the routing in `ServerTlsHandshake`. 899 Networking tests pass, coverage 100/100, no failing member.
- `DescribeTlsFileFailure` has no case for `EchKeyUnusable` yet: BL-3106 composes the loader and adds ADR-0240's message.
- QUIC is BL-3136. Nothing sets `EchKeys` until BL-3106.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. TLS listeners serve ECH with keys from an RFC 9934 file or a generated one set in ServerTlsSettings.EchKeys
