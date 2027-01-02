---
id: BL-3137
title: Show the ECH outcome and outer name on the TLS session
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3104]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests, Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests, Foundation/Surl.Core.UnitLibrary, Foundation/Surl.Core.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3137 — Show the ECH outcome and outer name on the TLS session

## Goal

A test can tell from an exchange whether ECH was offered and accepted, and which outer name the client sent.

## Context

Part of BL-3089; ADR-0240 decision 9. `TlsSession` gains the outcome (not offered, accepted, rejected; GREASE is rejected) and the outer SNI when accepted; `ServerName` stays the name the handshake ran on. Show both where the exchange's TLS session is recorded.

## Acceptance criteria

- [x] `TlsSession` carries the outcome and outer name, set by `ServerTlsHandshake`, with tests for all three outcomes.
- [x] The verbose log or recorded exchange names the outcome and the outer name.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- `TlsSession.EchOutcome` and `EchOuterServerName`. The first record of every handshake but a TLS-SRP one is now read and replayed to `SslStream`, so the outcome is true on either stream (ADR-0240 Amendment 2).
- The handshake note of an implicit TLS listener names the outcome. QUIC sessions do not report it yet: filed as a follow-up.
- Measure-CodeQuality: 0 failing members in Protocol.Abstractions, Core and Networking.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. TlsSession carries the ECH outcome and outer name, and the implicit-TLS handshake note names them
