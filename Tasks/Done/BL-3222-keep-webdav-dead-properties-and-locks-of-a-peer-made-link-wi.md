---
id: BL-3222
title: Keep WebDAV dead properties and locks of a peer-made link with its target
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.WebDav.UnitLibrary, Protocols/Http/Surl.WebDav.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3222 — Keep WebDAV dead properties and locks of a peer-made link with its target

## Goal

A dead property or write lock set on a peer-made link, or on its target, applies to both names, and deleting or moving the link leaves them with the target.

## Context

Found by reading the code in BL-3220; not reproduced. `ProppatchAnswerer`, `PropfindAnswerer`, the lock guard and `LOCK`/`UNLOCK` key `WebDavState` by the request path, so a property set through a link is not seen at the target, and a write through a link is not judged against a lock on the target (ADR-0213 decisions 6 and 7; ADR-0242 decision 8: a link is its target for HTTP).

## Acceptance criteria

- [x] A test sets a property through a link and finds it at the target, and one finds a `PUT` through a link refused with 423 while the target is locked.
- [x] `Measure-CodeQuality.ps1` reports no failing member for each library changed and the fast tests pass.

## Notes

- Reproduced first (15 WebDAV tests and one HTTP `PUT` test failed). State is now keyed by `WebDavPlace` through `ContentStore.RequestPathThroughPeerLinks`; rules in ADR-0242 amendment 2. Coverage of Content, WebDav and Protocol.Http: 100% line and branch, no failing member.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. WebDAV dead properties and locks of a peer-made link are kept with its target
