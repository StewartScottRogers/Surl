---
id: BL-2632
title: Publish the provider's discovery document and JWKS (OpenID Connect Discovery 1.0, RFC 8414)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2624, BL-2626]
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary, Protocols/Http/Surl.OpenIdProvider.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2632 — Publish the provider's discovery document and JWKS (OpenID Connect Discovery 1.0, RFC 8414)

## Goal

The provider answers two documents, each naming the endpoints and algorithms built so far:
- `GET /.well-known/openid-configuration` (and `/.well-known/oauth-authorization-server`) with its metadata;
- `GET` of its `jwks_uri` with its signing keys as a JWK Set.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 24 ("discovery, a JWKS"). ADR-0211 (BL-2623) is the design. `Surl.Jose` (BL-2624) writes the JWKs. BL-2626 made the HTTP server answer every path the provider claims, so only this library changes.

The signing key: the one ADR-0211 names. Until BL-2637 adds the option, generate it per start from the injected random source, so the same seed gives the same key.

Oracle: specification (ADR-0210).
- OpenID Connect Discovery 1.0 sections 3 and 4 (required members: `issuer`, `authorization_endpoint` once it exists, `token_endpoint`, `jwks_uri`, `response_types_supported`, `subject_types_supported`, `id_token_signing_alg_values_supported`).
- RFC 8414 sections 2 and 3.
- RFC 7517 section 5 (a JWK Set).

`issuer` is the listen URL the request arrived on, as section 4.3 requires the issuer to match.

## Acceptance criteria

- [x] The discovery document holds every member section 3 marks REQUIRED for what is built, and `token_endpoint` and `jwks_uri` resolve on the same listener (tests).
- [x] The JWK Set holds the public signing key only, never a private member (`d`, `p`, `q`) (a test).
- [x] The same random seed gives the same JWK Set (a test).
- [x] Both answers are `application/json` with `Cache-Control` as ADR-0211 decides (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: discovery and JWKS answer `Cache-Control: no-store`; the issuer is the listener's origin (never `Host`), fixed at the first request, or `--oauth2-issuer` (BL-2637); the seeded key makes the same JWKS and `kid`.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Discovery document and JWKS published by OpenIdProvider; library 100% covered; build clean, fast tests green
