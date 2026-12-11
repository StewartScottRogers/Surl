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
completed:
---
# BL-2555 — Move the ComposedStores facade to Composition.Stores

## Goal

The ComposedStores facade, its 12 partials and the Composed* types live in Surl.Composition.Stores, and the hosts only change `using` lines.

## Context

Plan C4 (section 3), S1 in section 2.2. Moves ComposedStores.cs and its 12 partials whole (partials cannot span assemblies), the Composed* page and result types, ComposedStoreException, AccountBookStoreOperations, AccountOperationArguments, AccountGroupExpansion, with the ComposedStores* tests (24 files) and the store-only SurlServerCompositionTests partials (SharedStores, Seeds, SeedChecks, AdditionalStores, Shares, DnsZones). Tests that start a server stay. Update `using` lines in Surl.Api, Surl.Mcp.UnitLibrary and Surl.Control.UnitLibrary. Cross-boundary members become public with XML docs. This is the likeliest task to exceed about 30 crossing internals; if so, split it. Cannot run beside C7/C8 (both touch Mcp.UnitLibrary). Depends on BL-2554.

## Acceptance criteria

- [ ] The facade, partials, Composed* types and their tests are in Stores; none remain in Composition.
- [ ] Surl.Api's public surface is unchanged, shown by comparing its public API listing before and after (recorded in Notes).
- [ ] `dotnet pack Application/Surl.Api -p:BundledProjectReferencesPrivateAssets=all` produces a package containing `Surl.Composition.Stores.dll`.
- [ ] `dotnet build Surl.slnx -warnaserror` is clean and Comp, Stores, Api, Mcp and Control fast tests pass.
- [ ] `Measure-CodeQuality.ps1 -Library` for Surl.Composition.UnitLibrary and Surl.Composition.Stores.UnitLibrary (full assembly names) show 100% line and branch coverage, complexity 10 or under, CRAP 30 or under; `ProtocolIsolationTests` pass.

## Notes

Freeze area: `Application/Surl.Composition.*` (Tasks/Freeze.md, see BL-2553). Also touches Surl.Mcp.UnitLibrary, so it never runs with BL-2560 or BL-2561.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
