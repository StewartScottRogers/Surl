---
id: BL-2678
title: Decapsulate OHTTP requests and encapsulate responses with a key configuration (RFC 9458 sections 3 and 4)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2676, BL-2677]
touches: [Protocols/Http/Surl.ObliviousHttp.UnitLibrary, Protocols/Http/Surl.ObliviousHttp.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2678 — Decapsulate OHTTP requests and encapsulate responses with a key configuration (RFC 9458 sections 3 and 4)

## Goal

`Surl.ObliviousHttp` does three things:
- writes a gateway's key configuration (`application/ohttp-keys`);
- opens a `message/ohttp-req` into its Binary HTTP request;
- seals a Binary HTTP response into `message/ohttp-res`.

All three use `Surl.Cryptography.Hpke`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 5. ADR-0215 (BL-2675) is the design. BL-2676 built HPKE and BL-2677 built Binary HTTP. The library gains a reference to `Surl.Cryptography.Hpke`, so its `ProtocolIsolationTests` row changes.

Oracle: specification (ADR-0210). The test vector is RFC 9458 Appendix A's complete example: the key configuration, the request, the encapsulated request, the response nonce and the encapsulated response. The response nonce comes from an injected random source, so the test can supply Appendix A's.

## Acceptance criteria

- [ ] The key configuration written for Appendix A's key equals the appendix's bytes (a test).
- [ ] Appendix A's encapsulated request opens to its Binary HTTP request (a test).
- [ ] Appendix A's response, sealed with its response nonce, equals the appendix's encapsulated response (a test).
- [ ] An unknown key id, an unsupported KEM, KDF or AEAD, and a failed open are each a named result that the gateway maps to RFC 9458 section 5.2's answer (tests).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
