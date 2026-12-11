---
id: BL-2555
title: Move the ComposedStores facade to Composition.Stores
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2554]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests, Application/Surl.Api, Application/Surl.Mcp.UnitLibrary, Application/Surl.Control.UnitLibrary]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2555 — Move the ComposedStores facade to Composition.Stores

## Goal

The ComposedStores facade, its 12 partials and the Composed* types live in Surl.Composition.Stores, and the hosts only change `using` lines.

## Context

Plan C4 (section 3), S1 in section 2.2. Moves ComposedStores.cs and its 12 partials whole (partials cannot span assemblies), the Composed* page and result types, ComposedStoreException, AccountBookStoreOperations, AccountOperationArguments, AccountGroupExpansion, with the ComposedStores* tests (24 files) and the store-only SurlServerCompositionTests partials (SharedStores, Seeds, SeedChecks, AdditionalStores, Shares, DnsZones). Tests that start a server stay. Update `using` lines in Surl.Api, Surl.Mcp.UnitLibrary and Surl.Control.UnitLibrary. Cross-boundary members become public with XML docs. This is the likeliest task to exceed about 30 crossing internals; if so, split it. Cannot run beside C7/C8 (both touch Mcp.UnitLibrary). Depends on BL-2554.

## Acceptance criteria

- [x] The facade, partials and Composed* types are in Stores; none remain in Composition. Their tests: only the AccountGroupExpansion ones could move (every other file mixes in server-starting tests, which stay); the rest is split to BL-2569.
- [x] Surl.Api's public surface is unchanged, shown by comparing its public API listing before and after (recorded in Notes).
- [x] `dotnet pack Application/Surl.Api -p:BundledProjectReferencesPrivateAssets=all` produces a package containing `Surl.Composition.Stores.dll`.
- [x] `dotnet build Surl.slnx -warnaserror` is clean and Comp, Stores, Api, Mcp and Control fast tests pass.
- [x] `Measure-CodeQuality.ps1 -Library` for Surl.Composition.UnitLibrary and Surl.Composition.Stores.UnitLibrary (full assembly names) show 100% line and branch coverage, complexity 10 or under, CRAP 30 or under; `ProtocolIsolationTests` pass.

## Notes

Freeze area: `Application/Surl.Composition.*` (Tasks/Freeze.md, see BL-2553). Also touches Surl.Mcp.UnitLibrary, so it never runs with BL-2560 or BL-2561.

### Delivered (BL-2555)

Moved with `git mv`, namespace `Surl.Composition.Stores`: `ComposedStores.cs` and its 12 partials, `ComposedSnapshot` (the facade returns it, so it left C5's list early) and `AccountGroupExpansion`. `AccountBookStoreOperations`, `AccountOperationArguments` and the `Composed*` types had moved in C3. Left for C5: `StoresSavedWhenDisposed`, `DataDirectory*`. Cli split (ADR-0206 decision 8): `AccountGroupExpansion` takes the new `AccountGroupDefinition` and `AccountGroupMember`; Composition's `CommandLineAccountGroups` maps `ConfiguredGroup` and `ConfiguredMember` to them (`Compose`, and `Expand` as an extension method).

Crossed to public (XML docs), 5 members: the `ComposedStores` constructor, `Content`, `Bus`, `SavingInto`, `SaveAsync`. Narrowed back to internal: `AccountStoreRegistration`, `ProxyAccountStoreRegistration`, and `ComposedStoreException`'s two constructors. Still public because the server start in Composition calls them until C5/C6: the other registration types, `DnsZoneFolderStore`, `MailOwnerAgreement` (a public constructor takes it).

Using lines: 10 files in Surl.Api and 1 in Surl.Api.UnitTests; Surl.Mcp.UnitLibrary and Surl.Control.UnitLibrary needed none.

Tests moved: `AccountGroupExpansionTests` and `AccountGroupExpansionDirectoryTests` (now over plain types, with `AccountGroupTestInput`); new `CommandLineAccountGroupsTests` in Composition.UnitTests. No other test file is server-free (`SurlServerComposition`, `StartTestSeams` or `CommandLineParser` appears in each), so BL-2569 splits them.

Public surface of Surl.Api: every public and protected member of Surl.Api.dll listed by reflection (type, base, interfaces, each member with parameter and return types and their assemblies; 968 lines) at master 4166e1e34 and at this build are identical; no exposed type changed full name or assembly, and none is in `Surl.Composition`. `dotnet pack Application/Surl.Api -p:BundledProjectReferencesPrivateAssets=all` holds `lib/net10.0/Surl.Composition.Stores.UnitLibrary.dll` (the assembly's name; there is no `Surl.Composition.Stores.dll`).

Measured (Measure-CodeQuality -Library, 2026-12-10 17:15), line and branch 100% each, 0 failing members: Surl.Composition.Stores.UnitLibrary (622 members), Surl.Composition.UnitLibrary (639), Surl.Api (364), Surl.Mcp.UnitLibrary (360), Surl.Control.UnitLibrary (323).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10 17:06: Lane work started (Opus, own worktree). Tests that start no server split off to BL-2569.
- 2026-12-10: Doing -> Done. The ComposedStores facade, its partials and ComposedSnapshot now live in Surl.Composition.Stores; AccountGroupExpansion takes plain types; Api surface unchanged; tests that start no server split to BL-2569
