---
id: BL-2486
title: Run any registered store's operations from Surl.Api by store and operation name
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2476, BL-2478]
touches: [Application/Surl.Api, Application/Surl.Api.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
---
# BL-2486 — Run any registered store's operations from Surl.Api by store and operation name

## Goal

A .NET test lists a running `SurlServer`'s store operations and runs any of them by store and operation name through
the `SurlServer` members ADR-0200 names. The typed facades (`SurlServerMail`, `SurlServerFiles`, `SurlServerKeys`
and the rest) are unchanged.

## Context

ADR-0200 decision 5. Add the members to `SurlServer` (`Application/Surl.Api/SurlServer.cs`, or a new partial file as
`SurlServerMail.cs` and the others are), forwarding to BL-2478's `ComposedStores` members. Map refusals to the
public exceptions ADR-0200 names, reusing `SurlSeedRefusedException`, `SurlReadRefusedException` and
`SurlNotFoundException` where it says so. The result type is the public one ADR-0200 gives. `Surl.Mcp` (BL-2487)
calls these members.

## Acceptance criteria

- [ ] A test with a custom store registered through `SurlServerOptions.Stores` (BL-2476) lists its operations and runs its seed, read and list operations, asserting the results.
- [ ] A test runs the built-in `mail` store's delivery operation through the generic member and reads the message back through `SurlServer`'s typed mail read, showing the two surfaces see one store.
- [ ] Tests show an unknown store and an unknown operation throw `SurlNotFoundException`, a bad argument `ArgumentException` and a store refusal `SurlStoreOperationRefusedException`, each with ADR-0200's text.
- [ ] `dotnet build Application/Surl.Api -warnaserror` is clean.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Api`, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: the same generic call serves a custom store and a built-in one.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): `IReadOnlyList<SurlStoreDescription> DescribeStores()` and `Task<SurlStoreResult> RunStoreOperationAsync(StoreName, string, IReadOnlyDictionary<string, StoreArgumentValue>?, CancellationToken)`; `SurlStoreResult.Json` is a `JsonElement`; unknown store or operation throws `SurlNotFoundException`, a bad argument `ArgumentException`, a store's refusal the new public `SurlStoreOperationRefusedException` (`Store`, `Operation`, `Refusal`); `SurlSeedRefusedException` is not reused by the generic member.
