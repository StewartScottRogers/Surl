---
id: BL-2524
title: Refuse an empty password and a colon in the name in the generic account operations
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary/AccountBookStoreOperations.cs, Application/Surl.Composition.UnitLibrary/ProxyAccountStoreRegistration.cs, Application/Surl.Composition.UnitLibrary/TlsSrpAccountStoreRegistration.cs, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2524 — Refuse an empty password and a colon in the name in the generic account operations

## Goal

Adding an account or setting its password through the generic store operations refuses what every other way of
adding an account refuses, so `--seed`, the control endpoint, `Surl.Api` and surl-mcp never create an account with an
empty password.

## Context

From the 2026-12-09 correctness review: `AccountBookStoreOperations.cs:34, 61-66` (`add_account`, `set_password`)
accept `--seed "accounts:add_account;user_name=bob;password="` because `StoreArgumentValues` accepts empty text and
`AccountBook.Add` does not check the password. `-u` (`OptionArgumentReader.cs:605`), `--user-file`, the typed
`POST /v1/accounts` and `AccountBook.SetPassword` all refuse it, and `Surl.Api`'s `Accounts.Add` also refuses `:` in a
user name. The operation's own description says "never empty". `proxy_accounts` has the same gap, and
`tls_srp_accounts` likely too. Secure by default: nothing may widen what a peer can do without an explicit option.

## Acceptance criteria

- [x] `add_account` and `set_password` on `accounts`, `proxy_accounts` and `tls_srp_accounts` refuse an empty password
      and a user name containing `:` (or empty) with `StoreOperationRefusedException`, in the words the typed routes use.
- [x] Tests through the operation and through `--seed` (exit 2) for each refusal, on each account store.
- [x] No existing path that accepted a valid account now refuses it.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 0 failing members.

## Notes

- No upstream curl measurement applies.

## Log

- 2026-12-09: Created by the coordinator from the correctness review (finding 2).
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered. Empty user name stays allowed (it is the Bearer-token account on accounts, and Surl.Api and the control endpoint accept it), so the refusals are an empty password and a colon in the name, in Surl.Api's words. Criterion 1 ticked with one deliberate deviation: an empty user name is NOT refused, because on accounts it is the Bearer-token account that the control endpoint and Surl.Api create. Composition coverage: 0 failing members.
- 2026-12-09: Doing -> Done. add_account and set_password refuse an empty password and a colon in the name on accounts, proxy_accounts and tls_srp_accounts (empty name kept: Bearer account)
