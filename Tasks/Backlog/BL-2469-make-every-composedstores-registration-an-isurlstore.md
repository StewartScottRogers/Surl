---
id: BL-2469
title: Make every ComposedStores registration an ISurlStore
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2468]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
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
stay as they are: each registration's `LoadAsync` and `SaveAsync` are no-ops where ADR-0200 allows, and BL-2472
gives the real ones. The order stays the list's order here. BL-2484 switches it to BL-2468's derived order. The
mail-follows-accounts agreement stays as it is: BL-2470 moves it.

## Acceptance criteria

- [ ] Every entry of `ComposedStores`' control list is an `ISurlStore`, and `ComposedStores` reaches stores only through `ISurlStore` members for reset, snapshot and restore.
- [ ] A test shows each built-in registration declares exactly the dependencies ADR-0200 lists for it.
- [ ] The existing `ComposedStoresTests`, `ComposedStoresChosenStoresTests` and every `*StoreRegistrationTests` pass, with the expected order, published `StoreChangedEvent`s and refusal messages unchanged.
- [ ] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean and the whole solution builds.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: no wire byte changes.
- Stand-in: built-in and custom stores now sit behind one contract.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 3 (BL-2460): the declarations are the table in the ADR: no built-in has `Dependencies`; `LoadsAfter` is mail after bus, directory after mail, content after directory, zones after content, exchanges after zones; the mail registration declares `StoreAgreement(accounts, ...)`.
