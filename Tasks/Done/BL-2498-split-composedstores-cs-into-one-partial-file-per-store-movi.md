---
id: BL-2498
title: Split ComposedStores.cs into one partial file per store, moving code only
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2460]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStores.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.AccountStores.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Content.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Mail.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Bus.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Accounts.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.ProxyAccounts.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.TlsSrpAccounts.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Keyspace.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Directory.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Zones.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2498 — Split ComposedStores.cs into one partial file per store, moving code only

## Goal

`ComposedStores`' per-store members sit in one partial file per store, with no member's body changed, so the
ADR-0200 tasks that each move one store into its own registration (BL-2479 to BL-2481, BL-2501 to BL-2505) edit
disjoint files and can run side by side.

## Context

ADR-0200 (Consequences: "each built-in store's logic lives in its registration class"). Today
`Application/Surl.Composition.UnitLibrary/ComposedStores.cs` is 926 lines and `ComposedStores.AccountStores.cs` holds
the proxy and TLS-SRP account members. Move code only, into these partial files of `ComposedStores`:

- `ComposedStores.Content.cs`: `SeedFileAsync`, `ReadFileAsync`, `ListFolder`, `DeleteFileAsync`,
  `SetFileReadOnlyAsync`, `SeedFolder`, `TakeContentSnapshotAsync`, the internal `Content` and `MetadataIndex`
  accessors, and a new private method `ContentRegistration()` returning the inline content registration the
  constructor builds today.
- `ComposedStores.Mail.cs`: `MailDeliveredToEnabled`, `SeedMailAsync`, `ListMailboxes`, `ListMessages`,
  `ReadMessage`, `Summarize`, `TakeMailSnapshotAsync`, the internal `Mail` accessor and `MailRegistration()`.
- `ComposedStores.Bus.cs`: `SeedPublishAsync`, `SeedEnqueueAsync`, `BrowseQueue`, `ReadRetainedMessage`, `ReadLog`,
  `TakeBusSnapshotAsync`, `SaveBusAsync`, the internal `Bus` accessor and `BusRegistration()`.
- `ComposedStores.Accounts.cs`: `AddAccount`, `SetAccountPassword`, `RemoveAccount`, `HasAccounts`,
  `TakeAccountSnapshotAsync`, the internal `Accounts` accessor and `AccountsRegistration()`.
- `ComposedStores.ProxyAccounts.cs`: from `ComposedStores.AccountStores.cs`, every proxy-account member,
  `HasProxyAccounts`, `ProxyAccountsRegistration` and `ProxyBook`.
- `ComposedStores.TlsSrpAccounts.cs`: from `ComposedStores.AccountStores.cs`, every TLS-SRP member,
  `JoinTlsSrpAccounts`, `TlsSrp` and the `tlsSrpAccounts` and `tlsSrpSalts` fields.
- `ComposedStores.Keyspace.cs`: `ReadKey`, `ListKeys`, both `SeedKeyAsync` overloads.
- `ComposedStores.Directory.cs`: `ReadDirectoryLdif`, both `SeedEntriesAsync` overloads.
- `ComposedStores.Zones.cs`: both `SeedZoneAsync` overloads, `ListZoneApexes`, `ReadZone`.

`ComposedStores.AccountStores.cs` keeps only what the account partials share (`Publish`, `PublishPasswordChange`).
`ComposedStores.cs` keeps the class XML docs, the fields, the constructor (its list becomes
`[ContentRegistration(), MailRegistration(), BusRegistration(), AccountsRegistration(), .. ProxyAccountsRegistration(), .. additionalRegistrations ?? []]`),
`StoreOrder`, `RegisteredStoreOrder`, `MaxSnapshotBytes`, the whole-instance and single-store `ResetAsync`,
`TakeSnapshotAsync` and `RestoreAsync`, and their private helpers (`Run`, `RunNamingTheStoreAsync`, `ControlOf`,
`TakeSnapshotOfAsync`). `ComposedStores.ChosenStores.cs` is not touched.

## Acceptance criteria

- [x] The nine partial files above exist, each holding exactly the members listed for it, and `ComposedStores.AccountStores.cs` holds only `Publish` and `PublishPasswordChange`.
- [x] No member's signature, body or XML doc changes: apart from the four new `*Registration()` methods, `git diff --stat` shows lines moved between the `ComposedStores*.cs` files only, and no test file changes.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean and the whole solution builds.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Composition.UnitLibrary`, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: no behaviour changes.
- Stand-in: none directly; it is what lets the per-store moves run in parallel lanes.
- Leave `Application/Surl.Composition.UnitLibrary/CLAUDE.md` alone: it names members, not files, and BL-2495 brings
  it up to date.

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. ComposedStores split into one partial file per store, code moved only
