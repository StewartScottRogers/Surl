---
id: BL-2572
title: Move the server-free store and store-operation tests to Composition.Stores.UnitTests
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2569]
touches: [Application/Surl.Composition.UnitTests, Application/Surl.Composition.Stores.UnitTests]
requirement: none
created: 2026-12-10
completed:
---
# BL-2572 — Move the server-free store and store-operation tests to Composition.Stores.UnitTests

## Goal

The tests of the held stores (`*StoreTests`, `*StoreOperationsTests`, `BuiltInStoreDeclarationsTests`, `ServedStoresTests`, `MailStoreLoadTests`, `AccountStoresTests`) and the store-only `SurlServerCompositionTests.*` partials that need no server start live in Surl.Composition.Stores.UnitTests.

## Context

Second part of BL-2569 (ADR-0206). BL-2569 moved the `ComposedStores*Tests` family and added `TestStoreInstance` (core stores, event stream, fault plan and optional directory, zone and keyspace stores built directly, no server) and `TestComposedStores` to Stores.UnitTests; build a test's stores over them where it only started a server to get a `ComposedStores`. Each file here mixes tests that build the store over fakes with tests that start a server through `SurlServerComposition`, `StartTestSeams` or `CommandLineParser` (the registrations are configured from the command line there): split each file, move the server-free tests with the helpers they use, leave the rest. Extend `TestStoreInstance` where a store needs it (shares, mail domains, extra registrations). `Surl.Composition.UnitTests` and `Surl.Composition.Stores.UnitTests` totals must add up before and after (BL-2569 left 226 + 1162 passed, 1 skipped). A file that cannot be split without a rewrite of its intent may be filed as a further task.

## Acceptance criteria

- [ ] Every test of a store registration, ComposedStores operation or store read that needs no server start is in Surl.Composition.Stores.UnitTests; each file left in Composition.UnitTests starts a server.
- [ ] Test counts of Composition.UnitTests plus Composition.Stores.UnitTests are unchanged except for deliberately split tests, which are listed in Notes.
- [ ] `dotnet build Surl.slnx -warnaserror` is clean and Comp and Stores fast tests pass.
- [ ] `Measure-CodeQuality.ps1 -Library` for Surl.Composition.UnitLibrary and Surl.Composition.Stores.UnitLibrary shows 100% line and branch coverage, complexity 10 or under, CRAP 30 or under.
- [ ] `ProtocolIsolationTests` pass.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
