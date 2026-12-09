---
id: BL-2484
title: Build ComposedStores from the store registry alone
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2475, BL-2479, BL-2480, BL-2481, BL-2482, BL-2483]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
---
# BL-2484 — Build ComposedStores from the store registry alone

## Goal

`ComposedStores` is built from the store registry alone and runs reset, snapshot and restore in BL-2468's derived
order. Adding a store needs no edit to `ComposedStores`, `ComposeStores` or any order list.

## Context

ADR-0200 decisions 3 and 4. Today `ComposedStores`' constructor takes `content`, `metadataIndex`, `mail`, `bus`,
`accounts`, `additionalRegistrations`, `ldapServer`, `redisKeyspace`, `dnsZones` and `proxyAccounts`.
`SurlServerComposition.Start.cs`' `ComposeStores`, `ControlledRedisKeyspace`, `ControlledDnsZones`,
`ControlledBrokerAndSessionStores` and `ControlledUploads` build the list in a hand-written order, and
`ComposedStores.StoreOrder` is a static list of four.

After BL-2479 to BL-2483 every store's behaviour lives in its registration. Change the constructor to take the
registry (plus `MaxSnapshotBytes` and the event publisher). Let the typed forwards find their store through it.
Register each conditionally held store (ADR-0158 Amendment 1, ADR-0124's 2026-11-27 table, "The instance holds it")
in the registry under the same conditions, and derive the order with BL-2468. Keep `StoreOrder` only if ADR-0200
says so.

## Acceptance criteria

- [ ] `ComposedStores`' constructor takes no per-store parameter, and `ComposedStores*.cs` holds no field of a concrete store type.
- [ ] `ComposeStores` in `SurlServerComposition.Start.cs` contains no store order: the order comes from the derived order.
- [ ] The existing order tests (`ComposedStoresTests` for the thirteen-store order and each conditional store's presence) pass unchanged.
- [ ] `wc -l Application/Surl.Composition.UnitLibrary/ComposedStores.cs` is at most 400.
- [ ] `dotnet build -warnaserror` is clean for the whole solution.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: no wire byte changes.
- Stand-in: this completes "never by editing a central switch" for the composition.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decisions 3 and 4 (BL-2460): the static `ComposedStores.StoreOrder` is removed; `RegisteredStoreOrder` stays and returns the order derived by `StoreOrdering`; each store is registered with its `isHeld` as today's conditions say.
