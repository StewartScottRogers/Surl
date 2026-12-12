---
id: BL-2896
title: Publish DpopEvent TokenBound and TokenRefused token-expired from the provider
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2822, BL-2823]
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary, Protocols/Http/Surl.OpenIdProvider.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2896 — Publish DpopEvent TokenBound and TokenRefused token-expired from the provider

## Goal

The OAuth provider publishes `DpopEvent` `TokenBound` when it binds a token to a proof key, and a DPoP token the provider knows to be expired is refused with `token-expired` rather than `token-unknown`.

## Context

ADR-0223 decisions 5 and 7. BL-2823 defined `DpopEvent.TokenBound` and published the other actions from `DpopAuthenticationSession`; it can only say `token-unknown` for any refusal of the inner session because `HttpAuthenticationVerdict` does not tell expiry apart. BL-2822 adds the binding.

## Acceptance criteria

- [x] A token bound at the token endpoint publishes one `DpopEvent` with action `token_bound` and the key thumbprint, holding no token (tests).
- [x] A refusal of an expired DPoP token publishes `TokenRefused` with reason `token-expired` (tests).

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. DpopEvent token_bound is published when the token endpoint binds a token, and token_refused token-expired when an expired provider token is presented with a DPoP proof
