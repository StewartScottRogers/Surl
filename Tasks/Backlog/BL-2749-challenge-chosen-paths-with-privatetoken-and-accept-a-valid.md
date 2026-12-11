---
id: BL-2749
title: Challenge chosen paths with PrivateToken and accept a valid token on the HTTP server
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2748]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2749 — Challenge chosen paths with PrivateToken and accept a valid token on the HTTP server

## Goal

With ADR-0224's origin opt-in, a request to a chosen path without a valid token is answered `401` with `WWW-Authenticate: PrivateToken challenge=..., token-key=...`. A request with `Authorization: PrivateToken token=...` for one of its challenges, signed by the configured issuer key, is served. A token already spent is refused.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. In the repro today, `surl` "never answers with a `PrivateToken` challenge, so curl gets the file at once". ADR-0224 (BL-2745) gives the challenge's fields and the exact answers, and BL-2747 has the checks.

The issuer's public key comes from the issuer configured in the same instance, or from a key file, as ADR-0224 decides. Spent token nonces are a per-instance set that reset clears.

Oracle: specification (ADR-0210): RFC 9577 sections 2.1 and 2.2.

## Acceptance criteria

- [ ] A `GET` of a chosen path without a token gets `401` and the challenge, matching ADR-0224's value byte for byte (a test).
- [ ] The same `GET` with a token issued in the test for that challenge is served `200`, and a second use of the token is refused (tests).
- [ ] A token for another challenge or another key is refused with a fresh challenge (tests).
- [ ] Paths not chosen are served as before (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
