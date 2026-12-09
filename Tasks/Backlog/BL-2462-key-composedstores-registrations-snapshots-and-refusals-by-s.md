---
id: BL-2462
title: Key ComposedStores' registrations, snapshots and refusals by StoreName
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2461]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
---
# BL-2462 — Key ComposedStores' registrations, snapshots and refusals by StoreName

## Goal

`Surl.Composition` keys every store control by `StoreName`: registrations, `RegisteredStoreOrder`, the single-store
and chosen-set `ResetAsync`, `TakeSnapshotAsync` and `RestoreAsync`, `ComposedSnapshot.Stores`, `TakenSnapshot`
and `ComposedStoreException.Store`.

## Context

ADR-0200 decision 1. Files: `ComposedStoreRegistration.cs` (`StoreKind Store` becomes `StoreName`),
`SameKindStoreRegistrations.cs`, `ComposedStores.cs`, `ComposedStores.ChosenStores.cs`,
`ComposedStores.AccountStores.cs`, `ComposedSnapshot.cs`, `ComposedStoreException.cs`, the twelve
`*StoreRegistration.cs` classes, and `ComposedControlTarget.cs`, which passes control-endpoint sets through.

Keep the `StoreKind` overloads that `Surl.Api` and `Surl.Control` call today, forwarding to the `StoreName` ones
through the conversion BL-2461 adds, until BL-2463 and BL-2464 move those callers. ADR-0200 says whether those
overloads stay after that. `StoreOrder` and `RegisteredStoreOrder` return `StoreName`s in the same order.
Refusal texts stay byte-identical: a `ComposedStoreException` message names the store by the same words as today.

## Acceptance criteria

- [ ] `ComposedStoreRegistration`, `TakenSnapshot`, `ComposedSnapshot.Stores` and `ComposedStoreException.Store` are typed `StoreName`. `grep -n "StoreKind" Application/Surl.Composition.UnitLibrary/ComposedStore*.cs` finds only the forwarding overloads and their XML docs.
- [ ] The existing `ComposedStoresTests`, `ComposedStoresChosenStoresTests` and `ComposedStoresMailAgreementTests` pass with their expected orders and messages unchanged, rewritten only to name stores by `StoreName`.
- [ ] A new test shows `ResetAsync(StoreName, ...)` for a well-formed name the instance does not hold throws `ArgumentOutOfRangeException`, as `ResetAsync(StoreKind, ...)` does today.
- [ ] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, and the whole solution builds.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Composition.UnitLibrary`, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: no wire byte changes.
- Stand-in: reset, snapshot and restore become reachable for a store no enum names.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 1 (BL-2460): the `StoreKind` overloads kept on `ComposedStores` are a bridge only and BL-2466 deletes them; they are not published.
