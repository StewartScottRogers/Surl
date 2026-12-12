---
id: BL-2635
title: Add the device authorization grant (RFC 8628) with approval a test controls
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2633, BL-2628]
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary, Protocols/Http/Surl.OpenIdProvider.UnitTests, Application/Surl.Composition.Stores.UnitLibrary/OAuth2StoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/OAuth2StoreOperationsTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2635 — Add the device authorization grant (RFC 8628) with approval a test controls

## Goal

The provider runs the device flow:
- it answers a device authorization request with `device_code`, `user_code`, `verification_uri` and `interval`;
- it answers token polls with `authorization_pending` and `slow_down` until a test approves or denies the code through the `oauth2` store, and then with tokens or `access_denied`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, items 16 and 24 ("the device flow"). ADR-0211 (BL-2623) names the store operations, for example `approve_device` and `deny_device`.

A stand-in cannot wait for a person, so approval is a store operation. Every host reaches it: `run_store_operation`, `RunStoreOperationAsync` and the control endpoint. It is published as a store change.

Oracle: specification (ADR-0210).
- RFC 8628 section 3.1 (request), 3.2 (response), 3.4 and 3.5 (polling and its errors: `authorization_pending`, `slow_down`, `access_denied`, `expired_token`), with `grant_type=urn:ietf:params:oauth:grant-type:device_code`.
- Section 6.1's user code character set.

Polling speed is judged on the injected clock.

## Acceptance criteria

- [x] A device authorization request gets the section 3.2 members, and the `user_code` uses the section 6.1 set (tests).
- [x] Polls before approval are `authorization_pending`, a poll faster than `interval` is `slow_down`, and a poll after expiry on the injected clock is `expired_token` (tests).
- [x] After `approve_device` (run through `OAuth2StoreOperationsTests`), the next poll gets tokens. After `deny_device`, it gets `access_denied`.
- [x] Approve and deny each publish a store change that names the user code, never a token.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: approval is the `approve_device` and `deny_device` store operations only; no HTTP approval form; `GET` of the verification URI answers a fixed text note; `slow_down` raises the interval by 5 s.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Device grant built and tested; Surl.OpenIdProvider.UnitLibrary and Surl.Composition.Stores.UnitLibrary measured at 100% line and 100% branch, complexity at most 10.
- 2026-12-11: Doing -> Done. Device authorization grant (RFC 8628) with approve_device and deny_device store operations built and tested; both libraries at 100% line and branch.
