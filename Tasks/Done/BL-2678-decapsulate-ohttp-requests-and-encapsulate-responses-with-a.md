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
completed: 2026-12-12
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

- [x] The key configuration written for Appendix A's key equals the appendix's bytes (a test).
- [x] Appendix A's encapsulated request opens to its Binary HTTP request (a test).
- [x] Appendix A's response, sealed with its response nonce, equals the appendix's encapsulated response (a test).
- [x] A key made from a seed is the same each run, and its response nonces repeat per label (tests).
- [x] An unknown key id, an unsupported KEM, KDF or AEAD, and a failed open are each a named result that the gateway maps to RFC 9458 section 5.2's answer (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0215 decisions 2, 5, 8 and 9: the key configuration has key id 1, KEM 0x0020 and both AEADs (0x0001, 0x0003), as Appendix A; named results UnknownKeyId, UnsupportedSuite, TruncatedMessage, OpenFailed, MalformedBinaryHttp and TooLarge; adds IOhttpRandom (cryptographic, and HMAC-SHA256 counter-mode seeded by --ohttp-seed, one stream per label) for the key and response nonces.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Done: RFC 9458 Appendix A key configuration, request open and response seal match byte for byte. Measured Surl.ObliviousHttp.UnitLibrary 100% line, 100% branch, worst CRAP 10. HpkeAeadCipher made public (response AEAD); BinaryHttpReader now accepts a known-length request ending after its control data (Appendix A's request).
- 2026-12-12: Doing -> Done. RFC 9458 Appendix A key configuration, request and response replay byte for byte; library measured 100% line and branch
