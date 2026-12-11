---
id: BL-2569
title: Move the server-free ComposedStores tests to Composition.Stores.UnitTests
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2555]
touches: [Application/Surl.Composition.UnitTests, Application/Surl.Composition.Stores.UnitTests]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2569 — Move the server-free ComposedStores tests to Composition.Stores.UnitTests

## Goal

The tests of `ComposedStores` and the store registrations that need no server start live in Surl.Composition.Stores.UnitTests.

## Context

Found by BL-2555 (C4). `ComposedStores*Tests`, the `*StoreTests` and `*StoreOperationsTests`, and the store-only `SurlServerCompositionTests` partials all sit in Surl.Composition.UnitTests, and every file mixes tests that build `ComposedStores` over `TestComposedStores` with tests that start a server through `SurlServerComposition`, `StartTestSeams` or `CommandLineParser`. Stores.UnitTests may not reference Cli or Composition (ADR-0206 decision 4), so each file must be split: the tests that need no server move (with `TestComposedStores` and the other helpers they use), the server-starting ones stay. Where a test only starts a server to get a `ComposedStores`, build it over `TestComposedStores.Create` instead when the test's point is the store. Coverage of both libraries must stay 100% line and branch.

## Acceptance criteria

- [x] Every test of `ComposedStores` and `ComposedSnapshot` in the `ComposedStores*Tests` files that needs no server start is in Surl.Composition.Stores.UnitTests; each of those files left in Composition.UnitTests starts a server. The `*StoreTests`, `*StoreOperationsTests` and store-only `SurlServerCompositionTests` partials are split off as BL-2572.
- [x] `dotnet build Surl.slnx -warnaserror` is clean and Comp and Stores fast tests pass.
- [x] `Measure-CodeQuality.ps1 -Library` for Surl.Composition.UnitLibrary and Surl.Composition.Stores.UnitLibrary (full assembly names) show 100% line and branch coverage, complexity 10 or under, CRAP 30 or under.
- [x] `ProtocolIsolationTests` pass.

## Notes

Freeze area: `Application/Surl.Composition.*`; ask the coordinator to add this task to the allowed list in Tasks/Freeze.md.

Part 1 delivered (2026-12-10); the rest is BL-2572. Moved to Stores.UnitTests (git mv, namespace Surl.Composition.Stores, helper rewritten to build over the new TestStoreInstance): ComposedStoresAgreementTests, BusReadTests, StoreNameTests, OperationsTests, DirectoryReadTests, ZoneReadTests, KeyReadTests, ContentReadTests, MailReadTests, MailOwnerTests, MailAgreementTests, ChosenStoresTests, plus 8 server-free tests split out of ComposedStoresTests; ManualTimeProvider and TestComposedStores copied. Tests that stay because they start a server: ComposedStoresTests (7), ComposedControlTargetZoneReadTests (1), ComposedStoresKeyServedReadTests (1), ComposedStoresShareReadTests (1), ComposedStoresMailServedTests (4), ComposedStoresDataDirectoryTests (1). No production change, no seam. Counts before/after (passed): Stores 140 -> 226, Composition 1248 (+1 skipped) -> 1162 (+1 skipped); sum 1388 both, no test split in two.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Work started 18:03 (local) in a worktree; part 1 delivered, remainder filed as BL-2572.
- 2026-12-10: Doing -> Done. Part 1: the ComposedStores*Tests family builds its stores without a server and lives in Composition.Stores.UnitTests; the rest is BL-2572
