---
id: BL-2624
title: Build the hand-built JOSE library Surl.Jose (JWS RS256 and ES256, JWK, RFC 7638 thumbprints)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2623]
touches: [Cryptography/Surl.Jose.UnitLibrary, Cryptography/Surl.Jose.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2624 — Build the hand-built JOSE library Surl.Jose (JWS RS256 and ES256, JWK, RFC 7638 thumbprints)

## Goal

`Cryptography/Surl.Jose.UnitLibrary` provides:
- base64url;
- JWS compact serialization, signed and verified, with RS256, PS256 and ES256;
- JWK public keys read and written for RSA and EC P-256;
- RFC 7638 JWK thumbprints.

The OpenID Connect provider and the DPoP check build on it.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, items 17 and 24. ADR-0211 (BL-2623) places the library.

Base class library only. Signatures come from `RSA` and `ECDsa` (ES256 in IEEE P1363 form), and JSON from `System.Text.Json` with source generation or `Utf8JsonWriter`/`JsonDocument`, never reflection, since everything here is AOT-compatible.

Oracle: specification. The test vectors are the published examples:
- RFC 7515 Appendix A.2 (RS256), with its RSA key and expected signature;
- RFC 7515 Appendix A.3 (ES256), verify only, since ECDSA is randomised;
- RFC 7638 section 3.1 (the thumbprint of its example key);
- RFC 7517 Appendix A (JWK examples).

## Acceptance criteria

- [x] The project and its `Surl.Jose.UnitTests` twin exist in `Cryptography/`, are listed in `Surl.slnx` under `/Cryptography/` in ordinal order, and have a `CLAUDE.md`. The library has its row in `ProtocolIsolationTests.HorizontalLibraries`.
- [x] RFC 7515 A.2's JWS is reproduced byte for byte from its key and payload, and verified (tests).
- [x] RFC 7515 A.3's JWS verifies, and a JWS that `Surl.Jose` signs with ES256 verifies with the BCL's `ECDsa` (tests).
- [x] RFC 7638 section 3.1's thumbprint `NzbLsXh8uDCcd-6MNwXF4W_7noWXFZAfHkxZsRGC9Xs` is reproduced (a test).
- [x] A malformed compact JWS, an unknown `alg`, `alg: none` and a bad signature are each refused with a named result, never an exception out of the library (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage, with complexity of 10 or less per method.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: adds `Surl.Jose.P256PublicPoint` (the public point of a private scalar by double-and-add over `BigInteger`, with a test against the RFC 7515 A.3 key), so a seeded provider can make the same P-256 key every run. Placement is `Cryptography/`.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Built Surl.Jose: Base64Url, Jws (RS256, PS256, ES256; refusals as JwsOutcome), JsonWebKey, P256PublicPoint (with IsOnCurve, so a JWK point off the curve is refused the same on every platform). RFC 7515 A.2 and A.3 and RFC 7638 3.1 vectors pass; library at 100% line and branch, 79 tests.
- 2026-12-11: Doing -> Done. Surl.Jose built; RFC 7515 A.2/A.3 and RFC 7638 3.1 vectors pass; 100% line and branch
