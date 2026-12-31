---
id: BL-3002
title: Give a WebDAV state change the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.WebDav.UnitLibrary, Protocols/Http/Surl.WebDav.UnitTests, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-3002 — Give a WebDAV state change the ID of its exchange

## Goal

A test can tie a WebDAV lock or property change to the request that made it.

## Context

Found by BL-2991 by reading the code: `WebDavState.Changed` carries a `WebDavStateChange` with no exchange, and `WebDavStoreRegistration` publishes it with a null `ExchangeId`. Changes made by the test or by expiry stay null.

## Acceptance criteria

- [x] A named test that failed before the fix shows a `PROPPATCH` and a `LOCK` recording store changes with the ID of their exchange.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

`WebDavStateChange` has an optional `ExchangeId`. The answerers pass `request.Caller.ExchangeId`, so `Surl.Protocol.Http` needed no change. `WebDavContentFollower` passes the content change's ID on. An expiry, a store operation and `ReleaseByToken` stay null; `DropTree` of the lock table now drops expired locks first, so an expired lock is never attributed to the request. Tests: the five `Publish_*` tests of `WebDavStoreOperationsTests` (all failed on a null ID before the fix) and `DropTree_OfAnExchange_NamesItForALiveLockAndNoExchangeForAnExpiredOne`. `Measure-CodeQuality.ps1 -Library Surl.WebDav.UnitLibrary,Surl.Composition.Stores.UnitLibrary`: 0 failing members (100% line and branch).

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Fixed; build and format clean, fast suite 40585 passed, 0 failed, 12 skipped.
- 2026-12-24: Doing -> Done. A WebDAV state change carries the ID of the request that made it
