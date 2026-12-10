---
id: BL-2553
title: Move the store registry and description types to Composition.Stores
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2552]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests]
requirement: none
created: 2026-12-10
completed:
---
# BL-2553 — Move the store registry and description types to Composition.Stores

## Goal

The store registry and description types live in Surl.Composition.Stores, with their tests, and Composition references Stores.

## Context

Plan C2 (section 3), S1 in section 2.2. Types: StoreRegistry, StoreDescription, StoreRegistrationException, StoreOrdering, BuiltInStoreOrder, StoreFolderNames, SameNameStores, StoreLoadWalk, DelegateStoreAdapter, AdditionalStore, LoadedServiceStore, ServiceState, ServiceStateLoadException, StoresSavedWhenDisposed, TakenSnapshot, ComposedSnapshot only as far as the registry needs them (the later tasks C3 to C5 move the rest; the exact subset is chosen first and listed in Notes). Moved with `git mv` to keep blame. Cross-boundary members become public with XML docs; InternalsVisibleTo (AOT-safe) only for Composition.UnitTests. Risk (section 3): internal members crossing the boundary; list them first, and if more than about 30, split the task. Freeze `Application/Surl.Composition.*` (plan section 5, Tasks/Freeze.md). Depends on BL-2552.

## Acceptance criteria

- [ ] The listed types and their tests are in the Stores projects, namespaces match folders, and the old copies are gone.
- [ ] `dotnet build Surl.slnx -warnaserror` is clean and Comp and Stores fast tests pass.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` and `-Library Surl.Composition.Stores.UnitLibrary` (full assembly names) both show 100% line and branch coverage, complexity 10 or under, CRAP 30 or under.
- [ ] `ProtocolIsolationTests` pass.
- [ ] The list of internal members that crossed the boundary is in Notes.

## Notes

Freeze area: `Application/Surl.Composition.*`. Add these lines to Tasks/Freeze.md when starting the chain (allowing BL-2553 to BL-2557 through); BL-2557 removes them.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
