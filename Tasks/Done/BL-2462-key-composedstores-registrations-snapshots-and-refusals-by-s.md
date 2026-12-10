---
id: BL-2462
title: Key ComposedStores' registrations, snapshots and refusals by StoreName
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2461, BL-2498]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStoreRegistration.cs, Application/Surl.Composition.UnitLibrary/TakenSnapshot.cs, Application/Surl.Composition.UnitLibrary/ComposedSnapshot.cs, Application/Surl.Composition.UnitLibrary/ComposedStoreException.cs, Application/Surl.Composition.UnitLibrary/SameKindStoreRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.ChosenStores.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.AccountStores.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Content.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Mail.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Bus.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Accounts.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.ProxyAccounts.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.TlsSrpAccounts.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Keyspace.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Directory.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Zones.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Composition.UnitTests/AccountStoresTests.cs, Application/Surl.Composition.UnitTests/Amqp0ExchangeStoreTests.cs, Application/Surl.Composition.UnitTests/AzureStagedUploadStoreTests.cs, Application/Surl.Composition.UnitTests/ComposedStoresTests.cs, Application/Surl.Composition.UnitTests/ComposedStoresChosenStoresTests.cs, Application/Surl.Composition.UnitTests/ComposedStoresMailAgreementTests.cs, Application/Surl.Composition.UnitTests/DnsZoneStoreTests.cs, Application/Surl.Composition.UnitTests/KafkaBrokerStoreTests.cs, Application/Surl.Composition.UnitTests/LdapDirectoryStoreTests.cs, Application/Surl.Composition.UnitTests/Mqtt5SessionStoreTests.cs, Application/Surl.Composition.UnitTests/RedisKeyspaceStoreTests.cs, Application/Surl.Composition.UnitTests/S3UploadStoreTests.cs, Application/Surl.Composition.UnitTests/ServedStoresTests.cs, Application/Surl.Composition.UnitTests/ComposedStoresStoreNameTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2462 — Key ComposedStores' registrations, snapshots and refusals by StoreName

## Goal

`Surl.Composition` keys every store control by `StoreName`: registrations, `RegisteredStoreOrder`, the single-store
and chosen-set `ResetAsync`, `TakeSnapshotAsync` and `RestoreAsync`, `ComposedSnapshot.Stores`, `TakenSnapshot`
and `ComposedStoreException.Store`.

## Context

ADR-0200 decision 1. Files: `ComposedStoreRegistration.cs` (`StoreKind Store` becomes `StoreName`),
`TakenSnapshot.cs`, `SameKindStoreRegistrations.cs`, `ComposedStores.cs` and its partial files (BL-2498 split them
per store), `ComposedSnapshot.cs` and `ComposedStoreException.cs`. The twelve `*StoreRegistration.cs` classes keep
compiling through BL-2461's implicit conversion from `StoreKind` and need no edit; do not edit them, so the store
tasks that follow own them.

Keep the `StoreKind` overloads that `Surl.Api` and `ComposedControlTarget` call today, forwarding to the `StoreName`
ones; BL-2466 deletes them (ADR-0200 decision 1). So `ComposedControlTarget.cs` and every `Surl.Api` file compile
unchanged and stay out of this task. `ComposedSnapshot` gains `StoreNames` (`IReadOnlyList<StoreName>`, every store
in the order taken); its `Stores` stays `IReadOnlyList<StoreKind>` and lists only the built-in stores the snapshot
holds, because `Surl.Api`'s `SurlSnapshot.Stores` returns it and ADR-0200 decision 1 keeps that public member listing
the built-in stores (BL-2464 adds `SurlSnapshot.StoreNames` over `ComposedSnapshot.StoreNames`). `StoreOrder` and
`RegisteredStoreOrder` return `StoreName`s in the same order. Refusal texts stay byte-identical: a
`ComposedStoreException` message names the store by the same words as today.

Mind the tests: `CollectionAssert.Contains` and `DoesNotContain` compare boxed values, so a `StoreKind` looked for in
a `StoreName` list is never found and a `DoesNotContain` passes for the wrong reason. Every test file in `touches`
reads `RegisteredStoreOrder` or `ComposedStoreException.Store`; name the stores there by `StoreName`. Update the
sentences of `Application/Surl.Composition.UnitLibrary/CLAUDE.md` that say these members take or return `StoreKind`.

## Acceptance criteria

- [x] `ComposedStoreRegistration.Store`, `TakenSnapshot.Store`, `ComposedSnapshot.StoreNames`, `RegisteredStoreOrder` and `ComposedStoreException.Store` are typed `StoreName`. `grep -n "StoreKind" Application/Surl.Composition.UnitLibrary/ComposedStore*.cs` finds only the forwarding overloads, `ComposedSnapshot.Stores` (the built-in stores, for `Surl.Api`) and their XML docs.
- [x] The existing tests in `touches` pass with their expected orders and messages unchanged, rewritten only to name stores by `StoreName`; a test shows `ComposedSnapshot.Stores` leaves out a store with no `StoreKind` (a test-only registration named `calendar`) that `StoreNames` lists.
- [x] A new test shows `ResetAsync(StoreName, ...)` for a well-formed name the instance does not hold throws `ArgumentOutOfRangeException`, as `ResetAsync(StoreKind, ...)` does today.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, and the whole solution builds.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Composition.UnitLibrary`, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: no wire byte changes.
- Stand-in: reset, snapshot and restore become reachable for a store no enum names.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 1 (BL-2460): the `StoreKind` overloads kept on `ComposedStores` are a bridge only and BL-2466 deletes them; they are not published.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): depends on BL-2498 (the per-store partial files); touches narrowed from the two Composition projects to the files it edits, among them the 13 test files that read `RegisteredStoreOrder` or `ComposedStoreException.Store`, so BL-2467, BL-2468, BL-2471, BL-2499 and BL-2500 can run beside it; `ComposedControlTarget.cs` and the registration classes left out, since the bridge overloads and the implicit conversion keep them compiling; `ComposedSnapshot.Stores` stays `StoreKind` beside the new `StoreNames` so `Surl.Api` is not edited here. New tests go in `ComposedStoresStoreNameTests.cs`.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. ComposedStores keys registrations, snapshots and refusals by StoreName; StoreKind overloads forward
