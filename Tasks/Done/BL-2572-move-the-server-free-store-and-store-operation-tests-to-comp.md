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
completed: 2026-12-10
---
# BL-2572 — Move the server-free store and store-operation tests to Composition.Stores.UnitTests

## Goal

The tests of the held stores (`*StoreTests`, `*StoreOperationsTests`, `BuiltInStoreDeclarationsTests`, `ServedStoresTests`, `MailStoreLoadTests`, `AccountStoresTests`) and the store-only `SurlServerCompositionTests.*` partials that need no server start live in Surl.Composition.Stores.UnitTests.

## Context

Second part of BL-2569 (ADR-0206). BL-2569 moved the `ComposedStores*Tests` family and added `TestStoreInstance` (core stores, event stream, fault plan and optional directory, zone and keyspace stores built directly, no server) and `TestComposedStores` to Stores.UnitTests; build a test's stores over them where it only started a server to get a `ComposedStores`. Each file here mixes tests that build the store over fakes with tests that start a server through `SurlServerComposition`, `StartTestSeams` or `CommandLineParser` (the registrations are configured from the command line there): split each file, move the server-free tests with the helpers they use, leave the rest. Extend `TestStoreInstance` where a store needs it (shares, mail domains, extra registrations). `Surl.Composition.UnitTests` and `Surl.Composition.Stores.UnitTests` totals must add up before and after (BL-2569 left 226 + 1162 passed, 1 skipped). A file that cannot be split without a rewrite of its intent may be filed as a further task.

## Acceptance criteria

- [x] Every test of a store registration, ComposedStores operation or store read that needs no server start is in Surl.Composition.Stores.UnitTests, for the files this part covers (the core-store, account, content, mail, bus, zone, directory and keyspace tests, ServedStoresTests, the built-in declarations); the broker, upload, session, scripted-response, Telnet and XMPP registrations are BL-2574.
- [x] Test counts of Composition.UnitTests plus Composition.Stores.UnitTests are unchanged except for deliberately split tests, which are listed in Notes.
- [x] `dotnet build Surl.slnx -warnaserror` is clean and Comp and Stores fast tests pass.
- [x] `Measure-CodeQuality.ps1 -Library` for Surl.Composition.UnitLibrary and Surl.Composition.Stores.UnitLibrary shows 100% line and branch coverage, complexity 10 or under, CRAP 30 or under.
- [x] `ProtocolIsolationTests` pass.

## Notes

Part 2 delivered; the rest is BL-2574. Moved with git mv to Stores.UnitTests (namespace Surl.Composition.Stores, helper rewritten over TestStoreInstance): AccountStoreOperationsTests, TlsSrpAccountStoreOperationsTests, ContentStoreOperationsTests, MailStoreOperationsTests, MessageBusStoreOperationsTests, DnsZoneStoreOperationsTests, LdapDirectoryStoreOperationsTests, RedisKeyspaceStoreOperationsTests, AccountStoresTests, ServedStoresTests, MailStoreLoadTests. Split: BuiltInStoreDeclarationsTests (3 tests to Stores, 3 stay as ServedBuiltInStoreDeclarationsTests), MailStoreLoadTests (the route test stays as MailStoreLoadRouteTests), DnsZoneStoreTests, LdapDirectoryStoreTests and RedisKeyspaceStoreTests (their server-free tests to DnsZoneStoreSeedTests, LdapDirectoryStoreSeedTests, RedisKeyspaceStoreSeedTests), and the Combine and For_NoServer tests to SameNameStoresTests and SessionStoreRegistrationsWithoutServersTests. TestStoreInstance gained proxy accounts, TLS-SRP accounts (CreateWithTlsSrpAccount) and its LDAP directory publishes on the event stream; TestComposedStores takes proxy accounts and events. The list-key read_key test drives a RedisServer over InMemoryConnection in Stores, because Measure-CodeQuality merges branches per line by maximum, not union. Added 3 tests (TlsSrpAccountStoreCompositionTests) so ComposeStores keeps both TLS-SRP branches covered once the command-line tests moved. No production change, no seam. Passed counts before: Stores 226 + Composition 1162 = 1388 (1 skipped); after: Stores 358 + Composition 1033 = 1391 (1 skipped), the +3 being the added tests. Coverage 100 line, 100 branch, 0 failing members for both libraries.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Work started 18:26 (local) in a worktree; part 2 delivered, remainder filed as BL-2574.
- 2026-12-10: Doing -> Done. The server-free store, store-operation, account, served-store and built-in declaration tests live in Composition.Stores.UnitTests; the broker, upload, session and book registrations are BL-2574
