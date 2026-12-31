---
id: BL-3101
title: Read ECH configurations and the encoded inner ClientHello in Surl.Tls13
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3100]
touches: [Cryptography/Surl.Tls13.UnitLibrary/EchConfig.cs, Cryptography/Surl.Tls13.UnitLibrary/EchConfigList.cs, Cryptography/Surl.Tls13.UnitLibrary/EncodedClientHelloInner.cs, Cryptography/Surl.Tls13.UnitLibrary/TlsExtensionType.cs, Cryptography/Surl.Tls13.UnitLibrary/CLAUDE.md, Cryptography/Surl.Tls13.UnitTests/EchConfigTests.cs, Cryptography/Surl.Tls13.UnitTests/EncodedClientHelloInnerTests.cs, Cryptography/Surl.Tls13.UnitLibrary/EchCipherSuite.cs, Cryptography/Surl.Tls13.UnitLibrary/EchConfigExtension.cs, Cryptography/Surl.Tls13.UnitLibrary/EchConfigContents.cs, Cryptography/Surl.Tls13.UnitLibrary/EchOuterClientHello.cs, Cryptography/Surl.Tls13.UnitLibrary/EchClientHelloExtension.cs, Cryptography/Surl.Tls13.UnitTests/EchClientHelloExtensionTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3101 — Read ECH configurations and the encoded inner ClientHello in Surl.Tls13

## Goal

`Surl.Tls13` reads and writes `ECHConfig` and `ECHConfigList`, reads the `encrypted_client_hello` extension, and rebuilds the inner ClientHello from its encoded form.

## Context

Part of BL-3089; ADR-0240 decides the choices. No cryptography here (BL-3102 opens the payload). New files
`EchConfig.cs`, `EchConfigList.cs`, `EncodedClientHelloInner.cs`; add the extension types to `TlsExtensionType.cs`. The
rebuild covers `ech_outer_extensions`, the empty session ID and padding, per the ECH specification ADR-0240 names.
Fixtures: `Surl.Tls13.UnitTests/Fixtures/Ech`.

## Acceptance criteria

- [x] `EchConfigTests` round-trips an `ECHConfigList`, reading the one in the ADR-0240 fixtures.
- [x] The outer extension of curl 8.21.0's recorded `--ech hard` ClientHello is read into its suite, `config_id`, `enc` and payload.
- [x] `EncodedClientHelloInnerTests` rebuilds an inner ClientHello with and without `ech_outer_extensions`.
- [x] Each malformed case the specification names throws `TlsAlertException` with its alert (bad lengths, non-zero padding, outer extensions missing, repeated or out of order).
- [x] `Measure-CodeQuality.ps1 -Library Surl.Tls13.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- `encrypted_client_hello` is read by `EchClientHelloExtension` (tested in `EchClientHelloExtensionTests`, the recorded curl offer included); the public types have their own files, so `touches` grew.
- `EncodedClientHelloInner.Rebuild(encoded, outer)` returns the inner `ClientHello` and its handshake message for BL-3102's transcript, and already makes the RFC 9849 section 7.1 checks (inner-type extension present, nothing at TLS 1.2 or below).
- A non-empty session ID in the encoded form is overwritten by the outer one, as section 5.1 says; it is not a named fault.
- `Measure-CodeQuality.ps1 -Library Surl.Tls13.UnitLibrary`: 0 failing members; `Surl.Tls13.UnitTests` 280 passed.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Surl.Tls13 reads and writes ECHConfigList, reads encrypted_client_hello and rebuilds the inner ClientHello
