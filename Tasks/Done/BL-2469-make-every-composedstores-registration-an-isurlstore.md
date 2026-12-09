---
id: BL-2469
title: Make every ComposedStores registration an ISurlStore
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2462, BL-2467]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStoreRegistration.cs, Application/Surl.Composition.UnitLibrary/SameKindStoreRegistrations.cs, Application/Surl.Composition.UnitLibrary/TakenSnapshot.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.ChosenStores.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Content.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Mail.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Bus.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Accounts.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.ProxyAccounts.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.TlsSrpAccounts.cs, Application/Surl.Composition.UnitLibrary/LdapDirectoryStoreRegistration.cs, Application/Surl.Composition.UnitLibrary/DnsZoneStoreRegistration.cs, Application/Surl.Composition.UnitLibrary/Amqp0ExchangeStoreRegistration.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Composition.UnitTests/ComposedStoresTests.cs, Application/Surl.Composition.UnitTests/RedisKeyspaceStoreTests.cs, Application/Surl.Composition.UnitTests/AzureStagedUploadStoreTests.cs, Application/Surl.Composition.UnitTests/BuiltInStoreDeclarationsTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2469 — Make every ComposedStores registration an ISurlStore

## Goal

Every store `ComposedStores` controls is an `ISurlStore` with its declared dependencies, and `ComposedStores`
resets, snapshots and restores through `ISurlStore` alone, with unchanged order, events and refusals.

## Context

ADR-0200 decisions 2 and 3. Today `ComposedStores`' constructor builds four inline `ComposedStoreRegistration`s
(content, mail, bus, accounts) plus proxy accounts, and takes the rest as `additionalRegistrations`. These are
`RedisKeyspaceStoreRegistration`, `LdapDirectoryStoreRegistration`, `Amqp0ExchangeStoreRegistration`,
`KafkaBrokerStoreRegistration`, `Mqtt5SessionStoreRegistration`, `OciTokenStoreRegistration`,
`McpSessionStoreRegistration`, `DnsZoneStoreRegistration`, the four upload registrations, and
`ComposedTlsSrpAccounts`, with `SameKindStoreRegistrations.Combine` joining sessions and uploads.

Make `ComposedStoreRegistration` (or its replacement, as ADR-0200 names it) implement `ISurlStore`, give each its
declared dependencies from ADR-0200, and make `SameKindStoreRegistrations` combine `ISurlStore`s. Load and save
stay as they are: each registration's `LoadAsync` and `SaveAsync` are no-ops where ADR-0200 allows, and BL-2506 to
BL-2510 give the real ones. The order stays the list's order here. BL-2484 switches it to BL-2468's derived order.
The mail-follows-accounts agreement stays as it is: BL-2470 moves it.

After BL-2498 the inline registrations are built by `ContentRegistration()`, `MailRegistration()`,
`BusRegistration()`, `AccountsRegistration()`, `ProxyAccountsRegistration()` and `JoinTlsSrpAccounts` in their
partial files; declare each one's `LoadsAfter` and agreement there. Keep `ComposedStoreRegistration`'s constructor
delegates as they are and adapt inside it (a `TakenSnapshot` delegate becomes the `StoreSnapshot` ADR-0200 names),
so the nine registration classes that declare nothing (`RedisKeyspaceStoreRegistration`, the Kafka, MQTT 5, OCI,
MCP and four upload registrations) need no edit; only `LdapDirectoryStoreRegistration`, `DnsZoneStoreRegistration`
and `Amqp0ExchangeStoreRegistration` gain a `LoadsAfter`. Make `ComposedStores`' constructor take
`IReadOnlyList<ISurlStore>? additionalRegistrations`, its control list hold `ISurlStore`s, and the `Controlled*`
helpers and `ComposeStores` in `SurlServerComposition.Start.cs` build `List<ISurlStore>`, so a later store task
(BL-2479 to BL-2481, BL-2501 to BL-2505) can give a registration its own `ISurlStore` class without editing
`SurlServerComposition.Start.cs` or `ComposedStores.cs`. BL-2478 relies on that constructor to register test-only
stores.

## Acceptance criteria

- [x] Every entry of `ComposedStores`' control list is an `ISurlStore`, and `ComposedStores` reaches stores only through `ISurlStore` members for reset, snapshot and restore.
- [x] `BuiltInStoreDeclarationsTests` show each built-in registration declares exactly the `Dependencies`, `LoadsAfter` and agreement partner ADR-0200's table lists for it.
- [x] The existing `ComposedStoresTests`, `ComposedStoresChosenStoresTests` and every `*StoreTests` of a registration pass, with the expected order, published `StoreChangedEvent`s and refusal messages unchanged; `ComposedStores`' constructor takes `IReadOnlyList<ISurlStore>?` for the additional registrations.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean and the whole solution builds.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: no wire byte changes.
- Stand-in: built-in and custom stores now sit behind one contract.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 3 (BL-2460): the declarations are the table in the ADR: no built-in has `Dependencies`; `LoadsAfter` is mail after bus, directory after mail, content after directory, zones after content, exchanges after zones; the mail registration declares `StoreAgreement(accounts, ...)`.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): depends on BL-2462 and BL-2467 instead of BL-2468, since it declares dependencies but does not order by them (the order stays the list's; `StoreOrdering` is used first by BL-2473 and BL-2484). Touches narrowed from the two Composition projects to the files it edits; Context now says how to keep the other nine registration classes, `ComposedControlTarget.cs` and the later store tasks' files out of it, and that the constructor and `Start.cs` lists become `ISurlStore`. The new test is `BuiltInStoreDeclarationsTests.cs`. Loading is now BL-2506 to BL-2510 (BL-2472 was split).
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. Every ComposedStores registration is an ISurlStore with ADR-0200's declared LoadsAfter and mail agreement; ComposedStores controls them through ISurlStore alone
