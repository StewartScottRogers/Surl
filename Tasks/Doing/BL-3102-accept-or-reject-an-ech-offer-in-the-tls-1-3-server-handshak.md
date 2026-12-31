---
id: BL-3102
title: Accept or reject an ECH offer in the TLS 1.3 server handshake
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3101]
touches: [Cryptography/Surl.Tls13.UnitLibrary/TlsServerHandshake.cs, Cryptography/Surl.Tls13.UnitLibrary/TlsServerHandshakeOptions.cs, Cryptography/Surl.Tls13.UnitLibrary/EchServerDecryption.cs, Cryptography/Surl.Tls13.UnitLibrary/TlsKeySchedule.cs, Cryptography/Surl.Tls13.UnitLibrary/TlsExtensions.cs, Cryptography/Surl.Tls13.UnitLibrary/Surl.Tls13.UnitLibrary.csproj, Cryptography/Surl.Tls13.UnitLibrary/CLAUDE.md, Cryptography/Surl.Tls13.UnitTests/TlsServerHandshakeTests.Ech.cs, Cryptography/Surl.Tls13.UnitTests/UnitTestTlsClient.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3102 — Accept or reject an ECH offer in the TLS 1.3 server handshake

## Goal

`TlsServerHandshake`, given ECH keys, completes a handshake on the inner ClientHello, or rejects the offer with `retry_configs`.

## Context

Part of BL-3089; ADR-0240 decides; BL-3101 parses. Add the keys to `TlsServerHandshakeOptions` (none by default), open
the payload with `Surl.Cryptography.Hpke` (new project reference) in `EchServerDecryption.cs`, send the accept
confirmation in `ServerHello.random`, and keep `ClientHello` and the transcript on the inner hello. The HelloRetryRequest
case is BL-3103: until then a hello needing one is handled as `Surl.Tls13/CLAUDE.md` will state.

## Acceptance criteria

- [ ] `TlsServerHandshakeTests.Ech` completes a handshake with a test client that offers ECH, and `ClientHello.ServerName` is the inner name.
- [ ] A test opens curl 8.21.0's recorded `--ech hard` ClientHello with the fixture key and gets the inner name curl asked for.
- [ ] An unknown `config_id`, an undecryptable payload and GREASE continue on the outer hello with the `retry_configs` ADR-0240 calls for.
- [ ] With no ECH keys every existing handshake test passes unchanged.
- [ ] The accept confirmation matches the specification's derivation in a test that computes it independently in `UnitTestTlsClient`.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Tls13.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
