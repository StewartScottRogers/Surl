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
completed:
---
# BL-3137 — Show the ECH outcome and outer name on the TLS session

## Goal

A test can tell from an exchange whether ECH was offered and accepted, and which outer name the client sent.

## Context

Part of BL-3089; ADR-0240 decision 9. `TlsSession` gains the outcome (not offered, accepted, rejected; GREASE is rejected) and the outer SNI when accepted; `ServerName` stays the name the handshake ran on. Show both where the exchange's TLS session is recorded.

## Acceptance criteria

- [ ] `TlsSession` carries the outcome and outer name, set by `ServerTlsHandshake`, with tests for all three outcomes.
- [ ] The verbose log or recorded exchange names the outcome and the outer name.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
