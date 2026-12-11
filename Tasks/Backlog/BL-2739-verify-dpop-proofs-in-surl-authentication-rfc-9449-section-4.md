---
id: BL-2739
title: Verify DPoP proofs in Surl.Authentication (RFC 9449 section 4.3)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2738, BL-2624]
touches: [Foundation/Surl.Authentication.UnitLibrary, Foundation/Surl.Authentication.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2739 — Verify DPoP proofs in Surl.Authentication (RFC 9449 section 4.3)

## Goal

`Surl.Authentication` has a DPoP proof checker. Given the `DPoP` field, the request method, the request URI, the access token, the expected nonce (if any) and the injected clock, it checks the following in RFC 9449 section 4.3's order and returns valid, or the named reason it is not:
- one proof;
- a JWS with `typ: dpop+jwt`;
- an allowed `alg` with a public `jwk` and a valid signature;
- `htm` and `htu` matching;
- `iat` within the window;
- `jti` unused;
- `ath` equal to the token's SHA-256;
- `nonce` when one is required.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 17. ADR-0223 (BL-2738) is the design, and `Surl.Jose` (BL-2624) verifies JWS and computes thumbprints. This task adds the reference and its `ProtocolIsolationTests` row as ADR-0223 allows. Remembered `jti` values live in a per-instance set that reset clears; no static state.

Oracle: specification (ADR-0210): RFC 9449 sections 4.2, 4.3 and 11.1 (replay). Test proofs are built in the test with the BCL's `ECDsa` and `RSA` from the RFC's claims, never taken from a client's output.

## Acceptance criteria

- [ ] A valid ES256 proof and a valid RS256 proof are each accepted (tests).
- [ ] Each failure is its own named reason: a missing or second proof, wrong `typ`, `alg: none` or a symmetric `alg`, a private key in `jwk`, a bad signature, mismatched `htm`, mismatched `htu` (compared without query and fragment, as section 4.3 says), stale or future `iat`, a reused `jti`, wrong `ath`, a missing or wrong `nonce` (tests).
- [ ] The key's RFC 7638 thumbprint is returned with a valid proof, so a token bound by `cnf.jkt` can be checked (a test).
- [ ] Reset forgets the remembered `jti` values (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
