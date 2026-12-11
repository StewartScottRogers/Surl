---
id: BL-2554
title: Move the store registrations to Composition.Stores
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2553]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2554 — Move the store registrations to Composition.Stores

## Goal

Every `*StoreRegistration` and `CoreStoreRegistrations`, with their tests, live in Surl.Composition.Stores.

## Context

Plan C3 (section 3), S1 in section 2.2: all `*StoreRegistration.cs` (about 22) and CoreStoreRegistrations move, and the Stores project references the protocol libraries that own store types (Ldap, Extended Redis, DnsQuery, Kafka, Amqp0, Mqtt5, Oci, S3, Azure, Gcs, Mcp) as well as Abstractions, Content, Core, MailStore and MessageBus. Registration tests move with them. Use `git mv`. Risk: internal members crossing the boundary; list them first, split if more than about 30. Depends on BL-2553.

## Acceptance criteria

- [x] All `*StoreRegistration.cs` files, `CoreStoreRegistrations` and their tests are in the Stores projects; none remain in Composition.
- [x] `dotnet build Surl.slnx -warnaserror` is clean and Comp and Stores fast tests pass.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` and `-Library Surl.Composition.Stores.UnitLibrary` (full assembly names) show 100% line and branch coverage, complexity 10 or under, CRAP 30 or under.
- [x] `ProtocolIsolationTests` pass.
- [x] Internal members that crossed the boundary are listed in Notes.

## Notes

Freeze area: `Application/Surl.Composition.*` (Tasks/Freeze.md, see BL-2553).

Moved (git mv): 22 `*StoreRegistration.cs`, `CoreStoreRegistrations`, `MailOwnerAgreement`, `IdentifierRandomNumberGenerator`, `AccountBookStoreOperations`, `AccountOperationArguments`, the 12 `Composed*` page/result types and `ComposedStoreException` (needed by the registrations), plus tests `IdentifierRandomNumberGeneratorTests`, `ContentStoreLoadTests`, `DnsZoneStoreLoadTests`, `LdapDirectoryStoreLoadTests`, `MessageBusStoreLoadTests` (and a copy of `ForwardingStoreFolder`). Tests that start a server through `SurlServerComposition` or parse a command line (`*StoreTests`, `*StoreOperationsTests`, `MailStoreLoadTests`) stay in Composition.UnitTests until C4/C5, because Stores tests may not reference Cli or Composition.

Cli split (ADR-0206 decision 8): `MailStoreRegistration.LoadAsync`/`BuildAsync` take the new `MailStoreSettings(AllowAnonymous, MaxUploadBytes, DeliveredTo)`; `SurlServerComposition.MailStoreSettingsOf` reads the command line. `AccountGroupExpansion` is not used by any registration, so it stays for C4. New seam: `StoreReadLimit.MaxReadBytes` (`ComposedStores.MaxReadBytes` now equals it).

Internal members that crossed the boundary (31, made public with XML docs): 25 types `AccountStoreRegistration, Amqp0ExchangeStoreRegistration, AzureStagedUploadStoreRegistration, ConnectionSessionStoreRegistration, ContentStoreRegistration, DnsZoneStoreRegistration, DnsZoneFolderStore, GcsStagedUploadStoreRegistration, KafkaBrokerStoreRegistration, LdapDirectoryStoreRegistration, MailOwnerAgreement, MailStoreRegistration, McpSessionStoreRegistration, MessageBusStoreRegistration, Mqtt5SessionStoreRegistration, OciTokenStoreRegistration, OciUploadStoreRegistration, ProxyAccountStoreRegistration, RedisKeyspaceStoreRegistration, S3UploadStoreRegistration, ScriptedResponseStoreRegistration, TelnetScriptStoreRegistration, TlsSrpAccountStoreRegistration, XmppAccountStoreRegistration` and `CoreStoreRegistrations` (already public); 4 members `ContentStoreRegistration.Content`, `.MetadataIndex`, `MailStoreRegistration.Mail`, `MessageBusStoreRegistration.Bus`; 2 constructors of `ComposedStoreException`. C4/C5 can narrow them again when `ComposedStores` and the server start move or stop calling them. Surl.Api gained `using Surl.Composition.Stores;` in two files (the moved `Composed*` types).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
- 2026-12-10 16:49: Work started in a worktree.
- 2026-12-10: Doing -> Done. Registrations, core registrations and their pure tests moved to Composition.Stores; coverage 100/100 both libraries
