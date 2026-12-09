---
id: BL-2464
title: Take StoreName in Surl.Api's store-set members, SurlSnapshot.Stores and SurlSeedRefusedException
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2462]
touches: [Application/Surl.Api, Application/Surl.Api.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
---
# BL-2464 — Take StoreName in Surl.Api's store-set members, SurlSnapshot.Stores and SurlSeedRefusedException

## Goal

`Surl.Api`'s public store members take and return `StoreName`, so a .NET test names any store, as ADR-0200's
compatibility decision allows.

## Context

ADR-0200 decision 1, ADR-0195 decision 8. Members: `SurlServer.ResetAsync`, `SnapshotAsync` and `RestoreAsync`
taking `IReadOnlyCollection<StoreKind>` (`Application/Surl.Api/SurlServer.cs`), `SurlSnapshot.Stores`
(`SurlSnapshot.cs`), `SurlEventQuery.Store` (`SurlEventQuery.cs`), `SurlSeedRefusedException.Store`
(`SurlSeedRefusedException.cs`), and the internal `ExchangeFacts` (`HashSet<StoreKind>`) and `SurlEventFacts`
store comparisons.

ADR-0200 decides whether the `StoreKind` forms stay beside the new ones (published package `Surly.Surl.Api`,
ADR-0187). Follow it. Existing tests written as `[StoreKind.Mail, StoreKind.Accounts]` must still compile and pass,
or ADR-0200 must say why not. Update XML docs and `Application/Surl.Api/CLAUDE.md` where they name `StoreKind`.

## Acceptance criteria

- [ ] `SurlServer`'s three set members, `SurlSnapshot.Stores`, `SurlEventQuery.Store` and `SurlSeedRefusedException.Store` use `StoreName`, as ADR-0200 states.
- [ ] Every existing test in `Surl.Api.UnitTests` passes unchanged, or changed only as ADR-0200's compatibility decision states.
- [ ] A new test shows `ResetAsync([new StoreName("calendar")])` (or ADR-0200's construction) on an instance without that store throws the exception ADR-0195 decision 8 names for a store not held.
- [ ] `dotnet build Application/Surl.Api -warnaserror` is clean and the whole solution builds.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Api`, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: the in-process test names its own store the same way as a built-in one.

## Log

- 2026-12-09: Created.
