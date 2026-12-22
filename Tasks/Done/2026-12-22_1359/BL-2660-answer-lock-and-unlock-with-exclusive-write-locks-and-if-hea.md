---
id: BL-2660
title: Answer LOCK and UNLOCK with exclusive write locks and If headers (RFC 4918 sections 6, 9.10 and 9.11)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2657]
touches: [Protocols/Http/Surl.WebDav.UnitLibrary, Protocols/Http/Surl.WebDav.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2660 — Answer LOCK and UNLOCK with exclusive write locks and If headers (RFC 4918 sections 6, 9.10 and 9.11)

## Goal

The server handles locks:
- `LOCK` grants exclusive and shared write locks, with a lock token, a timeout on the injected clock, and `Depth`;
- `LOCK` with no body refreshes a lock;
- a write to a locked resource without the token in `If` is `423 Locked`;
- `UNLOCK` releases a lock.

`PROPFIND` reports `lockdiscovery` and `supportedlock`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 25 ("with LOCK/UNLOCK"). ADR-0213 (BL-2650) decides where locks live and that a reset drops them. BL-2657 built the write path.

Lock tokens are `urn:uuid:` values from the injected seedable random source, so a test gets the same token every run. If BL-2658 is already done, `MOVE` and `COPY` honour locks.

Oracle: specification (ADR-0210):
- RFC 4918 sections 6 (locking model) and 7 (write locks);
- sections 9.10 and 9.11, with the 9.10.7 and 9.11.2 examples;
- section 10.4 (the `If` header);
- section 10.5 (`Lock-Token`);
- section 10.7 (`Timeout`).

## Acceptance criteria

- [x] `LOCK` answers `200` with `lockdiscovery` and `Lock-Token`, a second exclusive `LOCK` is `423`, and a refresh extends the timeout on the injected clock (tests).
- [x] `PUT`, `DELETE` and `PROPPATCH` on a locked resource are `423` without the token, and succeed with `If: (<token>)` (tests).
- [x] `UNLOCK` with the token is `204`. With a wrong token it is `409` with `lock-token-matches-request-uri` (tests).
- [x] An expired lock no longer blocks a write (a test).
- [x] Two runs with the same random seed give the same lock tokens (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; tokens are urn:uuid: from IIdentifierRandom (--random-seed), timeouts up to 3600 s on TimeProvider (default 600), write locks only, a reset drops locks, a snapshot keeps them with absolute expiry; BL-2786 registers the store. Locks bind WebDAV writes only.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Built LockAnswerer, UnlockAnswerer, WebDavLockGuard, WebDavLockTable (WebDavState.Locks), If and Timeout readers, lockdiscovery and supportedlock in PROPFIND. Measured with Measure-CodeQuality.ps1: Surl.WebDav.UnitLibrary 100% line, 100% branch, 174 members, 0 failing, worst CRAP 9. PUT stays in the HTTP server: it calls WebDavLockGuard.RefusalOf; wiring is the dispatch task's. A descendant conflict is a plain 423, not section 9.10.6's 207.
- 2026-12-11: Doing -> Done. LOCK, UNLOCK, write locks, If header and lockdiscovery built; Surl.WebDav.UnitLibrary measured 100% line and branch
