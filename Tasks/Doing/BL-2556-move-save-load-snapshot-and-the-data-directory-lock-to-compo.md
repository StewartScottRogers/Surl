---
id: BL-2556
title: Move save, load, snapshot and the data directory lock to Composition.Stores
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2555]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests]
requirement: none
created: 2026-12-10
completed:
---
# BL-2556 — Move save, load, snapshot and the data directory lock to Composition.Stores

## Goal

Save, load, snapshot, restore and the data directory lock live in Surl.Composition.Stores.

## Context

Plan C5 (section 3), S1 in section 2.2: ServiceState, ServiceStateLoadException, StoreLoadWalk, TakenSnapshot, ComposedSnapshot, StoresSavedWhenDisposed, DataDirectoryLock, DataDirectoryLockOutcome, DataDirectoryProbe, ContentFileSystemStoreFolder, with their tests (any of these already moved by BL-2553 are skipped, noted). The Integration save and load tests must also run locally, because they are slow and excluded from the fast suite. Depends on BL-2555.

## Acceptance criteria

- [ ] The listed types and their tests are in the Stores projects; none remain in Composition.
- [ ] `dotnet build Surl.slnx -warnaserror` is clean and Comp and Stores fast tests pass.
- [ ] The Integration save and load tests (`TestCategory=Integration`) were run locally and pass; result in Notes.
- [ ] `Measure-CodeQuality.ps1 -Library` for Surl.Composition.UnitLibrary and Surl.Composition.Stores.UnitLibrary (full assembly names) show 100% line and branch coverage, complexity 10 or under, CRAP 30 or under.
- [ ] `ProtocolIsolationTests` pass.

## Notes

Freeze area: `Application/Surl.Composition.*` (Tasks/Freeze.md, see BL-2553).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
