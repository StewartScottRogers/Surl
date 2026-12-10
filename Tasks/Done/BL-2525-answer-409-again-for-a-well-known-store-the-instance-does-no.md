---
id: BL-2525
title: Answer 409 again for a well-known store the instance does not hold on the control endpoint
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Control.UnitLibrary, Application/Surl.Control.UnitTests]
requirement: FR-060
created: 2026-12-09
completed: 2026-12-09
---
# BL-2525 — Answer 409 again for a well-known store the instance does not hold on the control endpoint

## Goal

The control endpoint answers a built-in store name the instance does not hold as it did before the refactor: a
`stores=` reset, snapshot or restore gets 409 `<Store>: This instance does not hold this store.`, and an event filter
by that store gets an empty list, not 400.

## Context

From the 2026-12-09 correctness review: `ControlStoreNames.cs:19, 28` `Find` now knows only `target.StoreNames` (the
held stores), not every built-in. On an instance with no `ldap` listen URL, `POST /v1/reset?stores=directory` changed
from 409 to 400 `query key stores must be one of ...`, and `GET /v1/events?store=keyspace` from an empty list to 400.
The Control `CLAUDE.md` still documents the 409, now unreachable. ADR-0195 decision 4 names the 409. Decided by the
coordinator under Stewart's delegation: restore the documented behaviour rather than change the contract.

## Acceptance criteria

- [x] `Find` accepts every well-known store name plus each custom name the instance holds; a name that is neither is still 400.
- [x] Tests: `stores=directory` on an instance without `ldap` answers 409 with the target's text, for reset, snapshot and
      restore; `GET /v1/events?store=keyspace` without `redis` answers 200 and an empty list; an unknown name answers 400.
- [x] The Control `CLAUDE.md` matches.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Control.UnitLibrary` reports 0 failing members.

## Log

- 2026-12-09: Created by the coordinator from the correctness review (finding 5).
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Find accepts StoreName.WellKnown plus held names; fake target refuses unheld stores with the composed target text; tests and Control CLAUDE.md updated. Measure-CodeQuality -Library Surl.Control.UnitLibrary: 0 failing members after final rebase; 83 test projects green.
- 2026-12-09: Doing -> Done. Control endpoint answers 409 / empty list again for a well-known store the instance does not hold
