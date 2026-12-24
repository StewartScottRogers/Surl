---
id: BL-3006
title: Give an OAuth 2.0 book change the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary, Protocols/Http/Surl.OpenIdProvider.UnitTests, Application/Surl.Composition.Stores.UnitLibrary/OAuth2StoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/OAuth2StoreOperationsTests.cs]
requirement: none
created: 2026-12-24
completed:
---
# BL-3006 — Give an OAuth 2.0 book change the ID of its exchange

## Goal

A test can tie an OAuth 2.0 client, token, code, device code or refresh token change at the OpenID provider to the request that made it.

## Context

Found by the search made in BL-3003: `OAuth2StoreRegistration.PublishChange` publishes every `OAuth2BookChange` with a null `ExchangeId`, including the changes a client's request causes (the token, authorization, device authorization and registration endpoints of `Surl.OpenIdProvider.UnitLibrary`). `OAuth2BookChange` carries no exchange. Seeding, reset, restore and expiry stay null.

## Acceptance criteria

- [ ] A named test that failed before the fix shows a token request recording its store changes with the ID of its exchange.
- [ ] A named test that failed before the fix shows the same for an authorization code, a device code and a client registration a request makes.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
