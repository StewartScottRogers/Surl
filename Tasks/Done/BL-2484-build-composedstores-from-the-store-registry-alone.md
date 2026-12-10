---
id: BL-2484
title: Build ComposedStores from the store registry alone
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2475, BL-2479, BL-2480, BL-2481, BL-2501, BL-2502, BL-2503, BL-2504, BL-2505]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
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

After BL-2479 to BL-2481 and BL-2501 to BL-2505 (BL-2482 and BL-2483 were split into those) every store's
behaviour lives in its registration, and BL-2498 split `ComposedStores` into per-store partial files of forwards. Change the constructor to take the
registry (plus `MaxSnapshotBytes` and the event publisher). Let the typed forwards find their store through it.
Register each conditionally held store (ADR-0158 Amendment 1, ADR-0124's 2026-11-27 table, "The instance holds it")
in the registry under the same conditions, and derive the order with BL-2468. Keep `StoreOrder` only if ADR-0200
says so.

## Acceptance criteria

- [x] `ComposedStores`' constructor takes no per-store parameter, and `ComposedStores*.cs` holds no field of a concrete store type.
- [x] `ComposeStores` in `SurlServerComposition.Start.cs` contains no store order: the order comes from the derived order.
- [x] The existing order tests (`ComposedStoresTests` for the thirteen-store order and each conditional store's presence) pass unchanged.
- [x] `wc -l Application/Surl.Composition.UnitLibrary/ComposedStores.cs` is at most 400, and every member of the per-store partial files (`ComposedStores.Content.cs`, `.Mail.cs`, `.Bus.cs`, `.Accounts.cs`, `.ProxyAccounts.cs`, `.TlsSrpAccounts.cs`, `.Keyspace.cs`, `.Directory.cs`, `.Zones.cs`) is a one-line forward to a registered store.
- [x] `dotnet build -warnaserror` is clean for the whole solution.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: no wire byte changes.
- Stand-in: this completes "never by editing a central switch" for the composition.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decisions 3 and 4 (BL-2460): the static `ComposedStores.StoreOrder` is removed; `RegisteredStoreOrder` stays and returns the order derived by `StoreOrdering`; each store is registered with its `isHeld` as today's conditions say.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): depends on the parts BL-2482 and BL-2483 were split into (BL-2501 to BL-2505) instead of the two parents. Kept whole-project Composition touches: changing the constructor reaches the nine test files that build `ComposedStores` directly. Criterion 4 gains the partial files, since after BL-2498 `ComposedStores.cs` alone is already short; the `redisKeyspace`, `dnsZones` and `ldapServer` fields that BL-2483 was to remove go here under criterion 1. No task but BL-2495 waits on this one now: BL-2487 and BL-2489 no longer do.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered. ComposedStores takes a StoreRegistry (plus MaxSnapshotBytes) and derives its order with StoreOrdering; StoreOrder removed; typed forwards find registrations via GetStore/FindHeld (new, with ComposedStoreRegistration.Subject as the Instance of keyspace/zones/directory). ComposeStores registers stores in the old sequence; the built-ins declare no Dependencies, so that sequence is the derived tie-break order. TLS-SRP accounts are now composed before ComposeStores (ComposeServing takes a factory) so they register in place. Measure-CodeQuality -Library Surl.Composition.UnitLibrary: 0 failing members.
- 2026-12-09: Doing -> Done. ComposedStores is built from the store registry alone and derives its reset order
