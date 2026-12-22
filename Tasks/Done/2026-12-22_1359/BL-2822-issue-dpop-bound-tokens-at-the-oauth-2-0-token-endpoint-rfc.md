---
id: BL-2822
title: Issue DPoP-bound tokens at the OAuth 2.0 token endpoint (RFC 9449 section 5)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2740, BL-2626]
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary, Protocols/Http/Surl.OpenIdProvider.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2822 — Issue DPoP-bound tokens at the OAuth 2.0 token endpoint (RFC 9449 section 5)

## Goal

The OAuth 2.0 token endpoint issues `token_type=DPoP` tokens bound to the proof key (`cnf.jkt`) when `--dpop-required` is on and the request carries a valid `DPoP` proof.

## Context

ADR-0223 decision 5. ADR-0211 (the provider, token endpoint, token book), BL-2740 (the resource side and the checker from BL-2739), BL-2626 (the token endpoint). The authorization server answers `400`, the resource server `401`; their nonce streams (`as`, `rs`) are separate.

## Acceptance criteria

- [x] A token request with one valid `DPoP` proof (method `POST`, the endpoint URL as `htu`, no `ath`) gets `"token_type":"DPoP"` and the token book records the key thumbprint as `jkt`; a JWT access token carries `"cnf":{"jkt":"..."}` (tests).
- [x] An invalid proof is `400` `{"error":"invalid_dpop_proof"}`; with nonces on and no valid nonce it is `400` `{"error":"use_dpop_nonce"}` with `DPoP-Nonce` from the `as` stream (tests).
- [x] A request with no `DPoP` header gets an unbound Bearer token; without `--dpop-required` the header is ignored (tests).
- [x] A public client's refresh token is bound to the key and the refresh proof must be by that key; a confidential client's is not (tests).
- [x] The `oauth2` store's `mint_token` takes an optional `jkt`, and `Surl.OpenIdProvider.UnitLibrary` references `Surl.Dpop.UnitLibrary` with its isolation-test row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. The token endpoint issues token_type DPoP bound to the proof key (cnf.jkt, public client refresh tokens), refuses invalid_dpop_proof and use_dpop_nonce, and issue_token takes jkt
