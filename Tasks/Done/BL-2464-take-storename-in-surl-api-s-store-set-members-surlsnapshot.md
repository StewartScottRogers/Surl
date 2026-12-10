---
id: BL-2464
title: Take StoreName in Surl.Api's store-set members, SurlSnapshot.Stores and SurlSeedRefusedException
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2462]
touches: [Application/Surl.Api/SurlServer.cs, Application/Surl.Api/SurlServer.StoreNames.cs, Application/Surl.Api/SurlSnapshot.cs, Application/Surl.Api/SurlEventQuery.cs, Application/Surl.Api/SurlSeedRefusedException.cs, Application/Surl.Api/ExchangeFacts.cs, Application/Surl.Api/SurlEventFacts.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerTests.StoreNames.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2464 — Take StoreName in Surl.Api's store-set members, SurlSnapshot.Stores and SurlSeedRefusedException

## Goal

`Surl.Api` gains `StoreName` members beside its `StoreKind` ones, so a .NET test names any store, and nothing the
published `Surly.Surl.Api` package exposes is removed (ADR-0200 decision 1, "Compatibility").

## Context

ADR-0200 decision 1, ADR-0195 decision 8. Members: `SurlServer.ResetAsync`, `SnapshotAsync` and `RestoreAsync`
taking `IReadOnlyCollection<StoreKind>` (`Application/Surl.Api/SurlServer.cs`), `SurlSnapshot.Stores`
(`SurlSnapshot.cs`), `SurlEventQuery.Store` (`SurlEventQuery.cs`), `SurlSeedRefusedException.Store`
(`SurlSeedRefusedException.cs`), and the internal `ExchangeFacts` (`HashSet<StoreKind>`) and `SurlEventFacts`
store comparisons.

ADR-0200 decides the `StoreKind` forms stay (published package `Surly.Surl.Api`, ADR-0187). `SurlServer`'s three set
members gain `IReadOnlyCollection<StoreName>` overloads beside the `StoreKind` ones, which forward. `SurlSnapshot.Stores`
(`StoreKind`) stays and lists the built-in stores held; `SurlSnapshot.StoreNames` (`StoreName`) is new and lists every
store in the order taken. `SurlEventQuery.Store` (`StoreKind?`) stays beside the new `SurlEventQuery.StoreName`
(`StoreName?`); both given must both match. `SurlSeedRefusedException.Store` stays and gains `StoreName`. Existing
tests written as `[StoreKind.Mail, StoreKind.Accounts]` compile and pass unchanged. The internal `ExchangeFacts` and
`SurlEventFacts` move to `StoreName`. Update XML docs ("kept for compatibility; a store without a `StoreKind` is reached
through the `StoreName` members") and `Application/Surl.Api/CLAUDE.md` where they name `StoreKind`.

## Acceptance criteria

- [x] `SurlServer`'s three set members have `StoreName` overloads, and `SurlSnapshot.StoreNames`, `SurlEventQuery.StoreName` and `SurlSeedRefusedException.StoreName` exist, each beside the unchanged `StoreKind` member (a public-signature test or reflection-free compile test shows both forms).
- [x] Every existing test in `Surl.Api.UnitTests` passes unchanged.
- [x] A new test shows `ResetAsync([new StoreName("calendar")])` on an instance without that store throws the exception ADR-0195 decision 8 names for a store not held, and that a `StoreName` and a `StoreKind` overload reach the same store.
- [x] `dotnet build Application/Surl.Api -warnaserror` is clean and the whole solution builds.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Api`, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: the in-process test names its own store the same way as a built-in one.

## Log

- 2026-12-09: Created.
- 2026-12-09: Goal, Context and criteria rewritten for ADR-0200 (BL-2460): the StoreKind members stay and StoreName ones are added beside them.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): touches narrowed from the two `Surl.Api` projects to the files named in Context plus `SurlServer.StoreNames.cs` and the new test file `SurlServerTests.StoreNames.cs` (put every new test there). Make `SurlServer` a `partial` class and put the new `StoreName` overloads in `SurlServer.StoreNames.cs`, so BL-2486 can add its members in a partial file of its own without touching `SurlServer.cs`. `SurlSnapshot.StoreNames` reads `ComposedSnapshot.StoreNames` (BL-2462); `SurlSnapshot.Stores` keeps reading `ComposedSnapshot.Stores`, which BL-2462 keeps as the built-in stores. The dependency on BL-2462 stays: the new overloads call the `StoreName` overloads of `ComposedStores` that BL-2462 adds.
- 2026-12-09: Backlog -> Doing.

- 2026-12-09: Delivered. A collection expression of StoreKind members still resolves to the StoreKind overload (identity element conversion beats StoreKind to StoreName); proved by ResetSnapshotAndRestoreAsync_CollectionExpressionsOfStoreKindMembers_StillResolveToTheStoreKindOverloads. Surl.Api 100% line and branch, 0 failing.
- 2026-12-09: Doing -> Done. Surl.Api takes StoreName beside every StoreKind member; nothing removed
