---
id: BL-2739
title: Verify DPoP proofs in the new Surl.Dpop library (RFC 9449 section 4.3)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2738, BL-2624]
touches: [Protocols/Http/Surl.Dpop.UnitLibrary, Protocols/Http/Surl.Dpop.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs, Surl.slnx]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2739 — Verify DPoP proofs in the new Surl.Dpop library (RFC 9449 section 4.3)

## Goal

`Protocols/Http/Surl.Dpop.UnitLibrary` (new, with `.UnitTests`, referencing `Surl.Jose.UnitLibrary` only) has a DPoP proof checker. Given the `DPoP` field, the request method, the request URI, the access token, the expected nonce (if any) and the injected clock, it checks the following in RFC 9449 section 4.3's order and returns valid, or the named reason it is not:
- one proof;
- a JWS with `typ: dpop+jwt`;
- an allowed `alg` with a public `jwk` and a valid signature;
- `htm` and `htu` matching;
- `iat` within the window;
- `jti` unused;
- `ath` equal to the token's SHA-256;
- `nonce` when one is required.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 17. ADR-0223 (BL-2738) is the design, and `Surl.Jose` (BL-2624) verifies JWS and computes thumbprints. ADR-0223 decision 1 puts the checker in a new library, not `Surl.Authentication`, which no protocol server may reference; this task creates the project (use the new-project skill), adds it to `Surl.slnx` and adds its `ProtocolIsolationTests` row (`[Dpop] = [Jose]`, the OpenIdProvider row gains `Dpop` when BL-2822 uses it). Decision 3 gives the check order and reason names; decision 6 the nonce source; decision 8 `IDpopRandom`. Remembered `jti` values (SHA-256 of each, expiry `iat` plus the window, cap 10000 then `replay-set-full`) live in a per-instance `DpopReplaySet` that reset clears; no static state.

Oracle: specification (ADR-0210): RFC 9449 sections 4.2, 4.3 and 11.1 (replay). Test proofs are built in the test with the BCL's `ECDsa` and `RSA` from the RFC's claims, never taken from a client's output.

## Acceptance criteria

- [x] A valid ES256 proof and a valid RS256 proof are each accepted (tests).
- [x] Each failure is its own named reason: a missing or second proof, wrong `typ`, `alg: none` or a symmetric `alg`, a private key in `jwk`, a bad signature, mismatched `htm`, mismatched `htu` (compared without query and fragment, as section 4.3 says), stale or future `iat`, a reused `jti`, wrong `ath`, a missing or wrong `nonce` (tests).
- [x] `DpopNonceSource` makes 22-character base64url nonces from `IDpopRandom` (a cryptographic and an HMAC-SHA256 counter-mode seeded implementation, one stream per label `as` and `rs`), a nonce lives its lifetime on the fake `TimeProvider`, and the same seed gives the same nonces (tests). The `--dpop-alg` list restricts `alg`, an RSA key under 2048 bits is `weak-key`, and the replay set refuses at its cap (tests).
- [x] RFC 9449 sections 4.3, 5, 5.2, 8.2 and 12 marked unverified in ADR-0223 are read from the RFC text and the ADR's Log corrected where they differ.
- [x] The key's RFC 7638 thumbprint is returned with a valid proof, so a token bound by `cnf.jkt` can be checked (a test).
- [x] Reset forgets the remembered `jti` values (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: ADR-0223 (BL-2738) moved the checker from `Surl.Authentication` to a new `Surl.Dpop.UnitLibrary` (a protocol server may not reference Authentication); criteria and touches adjusted; added the nonce source, `IDpopRandom`, the algorithm list, key size and replay cap.
- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Built Surl.Dpop.UnitLibrary: 136 tests, measured 100% line and 100% branch with Measure-CodeQuality.ps1, CA1502 clean; RFC 9449 figures 2 and 13 replayed byte for byte; ADR-0223 Log amended (5.2 is client registration metadata, not refresh binding).
- 2026-12-11: Doing -> Done. Surl.Dpop.UnitLibrary built: proof checker, replay set, nonce source; 100% line and branch measured; ADR-0223 read against RFC 9449 text
