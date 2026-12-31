---
id: BL-2990
title: List refresh_token in OpenID discovery when the token endpoint accepts it
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-2990 — List refresh_token in OpenID discovery when the token endpoint accepts it

## Goal

A client that reads the discovery document first knows it can refresh a token.

## Context

Surly's report 4 (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Surl-bug-report.md). Reproduced on preview.32 on 2026-12-24: with `--oauth2-public-client` and `--oauth2-redirect-uri`, `grant_types_supported` is `client_credentials`, `authorization_code` and the device code grant, although Surly finds that refresh tokens are issued and accepted. The list is made in `OpenIdDocumentEndpoint.GrantTypes`.

## Acceptance criteria

- [x] `grant_types_supported` lists `refresh_token` exactly when the token endpoint accepts that grant, with a test for each case.
- [x] Every other member of the discovery document is checked against what the endpoints accept, and any other gap is fixed or filed.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- The token endpoint accepts `refresh_token` exactly when it was given a refresh token book; any other case answers `unsupported_grant_type`. The composition gives one whenever an OpenID Connect option is on, never for client credentials alone. Discovery now takes its grant list from the endpoint itself.
- Other gaps fixed (ADR-0211 amendment): `response_types_supported` was `code` with no authorization endpoint; `response_modes_supported` and `request_uri_parameter_supported` were left to defaults that claim more than the endpoint takes; `scopes_supported` was in ADR-0211 but never written; `dpop_signing_alg_values_supported` was missing under `--dpop-required`. Every other member matched. No task filed.
- Six new tests failed before the fix.
- Coverage (Measure-CodeQuality.ps1, 2026-12-24): 100% line and branch, 0 failing members, for Surl.OpenIdProvider.UnitLibrary and Surl.Dpop.UnitLibrary.
- Built surl read with pinned upstream curl 8.21.0: with `--oauth2-public-client` and `--oauth2-redirect-uri` discovery lists `refresh_token` and a refresh request is answered `invalid_grant` for an unknown token; with `--oauth2-client` alone it is not listed and the request is `unsupported_grant_type`.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Fixed, measured and checked against pinned upstream curl.
- 2026-12-24: Doing -> Done. Discovery lists refresh_token exactly when the token endpoint accepts it; the other members that differed are fixed (ADR-0211 amendment).
