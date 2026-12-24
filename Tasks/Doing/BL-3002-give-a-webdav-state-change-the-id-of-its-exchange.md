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
completed:
---
# BL-3002 — Give a WebDAV state change the ID of its exchange

## Goal

A test can tie a WebDAV lock or property change to the request that made it.

## Context

Found by BL-2991 by reading the code: `WebDavState.Changed` carries a `WebDavStateChange` with no exchange, and `WebDavStoreRegistration` publishes it with a null `ExchangeId`. Changes made by the test or by expiry stay null.

## Acceptance criteria

- [ ] A named test that failed before the fix shows a `PROPPATCH` and a `LOCK` recording store changes with the ID of their exchange.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
