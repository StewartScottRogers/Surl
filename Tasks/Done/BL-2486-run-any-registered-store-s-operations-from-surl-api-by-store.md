---
id: BL-2486
title: Run any registered store's operations from Surl.Api by store and operation name
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2464, BL-2478, BL-2479, BL-2480]
touches: [Application/Surl.Api/SurlServer.StoreOperations.cs, Application/Surl.Api/SurlStoreDescription.cs, Application/Surl.Api/SurlStoreResult.cs, Application/Surl.Api/SurlStoreOperationRefusedException.cs, Application/Surl.Api.UnitTests/SurlServerTests.StoreOperations.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2486 — Run any registered store's operations from Surl.Api by store and operation name

## Goal

A .NET test lists a running `SurlServer`'s store operations and runs any of them by store and operation name through
the `SurlServer` members ADR-0200 names. The typed facades (`SurlServerMail`, `SurlServerFiles`, `SurlServerKeys`
and the rest) are unchanged.

## Context

ADR-0200 decision 5. Add the members to `SurlServer` in the new partial file `Application/Surl.Api/SurlServer.StoreOperations.cs`
(BL-2464 makes `SurlServer` partial; do not edit `SurlServer.cs`), forwarding to BL-2478's `ComposedStores` members.
Each new public type goes in its own new file. The built-in stores' operations exist once BL-2479 (content) and
BL-2480 (mail) are done, so the tests use those two stores; a test's own store reached through this member is
proven by BL-2494 once `SurlServerOptions.Stores` (BL-2476) exists. Map refusals to the
public exceptions ADR-0200 names, reusing `SurlSeedRefusedException`, `SurlReadRefusedException` and
`SurlNotFoundException` where it says so. The result type is the public one ADR-0200 gives. `Surl.Mcp` (BL-2487)
calls these members.

## Acceptance criteria

- [x] A test lists a running server's store operations (the `content` and `mail` operations among them, as `ComposedStores.DescribeStores` gives them) and runs the `content` store's `put_file`, `read_file` and `list_folder` through the generic member, asserting the results.
- [x] A test runs the built-in `mail` store's delivery operation through the generic member and reads the message back through `SurlServer`'s typed mail read, showing the two surfaces see one store.
- [x] Tests show an unknown store and an unknown operation throw `SurlNotFoundException`, a bad argument `ArgumentException` and a store refusal `SurlStoreOperationRefusedException`, each with ADR-0200's text.
- [x] `dotnet build Application/Surl.Api -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Api`, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: the same generic call serves a custom store and a built-in one.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): `IReadOnlyList<SurlStoreDescription> DescribeStores()` and `Task<SurlStoreResult> RunStoreOperationAsync(StoreName, string, IReadOnlyDictionary<string, StoreArgumentValue>?, CancellationToken)`; `SurlStoreResult.Json` is a `JsonElement`; unknown store or operation throws `SurlNotFoundException`, a bad argument `ArgumentException`, a store's refusal the new public `SurlStoreOperationRefusedException` (`Store`, `Operation`, `Refusal`); `SurlSeedRefusedException` is not reused by the generic member.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): depends on BL-2464 (partial `SurlServer`, `StoreName` members), BL-2478, BL-2479 and BL-2480 instead of BL-2476, so it starts once the content and mail operations exist rather than after the whole start-up chain. Criterion 1 now uses the built-in `content` store; the custom-store case (a store added through `SurlServerOptions.Stores`, seeded through this member) is BL-2494's step 1, which already depends on this task and BL-2476. Touches narrowed from the two `Surl.Api` projects to the new partial file, the three new public types and the new test file `SurlServerTests.StoreOperations.cs`. Do not edit `Application/Surl.Api/CLAUDE.md`; BL-2495 records these members there.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered. Measure-CodeQuality -Library Surl.Api: 0 failing members. Result type carries Store, Operation, Kind and Json; refusal message is '<store>: <operation> was refused: <refusal>'.
- 2026-12-09: Doing -> Done. Surl.Api DescribeStores and RunStoreOperationAsync run any registered store's operations by name
