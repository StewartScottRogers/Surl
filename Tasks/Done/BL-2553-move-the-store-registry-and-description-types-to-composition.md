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
completed: 2026-12-10
---
# BL-2553 — Move the store registry and description types to Composition.Stores

## Goal

The store registry and description types live in Surl.Composition.Stores, with their tests, and Composition references Stores.

## Context

Plan C2 (section 3), S1 in section 2.2. Types: StoreRegistry, StoreDescription, StoreRegistrationException, StoreOrdering, BuiltInStoreOrder, StoreFolderNames, SameNameStores, StoreLoadWalk, DelegateStoreAdapter, AdditionalStore, LoadedServiceStore, ServiceState, ServiceStateLoadException, StoresSavedWhenDisposed, TakenSnapshot, ComposedSnapshot only as far as the registry needs them (the later tasks C3 to C5 move the rest; the exact subset is chosen first and listed in Notes). Moved with `git mv` to keep blame. Cross-boundary members become public with XML docs; InternalsVisibleTo (AOT-safe) only for Composition.UnitTests. Risk (section 3): internal members crossing the boundary; list them first, and if more than about 30, split the task. Freeze `Application/Surl.Composition.*` (plan section 5, Tasks/Freeze.md). Depends on BL-2552.

## Acceptance criteria

- [x] The listed types and their tests are in the Stores projects, namespaces match folders, and the old copies are gone.
- [x] `dotnet build Surl.slnx -warnaserror` is clean and Comp and Stores fast tests pass.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` and `-Library Surl.Composition.Stores.UnitLibrary` (full assembly names) both show 100% line and branch coverage, complexity 10 or under, CRAP 30 or under.
- [x] `ProtocolIsolationTests` pass.
- [x] The list of internal members that crossed the boundary is in Notes.

## Notes

Freeze area: `Application/Surl.Composition.*`. Add these lines to Tasks/Freeze.md when starting the chain (allowing BL-2553 to BL-2557 through); BL-2557 removes them.

### Delivered subset and the members that crossed the boundary (BL-2553)

Moved to `Surl.Composition.Stores` (namespace `Surl.Composition.Stores`): StoreRegistry, StoreDescription, StoreRegistrationException,
StoreOrdering, BuiltInStoreOrder, StoreFolderNames, SameNameStores, StoreLoadWalk, DelegateStoreAdapter, AdditionalStore,
LoadedServiceStore, ServiceState, ServiceStateLoadException, TakenSnapshot, and ContentFileSystemStoreFolder (StoreLoadWalk's
dependency, listed under C5). Tests moved: StoreRegistryTests, StoreOrderingTests, ContentFileSystemStoreFolderTests, and
CalendarTestStore (shared with Composition.UnitTests by a linked `Compile` item). Not moved, because they name `ComposedStores`
and stay with C4/C5: StoresSavedWhenDisposed, ComposedSnapshot.

Crossed (internal to public, with XML docs; 20 members, below the 30 that would split the task):
- types: StoreFolderNames, StoreOrdering, BuiltInStoreOrder, SameNameStores, StoreLoadWalk, DelegateStoreAdapter,
  LoadedServiceStore, TakenSnapshot (8);
- members: StoreRegistry.ServedContentName, StoreRegistry.AddBuiltIn, AdditionalStore.AddTo, StoreOrdering.DeriveResetOrder and
  DeriveLoadOrder, BuiltInStoreOrder.Before, StoreFolderNames.Mail, Ldap and RefusalFor, ContentFileSystemStoreFolder.FileSystem
  and RootPath (12).
Still internal (InternalsVisibleTo Stores.UnitTests and Composition.UnitTests only): ServiceStateLoadException,
StoreRegistrationException's constructor, BuiltInStoreOrder.IsOptional.

Seams made explicit: `IAdditionalStoreServices` (GetStore, AuthenticationPolicy, TimeProvider, Events) replaces
`ComposedProtocolServices` in `AdditionalStore.Create`/`AddTo`; `ComposedProtocolServices` implements it and `Surl.Api`'s
`SurlProtocolServices` takes it. `StoreFolderNames.Dns` and `LockFile` hold the two folder names the reserved list needed from
Composition's `DnsZoneFolderStore` and `DataDirectoryLock`, which now take their constants from there. Cref links to
`ComposedStores`, `ComposedSnapshot` and `ComposedStoreException` in moved docs became plain `<c>` text. Stores references Amqp0 and
Authentication besides the ADR's list. `ProtocolIsolationTests`: Composition may reference Stores; a new test pins that Stores
references no host, Cli or Composition.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10 16:35: Lane work started (Opus, own worktree); measured Stores and Composition at 100% line and branch, 0 failing members.
- 2026-12-10: Doing -> Done. The store registry and description types, their load walk and folder, and their tests now live in Surl.Composition.Stores; AdditionalStore takes IAdditionalStoreServices.
