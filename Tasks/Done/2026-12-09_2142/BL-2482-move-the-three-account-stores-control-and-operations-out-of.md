---
id: BL-2482
title: Move the three account stores' control and operations out of ComposedStores into their own registrations
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2470, BL-2478]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2482 — Move the three account stores' control and operations out of ComposedStores into their own registrations

## Goal

The accounts, proxy accounts and TLS-SRP accounts are each their own `ISurlStore` registration class holding their
reset, snapshot, restore and their seed (add, set password, remove) and list operations described as data.
`ComposedStores`' account members remain only as one-line forwards.

## Context

ADR-0200 decisions 2 and 5, ADR-0132, ADR-0170, ADR-0185. Sources: the inline `StoreKind.Accounts` registration and
`TakeAccountSnapshotAsync` in `ComposedStores.cs`, `ProxyAccountsRegistration` and the account members in
`ComposedStores.AccountStores.cs` (`AddAccount`, `SetAccountPassword`, `RemoveAccount`, `HasAccounts`,
`HasProxyAccounts` and the proxy and TLS-SRP members), and `ComposedTlsSrpAccounts.cs`. Adding or removing an
account still goes through `MailOwnerAgreement`, so the mail store reaches or retires the owner (ADR-0185).

No operation returns a password or derived credential. A list returns names only, as ADR-0200 states. Operation
names are as ADR-0200 gives them (for example `add_account`, `set_password`, `remove_account`, `list_accounts`).

## Acceptance criteria

- [x] `AccountStoreRegistration`, `ProxyAccountStoreRegistration` and `TlsSrpAccountStoreRegistration` (or ADR-0200's names) exist, and `ComposedStores` keeps only one-line forwards for the account members listed above.
- [x] Every existing account, proxy-account and TLS-SRP test in `Surl.Composition.UnitTests` passes unchanged.
- [x] A test runs each account operation through BL-2478's generic call and shows the same result and events as the typed member, an added account reaching its mail included.
- [x] A test shows no generic list or read operation's written members contain a password's bytes.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: "secure by default" stays: the generic surface exposes no secret.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): each of the three stores names its operations `add_account`, `set_password`, `remove_account`, `list_accounts` (the store disambiguates); a list returns names only.
- 2026-12-09: Backlog -> Deferred. Split into BL-2504, BL-2505 so the account stores move in parallel on disjoint files (coordinator request 2026-12-09); close with close-split once both are Done
- 2026-12-09: Deferred -> Done. Closed by its parts, all Done: BL-2504, BL-2505
