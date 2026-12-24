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
completed:
---
# BL-2990 — List refresh_token in OpenID discovery when the token endpoint accepts it

## Goal

A client that reads the discovery document first knows it can refresh a token.

## Context

Surly's report 4 (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Surl-bug-report.md). Reproduced on preview.32 on 2026-12-24: with `--oauth2-public-client` and `--oauth2-redirect-uri`, `grant_types_supported` is `client_credentials`, `authorization_code` and the device code grant, although Surly finds that refresh tokens are issued and accepted. The list is made in `OpenIdDocumentEndpoint.GrantTypes`.

## Acceptance criteria

- [ ] `grant_types_supported` lists `refresh_token` exactly when the token endpoint accepts that grant, with a test for each case.
- [ ] Every other member of the discovery document is checked against what the endpoints accept, and any other gap is fixed or filed.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
