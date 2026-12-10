---
id: BL-2475
title: Register a host's own stores through the AdditionalStores composition seam
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2473]
touches: [Application/Surl.Composition.UnitLibrary/SurlServerCompositionSeams.cs, Application/Surl.Composition.UnitLibrary/AdditionalStore.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Composition.UnitTests/SurlServerCompositionTests.AdditionalStores.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2475 — Register a host's own stores through the AdditionalStores composition seam

## Goal

A host can hand the composition its own stores through a new `SurlServerCompositionSeams.AdditionalStores`
input. Each joins the registry after the built-ins in its derived place, is loaded, reset, snapshotted and restored
with them, and is reachable by the host's own protocol servers through `GetStore<T>()`.

## Context

ADR-0200 decision 4. The model is `SurlServerCompositionSeams.AdditionalProtocolServers`
(`Application/Surl.Composition.UnitLibrary/SurlServerCompositionSeams.cs`, `AdditionalProtocolServer.cs`), which
`Surl.Api` uses for a test's own protocol servers (ADR-0124 decision 2). Add `AdditionalStores` with the
registration record ADR-0200 names (a `StoreName` and a factory over `ComposedProtocolServices`, or as decided).
Build the additional stores before the additional protocol servers, so those servers' `Create` can call
`GetStore<T>()`.

Refuse, with the exception and text ADR-0200 names, a name a built-in store has (registered or not), a name given
twice, and a dependency on a name no store registers. A custom store lives in memory unless `--directory` is given.
With `--directory` it loads and saves under `.surl/<name>`, and refuses reset, snapshot and restore as ADR-0200
states for stores on disk.

## Acceptance criteria

- [x] A test starts a composition with a test-only store `calendar` and a test-only protocol server whose `Create` gets it through `GetStore<T>()`, and shows the server holds the same instance.
- [x] A test shows a whole-instance reset and snapshot include `calendar` in its derived place, after the built-in stores when it declares no dependency, and that a snapshot restore puts it back.
- [x] Tests show `mail`, a duplicate custom name, and a dependency on `nope` each refused at start with ADR-0200's exception and text, and nothing bound.
- [x] A test with an in-memory data directory shows `calendar` loaded from `.surl/calendar` at start.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: what a custom store publishes is its own `StoreChangedEvent`s with its `StoreName` (BL-2466). Seeding by
  operation comes in BL-2478.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 4 (BL-2460): `record AdditionalStore(StoreName Name, Func<ComposedProtocolServices, ISurlStore> Create)`; refusals are `StoreRegistrationException : InvalidOperationException` (`Store`) with the texts `The store name 'mail' is a built-in store's.`, `The store 'calendar' is registered twice.`, `The store 'calendar' depends on 'nope', which no store registers.` and `The store 'calendar' was created with the name 'notes'.`; the factories run in list order after the built-ins and before any additional protocol server.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): touches narrowed from the two Composition projects to the seam, the new `AdditionalStore.cs`, the two start files (the registry walk BL-2473 builds and `ComposeStores`, which hands the created stores to `ComposedStores` as additional registrations until BL-2484 builds it from the registry), the project's `CLAUDE.md`, and the new test file `SurlServerCompositionTests.AdditionalStores.cs` (put every test there; add test-only store and server types as new files of their own, not in shared seams). `StoreRegistrationException` is BL-2468's and `ComposedProtocolServices.GetStore<T>()` BL-2473's. The dependency stays BL-2473 alone.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. A host's own stores register through SurlServerCompositionSeams.AdditionalStores: created after the built-ins, loaded, reset, snapshotted and restored with them, refused with ADR-0200's texts
