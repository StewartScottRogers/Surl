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
completed: 2026-12-12
---
# BL-2749 — Challenge chosen paths with PrivateToken and accept a valid token on the HTTP server

## Goal

With ADR-0224's origin opt-in, a request to a chosen path without a valid token is answered `401` with `WWW-Authenticate: PrivateToken challenge=..., token-key=...`. A request with `Authorization: PrivateToken token=...` for one of its challenges, signed by the configured issuer key, is served. A token already spent is refused.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. In the repro today, `surl` "never answers with a `PrivateToken` challenge, so curl gets the file at once". ADR-0224 (BL-2745) gives the challenge's fields and the exact answers, and BL-2747 has the checks.

The issuer's public key comes from the issuer configured in the same instance, or from a key file, as ADR-0224 decides. Spent token nonces are a per-instance set that reset clears.

Oracle: specification (ADR-0210): RFC 9577 sections 2.1 and 2.2.

## Acceptance criteria

- [x] A `GET` of a chosen path without a token gets `401` and the challenge, matching ADR-0224's value byte for byte (a test).
- [x] The same `GET` with a token issued in the test for that challenge is served `200`, and a second use of the token is refused (tests).
- [x] A token for another challenge or another key is refused with a fresh challenge (tests).
- [x] Paths not chosen are served as before (a test).
- [x] A valid token for `/a` is refused at `/b` with a fresh challenge, a token refused for any reason does not burn its nonce, and a valid token at the 100,000 cap is `503` `private token memory full` (tests).
- [x] A route or `--add-header` rule cannot answer a chosen path without a token, and `error;path=` on a chosen path answers before the challenge and spends no token (tests).
- [x] The exchange log and trace dumps redact the value of `Authorization: PrivateToken` (a test following ADR-0182's pattern), and the same handler answers over HTTP/3 (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

The origin sits in PrivacyPassOriginHandler (outside the directory handler, inside the compression, cookie and response-field handlers): fault rule first, then the token, then everything past the faults as an anonymous caller (the login is never asked). Decisions are exchange-log notes; PrivacyPassEvent and the store are BL-2810's, the options BL-2750's. Measured: Surl.Protocol.Http.UnitLibrary 100% line, 100% branch, worst CRAP 10, 0 failing members. RFC 9577 sections 2.1, 2.2 read; ADR-0224 Log has the entry.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0224 (BL-2745): the challenge is a function of the request: `issuer_name` the Host authority in lower case (or `--privacy-pass-issuer-name`), `redemption_context` the SHA-256 of the path, `origin_info` the Host without port; the `401` is `WWW-Authenticate: PrivateToken challenge=<b64url>, token-key=<b64url>` with `Cache-Control: no-store`, text `private token required`, and the same for every refusal (reasons `malformed`, `wrong-type`, `unknown-key`, `wrong-challenge`, `bad-signature`, `already-spent` go to the event only, BL-2810). A path ending in `/` covers everything beneath it. The spent set is a class with a 100,000 cap; a valid token at the cap is `503` `private token memory full` and not served. The handler is after the faults and before the routes, chosen paths are exempt from `-u`, and the same handler is added in HTTP/3. `Authorization: PrivateToken` is redacted in the exchange log and trace dumps as `Bearer` is (ADR-0182). The store and event are BL-2810.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. A chosen path answers 401 with a PrivateToken challenge and serves a valid unspent token over HTTP/1.1, HTTP/2 and HTTP/3 (PrivacyPassOriginRequirement; options are BL-2750, event BL-2810)
