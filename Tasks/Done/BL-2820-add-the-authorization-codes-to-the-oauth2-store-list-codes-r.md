---
id: BL-2820
title: Add the authorization codes to the oauth2 store: list_codes, reset and snapshot
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2634]
touches: [Application/Surl.Composition.Stores.UnitLibrary/OAuth2StoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/OAuth2StoreOperationsTests.cs, Protocols/Http/Surl.OpenIdProvider.UnitLibrary/OAuth2CodeBook.cs, Protocols/Http/Surl.OpenIdProvider.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2820 — Add the authorization codes to the oauth2 store: list_codes, reset and snapshot

## Goal

The `oauth2` store lists the outstanding authorization codes (`list_codes`). Its reset drops them, and its snapshot and restore keep them, as BL-2628 did for clients and tokens.

## Context

BL-2628 (b53405f9d) made OAuth 2.0 clients and tokens the `oauth2` store in `OAuth2StoreRegistration.cs`. It left `list_codes` out because no code book existed. BL-2634 (f2fedb6e3) then added `OAuth2CodeBook`, which keeps each code as a SHA-256 for 60 seconds on the injected clock, and `OAuth2CodeBook.List()`, which shows id, client, subject, scope and state, never the value. The store does not read the code book yet. So a test that resets the store between cases can find a code from the last case still redeemable, and a snapshot loses codes.

ADR-0211 names the store's code operations. Follow it, and BL-2628's hashing and event naming (`client/<id>/code/<code id>` or what ADR-0211's amendment says). A code's value never appears in a listing, event or snapshot.

## Acceptance criteria

- [x] `list_codes` lists outstanding codes without their values (a store operation test).
- [x] Reset drops every code. A code issued before a reset is refused with `invalid_grant` after it (test).
- [x] Snapshot and restore carry each code's hash and remaining lifetime. A restored code redeems once (test).
- [x] Code changes publish store events, and no event, listing or snapshot holds a code or verifier value (test).
- [x] `Surl.Composition.Stores.UnitLibrary` and `Surl.OpenIdProvider.UnitLibrary` stay at 100% line and branch coverage.

## Notes

Code book gained Changed, Snapshot and Restore; the store gained list_codes and code reset, snapshot and restore. A plain PKCE challenge is held as the S256 of the verifier, so no snapshot holds a verifier. Measured: Surl.OpenIdProvider.UnitLibrary 100% line and branch, 0 failing; Surl.Composition.Stores.UnitLibrary 100% line and branch, 0 failing, worst CRAP 9.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. oauth2 store lists authorization codes (list_codes); reset drops them, snapshot and restore carry hash and remaining lifetime, events never carry a value
