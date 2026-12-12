---
id: BL-2740
title: Take a token only as Authorization: DPoP with a valid proof and challenge with DPoP-Nonce
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2739]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2740 — Take a token only as Authorization: DPoP with a valid proof and challenge with DPoP-Nonce

## Goal

With ADR-0223's opt-in, the HTTP server does the following:
- takes a configured token only as `Authorization: DPoP <token>` with a valid proof;
- answers a Bearer token `401` with `WWW-Authenticate: DPoP error="invalid_token"`;
- answers a bad proof `401` with `error="invalid_dpop_proof"`;
- with nonces on, answers a proof without the current nonce `401` with `error="use_dpop_nonce"` and a fresh `DPoP-Nonce`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 17. ADR-0223 (BL-2738) gives the exact answers, and BL-2739 built the checker. The token check today is the `--user :<token>` Bearer path; find it from `ConnectionBoundLogins` and the authentication calls in `HttpRequestAnswerer`. The opt-in arrives as constructor data; BL-2741 adds the option. Nonces come from the seeded random source and expire on the injected clock.

Oracle: specification (ADR-0210): RFC 9449 sections 7.1, 8, 9 and 12. BL-2744 pins pinned upstream curl 8.21.0's requests.

## Acceptance criteria

- [x] A request with `Authorization: DPoP <token>` and a valid proof is served `200` (a test).
- [x] A Bearer token, a missing proof, and a bad proof each get `401` with the `WWW-Authenticate` value ADR-0223 gives, checked byte for byte (tests).
- [x] With nonces on, the first request gets `use_dpop_nonce` and a `DPoP-Nonce`, and a retry with that nonce is served (a test).
- [x] A replayed proof is refused (a test).
- [x] Without the opt-in, Bearer works as before (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Built in Surl.Protocol.Http.UnitLibrary (DpopRequirement, DpopAuthenticationSession, HttpAuthenticationVerdict.ResponseFields); 24 tests in DpopServingTests; library measured 100% line, 100% branch, worst CRAP 10. Decisions in ADR-0223's Log.
- 2026-12-11: Doing -> Done. Resource side of ADR-0223 built: DPoP-only tokens, invalid_token / invalid_dpop_proof / use_dpop_nonce challenges, replay refused; library 100% line and branch
