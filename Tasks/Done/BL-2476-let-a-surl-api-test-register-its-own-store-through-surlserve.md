---
id: BL-2476
title: Let a Surl.Api test register its own store through SurlServerOptions.Stores
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2464, BL-2475]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlStoreRegistration.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CustomProtocolServers.cs, Application/Surl.Api/SurlProtocolServices.cs, Application/Surl.Api/SurlServer.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerTests.CustomStores.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2476 — Let a Surl.Api test register its own store through SurlServerOptions.Stores

## Goal

A .NET test calls `options.Stores.Add(...)` beside `options.ProtocolServers.Add(...)`, its own protocol server gets
the store with `SurlProtocolServices.GetStore<T>()`, and `SurlServer`'s reset, snapshot and restore cover it by name.

## Context

ADR-0200 decision 4, ADR-0124 decision 2. Add `SurlServerOptions.Stores` (`Application/Surl.Api/SurlServerOptions.cs`)
with the public registration record ADR-0200 names. Pass it to BL-2475's `AdditionalStores` from where
`CustomProtocolServers.cs` passes `AdditionalProtocolServers`. Add `SurlProtocolServices.GetStore<T>()`. The typed
`ContentStore`, `MailStore` and `MessageBus` properties stay.

`SurlServerArguments.ThrowIfMisused` refuses a null entry, and `StartAsync` maps the composition's refusals (a
built-in or duplicate name, a missing dependency) to the `ArgumentException` ADR-0200 names, as a built-in scheme
is refused for `ProtocolServers`. Update `Application/Surl.Api/CLAUDE.md` and the XML docs.

## Acceptance criteria

- [x] A test adds a store `calendar` and a protocol server that takes it with `GetStore<T>()`, starts the server, and shows the server and the test reach the same store instance.
- [x] A test shows `SurlServer.ResetAsync([calendar])` resets only it, and `SnapshotAsync`/`RestoreAsync` round-trip it beside `mail`.
- [x] Tests show a null entry, the name `mail`, a duplicate name and an unknown dependency each refused at `StartAsync` with ADR-0200's exception, the parameter name `options`, and nothing bound.
- [x] `dotnet build Application/Surl.Api -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Api`, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: a test brings a store for a protocol Surl does not have yet, and controls it like a built-in one.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 4 (BL-2460): `public sealed record SurlStoreRegistration(StoreName Name, Func<SurlProtocolServices, ISurlStore> Create)`; `StartAsync` maps each `StoreRegistrationException` to `ArgumentException` with parameter `options` and the same text.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): no longer depends on BL-2474; `SurlProtocolServices.GetStore<T>()` forwards to `ComposedProtocolServices.GetStore<T>()`, which BL-2473 adds (reached through BL-2475), and nothing here needs the typed properties gone. The two tasks both edit `SurlProtocolServices.cs`, so `touches` keeps them apart. Touches narrowed from the two `Surl.Api` projects to the files named in Context, the new `SurlStoreRegistration.cs` and the new test file `SurlServerTests.CustomStores.cs` (put every test there; test-only store and server types go in new files of their own).
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. Surl.Api tests register their own store through SurlServerOptions.Stores; GetStore<T>() on SurlProtocolServices; refusals are ArgumentException
