---
id: BL-2501
title: Describe the Redis keyspace's operations in its registration and forward ComposedStores' keyspace members to it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2478]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStores.Keyspace.cs, Application/Surl.Composition.UnitLibrary/RedisKeyspaceStoreRegistration.cs, Application/Surl.Composition.UnitTests/RedisKeyspaceStoreOperationsTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2501 — Describe the Redis keyspace's operations in its registration and forward ComposedStores' keyspace members to it

## Goal

The Redis keyspace registration describes its seed, read and list operations as data (`set_key`, `read_key`,
`list_keys`), and `ComposedStores`' keyspace members are one-line forwards to it.

## Context

Part of BL-2483's split (coordinator request 2026-12-09). ADR-0200 decision 5, ADR-0158 and its Amendment 1,
ADR-0164 decision 9. Sources: `ReadKey`, `ListKeys` and both `SeedKeyAsync` overloads in
`Application/Surl.Composition.UnitLibrary/ComposedStores.Keyspace.cs` (BL-2498 put them there); target
`RedisKeyspaceStoreRegistration.cs`. Arguments are the typed member's parameters in snake_case; `keepOnReset` is the
`Flag` argument `keep_on_reset`, a key is `Bytes`. A keyspace not held because no `redis` or `rediss` listen URL
serves it keeps today's answers (`NotFound`, an empty page, `InvalidOperationException` for a seed): the forward
finds no registration and answers as today.

The `redisKeyspace` field stays in `ComposedStores.cs` until BL-2484 removes every concrete store field. The typed
members keep their signatures, because `Surl.Api`, `ComposedControlTarget` and `Surl.Mcp` call them.
`SurlServerComposition.Start.cs` builds the list as `ISurlStore`s after BL-2469, so a different return type of
`RedisKeyspaceStoreRegistration.For` needs no edit there.

## Acceptance criteria

- [x] `RedisKeyspaceStoreRegistration.Operations` describes `set_key`, `read_key` and `list_keys` with ADR-0200's kinds and arguments, and each keyspace member in `ComposedStores.Keyspace.cs` is a one-line forward.
- [x] `RedisKeyspaceStoreTests`, `ComposedStoresKeyReadTests` and `ComposedControlTargetKeyReadTests` pass unchanged.
- [x] `RedisKeyspaceStoreOperationsTests` run each operation through `ComposedStores.RunOperationAsync` (BL-2478) and show the same result, `Seeded` event and refusals as the typed member, `keep_on_reset` surviving a reset included.
- [x] A test shows `RunOperationAsync` on `keyspace` with no `redis` listen URL refused with `no store named 'keyspace' is held by this instance`.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: a test seeds Redis through the same generic call as any new store.
- `touches` is narrowed to three files so the store moves run side by side. Add tests only in the new file; do not
  edit shared test helpers or `Application/Surl.Composition.UnitLibrary/CLAUDE.md` (BL-2495 brings it up to date).

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. Redis keyspace set_key, read_key and list_keys are described in its registration; ComposedStores keyspace members forward to it
