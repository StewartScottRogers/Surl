---
id: BL-2745
title: Decide the Privacy Pass issuer and origin's design
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0224-the-privacy-pass-issuer-and-origin.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md, Documentation/Planning/Decisions/ADR-0002-mirror-the-curl-ports-project-map.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2745 — Decide the Privacy Pass issuer and origin's design

## Goal

ADR-0224 designs a Privacy Pass issuer and origin for token type 2 (publicly verifiable, Blind RSA) on the HTTP server:
- **Issuer.** It serves `/.well-known/private-token-issuer-directory` and signs `TokenRequest`s.
- **Origin.** It answers chosen paths `401` with `WWW-Authenticate: PrivateToken challenge=..., token-key=...` until a valid token for one of its challenges comes with the request.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. Waiting on it: `privacy-pass-answer-a-private-token-challenge` and its C# and agent twins. The report suggests `--privacy-pass-issuer` and `--require-private-token <path>`.

Hand-built pieces (root `CLAUDE.md`):
- `Cryptography/Surl.Cryptography.BlindRsa.UnitLibrary` (RFC 9474), with raw RSA via `BigInteger.ModPow` on the BCL's exported key parameters;
- `Protocols/Http/Surl.PrivacyPass.UnitLibrary` (the encodings), a horizontal library the HTTP server uses.

Oracle: specification (ADR-0210):
- RFC 9577 (the HTTP authentication scheme: `TokenChallenge`, the `PrivateToken` challenge and its `token-key`, the `Authorization: PrivateToken token=` redemption);
- RFC 9578 section 6 (type 2 issuance: `TokenRequest`, `TokenResponse`, the issuer directory, the public key encoding);
- RFC 9474 (RSABSSA-SHA384-PSS-Deterministic).

Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no `--privacy-pass`. It can still get the challenge, post a `TokenRequest` built by the test with `--data-binary`, and redeem with `-H`, and BL-2753 pins that.

## Acceptance criteria

- [x] `ADR-0224-the-privacy-pass-issuer-and-origin.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the two libraries and their ADR-0002 table rows;
  - the options' names and grammar;
  - the issuer key's source (a file, or generated from the seeded source; 2048-bit RSA as RFC 9578 requires);
  - the issuer request path;
  - whether issuer and origin may run in one instance.
- [x] The ADR decides the origin's rules: the challenge's `issuer_name`, `redemption_context` and `origin_info`; when a token is accepted (signature, challenge digest, key ID); whether tokens may be spent twice (no, with the remembered set cleared on reset); and the exact `401` answer.
- [x] Stand-in: what the event stream shows (challenge sent, token issued, token judged and why), determinism (seeded key and nonces), and the faults that apply.
- [x] The ADR names the `SurlServerOptions` reach, `start_server`'s reach and the `--aihelp` topic (`auth`, or ADR-0224's choice). `Documentation/Product/Requirements.md` gains the row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0224 decides the Privacy Pass issuer and origin: token type 2 now, BlindRsa and PrivacyPass libraries; type 1, the store and event filed as BL-2810 to BL-2812
