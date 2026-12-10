---
id: BL-2504
title: Move the accounts' and proxy accounts' control and operations out of ComposedStores into their own registrations
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2478]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStores.Accounts.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.ProxyAccounts.cs, Application/Surl.Composition.UnitLibrary/AccountStoreRegistration.cs, Application/Surl.Composition.UnitLibrary/ProxyAccountStoreRegistration.cs, Application/Surl.Composition.UnitLibrary/AccountBookStoreOperations.cs, Application/Surl.Composition.UnitTests/AccountStoreOperationsTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2504 — Move the accounts' and proxy accounts' control and operations out of ComposedStores into their own registrations

## Goal

The accounts and the proxy accounts are each their own `ISurlStore` registration class holding their reset, snapshot
and restore and their seed (`add_account`, `set_password`, `remove_account`) and list (`list_accounts`) operations
as data, and `ComposedStores`' account and proxy-account members are one-line forwards.

## Context

Part of BL-2482's split (coordinator request 2026-12-09); the TLS-SRP accounts are BL-2505. ADR-0200 decisions 2 and
5, ADR-0132, ADR-0170, ADR-0185. Sources, after BL-2498: `AccountsRegistration()`, `AddAccount`,
`SetAccountPassword`, `RemoveAccount`, `HasAccounts` and `TakeAccountSnapshotAsync` in `ComposedStores.Accounts.cs`,
and the proxy-account members, `HasProxyAccounts`, `ProxyAccountsRegistration` and `ProxyBook` in
`ComposedStores.ProxyAccounts.cs`. Targets: new `AccountStoreRegistration.cs` and `ProxyAccountStoreRegistration.cs`.
Both stores are an `AccountBook`, so write the four operation descriptors once, in `AccountBookStoreOperations.cs`,
and have both registrations use it.

Adding or removing an account still goes through `MailOwnerAgreement`, so the mail store reaches or retires the
owner (ADR-0185); call it, do not edit `MailOwnerAgreement.cs` (BL-2470 may change it). Keep using the shared
`Publish` and `PublishPasswordChange` in `ComposedStores.AccountStores.cs` without editing that file. No operation
returns a password or derived credential: a list returns names only (ADR-0200 decision 5).

## Acceptance criteria

- [x] `AccountStoreRegistration` and `ProxyAccountStoreRegistration` exist, and every member in `ComposedStores.Accounts.cs` and `ComposedStores.ProxyAccounts.cs` is a one-line forward.
- [x] `AccountStoresTests`, `ComposedStoresMailOwnerTests`, `ComposedStoresMailAgreementTests` and `ComposedControlTargetAccountRemovalTests` pass unchanged.
- [x] `AccountStoreOperationsTests` run each operation of both stores through `ComposedStores.RunOperationAsync` (BL-2478) and show the same result and events as the typed member, an added account reaching its mail included.
- [x] A test shows no `list_accounts` result of either store contains a password's bytes.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: "secure by default" stays: the generic surface exposes no secret.
- `touches` is narrowed to files so the store moves run side by side. Add tests only in the new file; do not edit
  shared test helpers or `Application/Surl.Composition.UnitLibrary/CLAUDE.md` (BL-2495 brings it up to date).

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. Accounts and proxy accounts own their store registrations with seed and list operations
