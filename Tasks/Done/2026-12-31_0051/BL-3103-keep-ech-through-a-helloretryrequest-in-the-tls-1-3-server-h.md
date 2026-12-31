---
id: BL-3103
title: Keep ECH through a HelloRetryRequest in the TLS 1.3 server handshake
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3102]
touches: [Cryptography/Surl.Tls13.UnitLibrary/TlsServerHandshake.cs, Cryptography/Surl.Tls13.UnitLibrary/EchServerDecryption.cs, Cryptography/Surl.Tls13.UnitLibrary/CLAUDE.md, Cryptography/Surl.Tls13.UnitTests/TlsServerHandshakeTests.EchRetry.cs, Cryptography/Surl.Tls13.UnitTests/UnitTestTlsClient.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3103 — Keep ECH through a HelloRetryRequest in the TLS 1.3 server handshake

## Goal

An ECH handshake that needs a HelloRetryRequest completes on the inner ClientHello.

## Context

Part of BL-3089; follows BL-3102 in `TlsServerHandshake.cs` and `EchServerDecryption.cs`. The second ClientHello reuses
the HPKE context with an empty `enc`, and the HelloRetryRequest carries its own confirmation (ECH specification, named
in ADR-0240).

## Acceptance criteria

- [x] `TlsServerHandshakeTests.EchRetry` completes an ECH handshake through a HelloRetryRequest.
- [x] The HelloRetryRequest confirmation matches the specification's derivation, computed independently by the test client.
- [x] A second hello that changes `config_id` or suite, sends a non-empty `enc`, drops the extension or does not open gets the specification's alert.
- [x] A rejected offer still goes through a HelloRetryRequest on the outer hello.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Tls13.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

RFC 9849 sections 7.1.1 and 7.2.1. `EchServerDecryption.OpenSecond` opens the second hello with the first one's HPKE context;
also touched `TlsKeySchedule.cs`, `TlsExtensions.cs` and `TlsServerHandshakeTests.Ech.cs` (its handshake_failure test is gone). Not measured
against upstream curl: BL-3107 does that.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. An ECH handshake completes through a HelloRetryRequest on the ClientHelloInner.
