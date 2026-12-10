---
id: BL-2505
title: Move the TLS-SRP accounts' control and operations out of ComposedStores into their own registration
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2478]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStores.TlsSrpAccounts.cs, Application/Surl.Composition.UnitLibrary/ComposedTlsSrpAccounts.cs, Application/Surl.Composition.UnitLibrary/TlsSrpAccountStoreRegistration.cs, Application/Surl.Composition.UnitTests/TlsSrpAccountStoreOperationsTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2505 — Move the TLS-SRP accounts' control and operations out of ComposedStores into their own registration

## Goal

The TLS-SRP accounts are their own `ISurlStore` registration class holding their reset, snapshot and restore and
their seed (`add_account`, `set_password`, `remove_account`) and list (`list_accounts`) operations as data, and
`ComposedStores`' TLS-SRP members are one-line forwards.

## Context

Part of BL-2482's split (coordinator request 2026-12-09); the accounts and proxy accounts are BL-2504. ADR-0200
decisions 2 and 5, ADR-0122, ADR-0132 amendment 1, ADR-0170. Sources, after BL-2498: every TLS-SRP member,
`JoinTlsSrpAccounts` and `TlsSrp` in `ComposedStores.TlsSrpAccounts.cs`, and `ComposedTlsSrpAccounts.cs`. Target: new
`TlsSrpAccountStoreRegistration.cs`. The operation names are the same as the other two account stores' (the store
disambiguates, ADR-0200 decision 5); write this store's descriptors in its own registration, because a TLS-SRP
account holds a verifier and salt, not an `AccountBook` entry. Keep using the shared `Publish` and
`PublishPasswordChange` in `ComposedStores.AccountStores.cs` without editing that file. The registration keeps its
place in the order: after the accounts and the proxy accounts.

## Acceptance criteria

- [x] `TlsSrpAccountStoreRegistration` exists, and every member in `ComposedStores.TlsSrpAccounts.cs` is a one-line forward.
- [x] `AccountStoresTests` and every existing TLS-SRP test in `Surl.Composition.UnitTests` pass unchanged.
- [x] `TlsSrpAccountStoreOperationsTests` run each operation through `ComposedStores.RunOperationAsync` (BL-2478) and show the same result and events as the typed member.
- [x] A test shows a `list_accounts` result holds names only: no password, verifier or salt bytes.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: "secure by default" stays: the generic surface exposes no secret.
- `touches` is narrowed to files so the store moves run side by side. Add tests only in the new file; do not edit
  shared test helpers or `Application/Surl.Composition.UnitLibrary/CLAUDE.md` (BL-2495 brings it up to date).

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. TLS-SRP accounts are their own ISurlStore registration with add_account, set_password, remove_account and list_accounts operations
