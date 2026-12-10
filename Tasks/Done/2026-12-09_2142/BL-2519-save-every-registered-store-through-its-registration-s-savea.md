---
id: BL-2519
title: Save every registered store through its registration's SaveAsync
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2512]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: none
created: 2026-12-09
completed: 2026-12-09
---
# BL-2519 — Save every registered store through its registration's SaveAsync

## Goal

A store that keeps files under `--directory`, a test's own store included, is saved through its registration's
`SaveAsync` when ADR-0200 says stores are saved, so no store has to hold on to the folder `LoadAsync` gave it.

## Context

- ADR-0200 decision 3 gives `ISurlStore` both `LoadAsync` and `SaveAsync` over an `IStoreFolder`.
- Nothing in the composition calls `SaveAsync` today: the built-in stores save themselves through the file systems
  their loaders kept, and `ComposedStoreRegistration.SaveAsync` does nothing. Found by BL-2495, which documents
  this as a limitation in `Documentation/Wiki/Surl-As-A-Stand-In.md`.
- Depends on BL-2512, which makes every store load through its registration.

## Acceptance criteria

- [x] The composition calls each registered store's `SaveAsync` at the points ADR-0200 names (read the ADR; if it
      names none, record the decision in an ADR amendment marked "Decided by Claude under Stewart's delegation").
- [x] A test's own store registered through `AdditionalStores` is saved to `.surl/<name>` under `--directory` and
      loaded back by a second start.
- [x] Every built-in store's on-disk behaviour is unchanged: the existing `--directory` tests pass unchanged.
- [x] The limitation sentence in `Documentation/Wiki/Surl-As-A-Stand-In.md` is removed.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 0 failing members.

## Notes

- No upstream curl measurement applies: no wire byte or message changes.
- Stand-in: a test suite's own store persists across restarts like a built-in one.

## Log

- 2026-12-09: Created by the coordinator from BL-2495's report.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered. Stores save at the stop of ServeAsync (ADR-0200 amendment); Measure-CodeQuality Surl.Composition.UnitLibrary 0 failing, 100/100; 83 test projects green.
- 2026-12-09: Doing -> Done. Every registered store is saved through its SaveAsync when serving stops, and a second start loads it back
