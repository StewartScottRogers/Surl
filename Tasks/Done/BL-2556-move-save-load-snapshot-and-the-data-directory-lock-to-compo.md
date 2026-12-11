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
completed: 2026-12-10
---
# BL-2556 — Move save, load, snapshot and the data directory lock to Composition.Stores

## Goal

Save, load, snapshot, restore and the data directory lock live in Surl.Composition.Stores.

## Context

Plan C5 (section 3), S1 in section 2.2: ServiceState, ServiceStateLoadException, StoreLoadWalk, TakenSnapshot, ComposedSnapshot, StoresSavedWhenDisposed, DataDirectoryLock, DataDirectoryLockOutcome, DataDirectoryProbe, ContentFileSystemStoreFolder, with their tests (any of these already moved by BL-2553 are skipped, noted). The Integration save and load tests must also run locally, because they are slow and excluded from the fast suite. Depends on BL-2555.

## Acceptance criteria

- [x] The listed types and their tests are in the Stores projects; none remain in Composition.
- [x] `dotnet build Surl.slnx -warnaserror` is clean and Comp and Stores fast tests pass.
- [x] The Integration save and load tests (`TestCategory=Integration`) were run locally and pass; result in Notes.
- [x] `Measure-CodeQuality.ps1 -Library` for Surl.Composition.UnitLibrary and Surl.Composition.Stores.UnitLibrary (full assembly names) show 100% line and branch coverage, complexity 10 or under, CRAP 30 or under.
- [x] `ProtocolIsolationTests` pass.

## Notes

Freeze area: `Application/Surl.Composition.*` (Tasks/Freeze.md, see BL-2553).

### Delivered (BL-2556)

Moved with `git mv` to `Surl.Composition.Stores` (namespace `Surl.Composition.Stores`): `StoresSavedWhenDisposed`, `DataDirectoryLock`, `DataDirectoryLockOutcome`, `DataDirectoryProbe`; tests `DataDirectoryProbeTests` and `DataDirectoryLockTests` (its one test that composes a start, `ComposeAsync_AFolderHeldAsAWritableShareOrAsTheDirectory_RefusesTheOtherWith124`, stays in Composition.UnitTests as `DataDirectoryLockComposeTests`). New `StoresSavedWhenDisposedTests` in Stores.UnitTests. The rest of the listed types (ServiceState, ServiceStateLoadException, StoreLoadWalk, TakenSnapshot, ComposedSnapshot, ContentFileSystemStoreFolder) moved in BL-2553 and BL-2555.
Crossed: `StoresSavedWhenDisposed` internal to public (ComposedServing calls it). The three DataDirectory types were already public and stay so (surl, Surl.Api and the start take them as seams). Nothing could be narrowed. Using lines added in Api, Composition, Console and their tests (31 files).
Surl.Api public surface: reflection listing of every public and protected member (968 lines, types, bases, interfaces, parameter and return types with assemblies) at master 4166e1e34 and at this build: identical.
Integration: Surl.Console.UnitTests 6 passed, Surl.Mcp.UnitTests 2 passed (Composition, Stores and Api have none); the restart-over-the-data-directory tests in Surl.Conformance.UnitTests (ParallelSurlProcessesTests, UpstreamCurlSharesMailAcrossSurlProtocolsTests, UpstreamCurlSharesTopicsAcrossSurlListenersTests, UpstreamCurlTalksToSurlOverMqttTests): 20 passed.
Measured (Measure-CodeQuality -Library): Surl.Composition.Stores.UnitLibrary, Surl.Composition.UnitLibrary, Surl.Api, Surl.Console: 0 failing members, 100% line and branch.
## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10 17:22: Lane work started (Sonnet, own worktree).
- 2026-12-10: Doing -> Done. Save, load, snapshot and the data directory lock now live in Surl.Composition.Stores; Api surface unchanged; Integration save and load tests pass
