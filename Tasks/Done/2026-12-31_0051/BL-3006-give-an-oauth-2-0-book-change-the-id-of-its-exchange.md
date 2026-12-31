---
id: BL-3006
title: Give an OAuth 2.0 book change the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary, Application/Surl.Composition.Stores.UnitLibrary/OAuth2StoreRegistration.cs, Application/Surl.Composition.Stores.UnitLibrary/CLAUDE.md, Application/Surl.Composition.Stores.UnitTests/OAuth2StoreOperationsTests.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/OpenIdProviderHandler.cs]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-3006 — Give an OAuth 2.0 book change the ID of its exchange

## Goal

A test can tie an OAuth 2.0 client, token, code, device code or refresh token change at the OpenID provider to the request that made it.

## Context

Found by the search made in BL-3003: `OAuth2StoreRegistration.PublishChange` publishes every `OAuth2BookChange` with a null `ExchangeId`, including the changes a client's request causes (the token, authorization and device authorization endpoints of `Surl.OpenIdProvider.UnitLibrary`). `OAuth2BookChange` carries no exchange. Seeding, reset, restore and expiry stay null.

## Acceptance criteria

- [x] A named test that failed before the fix shows a token request recording its store changes with the ID of its exchange.
- [x] A named test that failed before the fix shows the same for an authorization code and a device code a request makes (no request registers a client at this provider; see Notes).
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

The task first named a client registration endpoint; the provider has none. Its clients are added by the options or a store operation only, so a client change keeps a null ID and `OAuth2ClientBook` is unchanged. `OpenIdProvider.AnswerAsync` takes the exchange ID and hands it through the endpoints and grants to the books. Tests: the three `Publish_*` tests of `OAuth2StoreOperationsTests` (all failed on a null ID before the fix). `Measure-CodeQuality.ps1 -Library Surl.OpenIdProvider.UnitLibrary,Surl.Composition.Stores.UnitLibrary,Surl.Protocol.Http.UnitLibrary`: 0 failing members.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Fixed; format and build clean, fast suite 40605 passed, 0 failed, 12 skipped.
- 2026-12-24: Doing -> Done. A request's OAuth 2.0 book changes carry its ID
