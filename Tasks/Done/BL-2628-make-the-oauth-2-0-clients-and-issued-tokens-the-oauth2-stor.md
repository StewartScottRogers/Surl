---
id: BL-2628
title: Make the OAuth 2.0 clients and issued tokens the oauth2 store
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2627]
touches: [Application/Surl.Composition.Stores.UnitLibrary/OAuth2StoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/OAuth2StoreOperationsTests.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2628 — Make the OAuth 2.0 clients and issued tokens the oauth2 store

## Goal

The provider's clients and tokens are the `oauth2` store. A test can do all of the following through every host's generic store operations, with no new host code:
- add a client;
- list the tokens issued;
- revoke a token;
- reset to the clients given at start;
- snapshot and restore.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, items 16 and 24. This is the stand-in rule: seedable, resettable, observable (root `CLAUDE.md`). ADR-0211 (BL-2623) names the operations. ADR-0200 says how a store is registered, described as data and reached by every host. `ScriptedResponseStoreRegistration` (the `routes` store) is the nearest model.

Every change is published as a `StoreChangedEvent`:
- a token issued (`Seeded`, or the change ADR-0211 names);
- a client added;
- a token revoked;
- `Reset`;
- `Restored`.

A token's value is never published.

Oracle: specification (ADR-0210). The store holds state only.

## Acceptance criteria

- [x] `OAuth2StoreRegistration` describes the operations ADR-0211 names. `list_store_operations` lists them, and `run_store_operation` runs them (tests in `OAuth2StoreOperationsTests.cs`).
- [x] A token issued through the token endpoint publishes a store change that names the client and never the token (a test).
- [x] Reset drops every issued token and every runtime client, and keeps the clients given by the options (a test).
- [x] Snapshot and restore give back clients and tokens, with what remains of each token's lifetime (a test).
- [x] The store is held only by an instance with a provider, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` lists it.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

The operations list_codes, list_device_codes, approve_device and deny_device wait for the code and device books (BL-2634, BL-2635). Token store changes are named client/<id>/token/<id> so an event names the client (ADR-0211 amendment).

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: the operations are `add_client`, `remove_client`, `list_clients`, `issue_token`, `revoke_token`, `list_tokens`, `list_codes`, `list_device_codes`, `approve_device`, `deny_device`; store changes use existing `StoreChange` members with names `client/<id>`, `token/<id>`, `device/<user code>` (no new member). Values are kept as SHA-256 only, so a snapshot holds no usable secret.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. oauth2 store: add/remove/list clients, issue/revoke/list tokens, reset, snapshot, restore, events; Stores, Composition and OpenIdProvider at 100% line and branch
