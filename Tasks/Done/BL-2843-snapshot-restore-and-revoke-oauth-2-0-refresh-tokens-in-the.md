---
id: BL-2843
title: Snapshot, restore and revoke OAuth 2.0 refresh tokens in the oauth2 store
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2637]
touches: [Application/Surl.Composition.Stores.UnitLibrary/OAuth2StoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/OAuth2StoreOperationsTests.cs, Protocols/Http/Surl.OpenIdProvider.UnitLibrary/OAuth2RefreshTokenBook.cs, Protocols/Http/Surl.OpenIdProvider.UnitTests/OAuth2RefreshTokenBookTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2843 — Snapshot, restore and revoke OAuth 2.0 refresh tokens in the oauth2 store

## Goal

A snapshot of the `oauth2` store holds the refresh tokens with what remains of each lifetime, a restore gives them back, and a store operation revokes one by id.

## Context

BL-2636 built `OAuth2RefreshTokenBook` and BL-2637 composed it and made the `oauth2` store reset it and publish its `Changed` events (`client/<id>/refresh/<refresh id>`). Its snapshot, restore and a `revoke_refresh_token` operation remain (ADR-0211 decision 6, items 1 and 3). Model them on `OAuth2TokenBook.Snapshot`/`Restore` and `OAuth2StoreRegistration.RevokeToken`: a snapshot keeps only SHA-256 hashes and the remaining lifetime, never a value.

## Acceptance criteria

- [x] `OAuth2RefreshTokenBook` has `Snapshot` and `Restore`, tested in `OAuth2RefreshTokenBookTests`: a restored token redeems once, a spent or expired one stays so, and no value is held.
- [x] The `oauth2` store's snapshot and restore carry the refresh tokens (`OAuth2StoreOperationsTests`).
- [x] A `revoke_refresh_token` seed operation revokes one by id, refusing an unknown id, and publishes `Deleted`.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. oauth2 store snapshots, restores and revokes refresh tokens (revoke_refresh_token)
