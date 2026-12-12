---
id: BL-2738
title: Decide how the HTTP server takes DPoP-bound tokens
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622, BL-2623]
touches: [Documentation/Planning/Decisions/ADR-0223-the-http-server-takes-dpop-bound-tokens.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md, Documentation/Planning/Decisions/ADR-0002-mirror-the-curl-ports-project-map.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2738 — Decide how the HTTP server takes DPoP-bound tokens

## Goal

ADR-0223 decides a DPoP resource server (RFC 9449). With an opt-in, the HTTP server takes a token held by `--user :<token>`, or issued by the token endpoint, only as `Authorization: DPoP` with one valid `DPoP` proof. It refuses a Bearer token or a bad proof with `401` and the RFC's `WWW-Authenticate`, and demands a server nonce when the test asks.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 17. Waiting on it: `dpop-bind-a-token-to-a-key` and its C# and agent twins. A replayed proof refused serves the C# twin. In the repro, `Authorization: DPoP` is answered `401` because `surl` takes tokens only as Bearer.

ADR-0211 (BL-2623) is the OAuth 2.0 design, and its token endpoint may later issue DPoP-bound tokens (`token_type=DPoP`, `cnf.jkt`). This ADR decides whether that is in or later. Proofs are JWS; `Cryptography/Surl.Jose` (BL-2624) verifies ES256 and RS256 and computes RFC 7638 thumbprints. The ADR decides where proof checking lives (planning: `Foundation/Surl.Authentication`, with an ADR-0002 table row for its reference to `Surl.Jose`).

Oracle: specification (ADR-0210): RFC 9449 sections 4.2 and 4.3 (the proof's `typ: dpop+jwt`, `alg`, `jwk`, `jti`, `htm`, `htu`, `iat`, `ath`, `nonce`), 7.1 (the `DPoP` scheme), 8 and 9 (nonces) and 12 (`WWW-Authenticate` errors).

Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has `--oauth2-bearer` but no `--dpop`. A proof can still be sent with `-H`, and BL-2744 pins that.

## Acceptance criteria

- [x] `ADR-0223-the-http-server-takes-dpop-bound-tokens.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the opt-in's name (planning `--dpop-required`) and whether it may name a key thumbprint per token;
  - the algorithms accepted;
  - the `iat` window on the injected clock;
  - how long `jti` values are remembered;
  - the nonce opt-in and nonce lifetime;
  - where the checks live (with the ADR-0002 row).
- [x] The ADR gives the exact `401` answers: `WWW-Authenticate: DPoP error="invalid_token"`, `"invalid_dpop_proof"` or `"use_dpop_nonce"` with `algs`, and `DPoP-Nonce`.
- [x] Stand-in: what the event stream shows (the proof judged and why), that the remembered `jti` values are cleared on reset, determinism of nonces (seeded source), and the faults that apply.
- [x] The ADR names the `SurlServerOptions` member, `start_server`'s reach and the `auth` `--aihelp` topic. `Documentation/Product/Requirements.md` gains the row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0223 decides the HTTP server takes DPoP-bound tokens (RFC 9449); build tasks BL-2739 to BL-2744, BL-2822, BL-2823 filed
